using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace TWLK
{
    public enum TiantuAssemblyRoute { Material, Human }
    public enum TiantuAssemblyStage { Idle, Collecting, Running, Paused, Completed }

    public sealed class TiantuAssemblyRequirement
    {
        public ThingDef Def;
        public int Count;
        public bool MatrixCore;
        public TiantuAssemblyRequirement(ThingDef def, int count, bool matrixCore = false)
        { Def = def; Count = count; MatrixCore = matrixCore; }
    }

    public partial class Building_TWLK_TiantuAssemblyFacility : Building_WorkTable, IBillGiver
    {
        public Comp_TWLK_TiantuAssemblyFacility Assembly => GetComp<Comp_TWLK_TiantuAssemblyFacility>();
        public Pawn HeldPawn => Assembly?.Donor;
        public Pawn ChamberPawn => Assembly?.Donor;
        public bool HasReadyPawn => Assembly?.HasReadyPawn == true;
        public bool HasPaidAssembly => Assembly?.HasPaidAssembly == true;
        public ThingOwner GetDirectlyHeldThings() => Assembly?.GetDirectlyHeldThings();
        public void GetChildHolders(List<IThingHolder> outChildren) => Assembly?.GetChildHolders(outChildren);
        IEnumerable<IntVec3> IBillGiver.IngredientStackCells { get { yield return InteractionCell; } }
        bool IBillGiver.CurrentlyUsableForBills() => false;
        bool IBillGiver.UsableForBillsAfterFueling() => false;

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            if (Spawned && Current.ProgramState == ProgramState.Playing)
                Assembly?.Notify_RemovingFromMap();
            base.DeSpawn(mode);
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            if (Assembly != null && !Assembly.PrepareForDestruction())
            {
                Log.Warning("[TWLK] Assembly destruction deferred to preserve its contents.");
                return;
            }
            base.Destroy(mode);
        }
    }

    public sealed class CompProperties_TWLK_TiantuAssemblyFacility : CompProperties
    {
        public CompProperties_TWLK_TiantuAssemblyFacility()
        { compClass = typeof(Comp_TWLK_TiantuAssemblyFacility); }
    }

    public sealed partial class Comp_TWLK_TiantuAssemblyFacility : ThingComp, ISuspendableThingHolder
    {
        private const float TotalWork = 90000f;
        private ThingOwner<Thing> contents;
        private TiantuAssemblyRoute route;
        private bool routeSelected;
        private TiantuAssemblyStage stage;
        private float workLeft = TotalWork;
        private bool committed;
        private bool humanTransferCommitted;
        private bool appearanceApplied;
        private bool legacyEscrow;
        private bool customAppearance;
        private Pawn donor;
        private Pawn output;
        private Pawn selectedDonor;
        private Pawn selectedRebindPawn;
        private string donorName;
        private bool completing;
        private bool releasing;
        private bool removing;
        private bool legacyMigrationChecked;
        // Only automatic retries wait; explicit public completion requests remain immediate.
        private int nextAutomaticCompletionTick;
        private bool materialsPaid;
        private bool bindingRequested, bindingCommitted;
        private bool rebindRequested, rebindPawnLoaded;
        private string selectedCoreDef;
        private ThingOwner<Pawn> heldPawns;

        public Comp_TWLK_TiantuAssemblyFacility()
        { contents = new ThingOwner<Thing>(this, false, LookMode.Deep); }

        public TiantuAssemblyRoute Route => route;
        public bool RouteSelected => routeSelected;
        public TiantuAssemblyStage Stage => stage;
        public Pawn Donor => donor != null && !donor.Destroyed && !donor.Dead ? donor : null;
        public Pawn Output => output != null && !output.Destroyed && !output.Dead ? output : null;
        public Pawn HeldPawn => ChamberPawn;
        public Pawn ChamberPawn => Donor;
        public bool ShowRebindPawnAsOutput => IsRebindProject && rebindPawnLoaded && Output != null;
        public Pawn SelectedDonor { get => selectedDonor; set => selectedDonor = value; }
        public Pawn SelectedRebindPawn => selectedRebindPawn;
        public string DonorName => donorName;
        public bool IsBindingProject => route == TiantuAssemblyRoute.Material && bindingRequested;
        public bool IsRebindProject => IsBindingProject && rebindRequested;
        private bool NeedsBindingHost => IsBindingProject && !bindingCommitted && (IsRebindProject || Output == null);
        public bool BindingCommitted => bindingCommitted;
        public string SelectedCoreDef => selectedCoreDef;
        public bool SetCoreChoice(bool mass)
        {
            if (stage != TiantuAssemblyStage.Idle || committed || IsRebindProject) return false;
            selectedCoreDef = mass ? "TWLK_TiantuDataMatrixCore" : "TWLK_TiantuPersonalityMatrix";
            return true;
        }
        public bool SetBindingRequested(bool enabled)
        {
            if (route != TiantuAssemblyRoute.Material || committed || IsActive || stage == TiantuAssemblyStage.Completed) return false;
            if (rebindRequested && Output != null && !EjectRebindPawn()) return false;
            rebindRequested = false;
            selectedRebindPawn = null;
            if (!enabled && Donor != null && !EjectDonor()) return false;
            bindingRequested = enabled;
            if (!enabled) { selectedDonor = null; selectedRebindPawn = null; }
            return true;
        }
        public bool SetRebindRequested(bool enabled)
        {
            if (route != TiantuAssemblyRoute.Material || committed || IsActive || stage == TiantuAssemblyStage.Completed) return false;
            if (rebindRequested == enabled) return true;
            if (enabled && Donor != null && !EjectDonor()) return false;
            if (!enabled && Output != null && !EjectRebindPawn()) return false;
            if (!enabled && Donor != null && !EjectDonor()) return false;
            if (!enabled && selectedRebindPawn != null)
                TWLK_AssemblyHostBinding.CancelRebind?.Invoke(selectedRebindPawn);
            rebindRequested = enabled;
            bindingRequested = enabled;
            selectedDonor = null;
            selectedRebindPawn = null;
            if (enabled)
            {
                selectedCoreDef = null;
                customAppearance = false;
            }
            else if (string.IsNullOrEmpty(selectedCoreDef))
                selectedCoreDef = "TWLK_TiantuPersonalityMatrix";
            return true;
        }
        private bool CoreMatches(ThingDef def) => IsCore(def) && (string.IsNullOrEmpty(selectedCoreDef) || def.defName == selectedCoreDef);
        private bool ReservedElsewhere(Pawn pawn)
        {
            if (parent.Map == null) return false;
            foreach (Thing thing in parent.Map.listerThings.ThingsOfDef(parent.def))
            {
                var other = thing.TryGetComp<Comp_TWLK_TiantuAssemblyFacility>();
                if (other != null && other != this && (other.selectedDonor == pawn || other.donor == pawn ||
                    other.selectedRebindPawn == pawn || other.rebindPawnLoaded && other.output == pawn)) return true;
            }
            return false;
        }
        public float WorkLeft => workLeft;
        public float Progress => Math.Min(1f, Math.Max(0f, 1f - workLeft / TotalWork));
        public bool UseCustomAppearance { get => customAppearance; set { if (!committed) customAppearance = value; } }
        public bool HasReadyPawn => Output != null && (!customAppearance || appearanceApplied) &&
            !legacyEscrow && (route != TiantuAssemblyRoute.Human || humanTransferCommitted) &&
            (!IsBindingProject || bindingCommitted);
        public bool HasPaidAssembly => committed || HasReadyPawn;
        public bool IsActive => stage == TiantuAssemblyStage.Running || stage == TiantuAssemblyStage.Paused;
        public bool IsCollecting => routeSelected && stage == TiantuAssemblyStage.Collecting;
        public bool IsContentsSuspended => true;
        public bool PowerOn => parent.TryGetComp<CompPowerTrader>()?.PowerOn != false;
        IThingHolder IThingHolder.ParentHolder => parent as IThingHolder ?? parent.ParentHolder;
        public ThingOwner GetDirectlyHeldThings() => contents;
        public void GetChildHolders(List<IThingHolder> outChildren) => ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, contents);

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamedSilentFail(name);
        private static bool IsCore(ThingDef def) => def != null &&
            (def.defName == "TWLK_TiantuPersonalityMatrix" || def.defName == "TWLK_TiantuDataMatrixCore");

        public List<TiantuAssemblyRequirement> Requirements
        {
            get
            {
                var result = new List<TiantuAssemblyRequirement>();
                if (IsRebindProject) return result;
                if (route == TiantuAssemblyRoute.Material)
                    result.Add(new TiantuAssemblyRequirement(Def(selectedCoreDef ?? "TWLK_TiantuPersonalityMatrix"), 1, true));
                result.Add(new TiantuAssemblyRequirement(ThingDefOf.Plasteel, 200 + (customAppearance ? 30 : 0)));
                int industrial = (route == TiantuAssemblyRoute.Human ? 5 : 0) + (customAppearance ? 3 : 0);
                if (industrial > 0) result.Add(new TiantuAssemblyRequirement(ThingDefOf.ComponentIndustrial, industrial));
                result.Add(new TiantuAssemblyRequirement(ThingDefOf.ComponentSpacer,
                    (route == TiantuAssemblyRoute.Human ? 5 : 10) + (customAppearance ? 2 : 0)));
                return result;
            }
        }

        public int Stored(ThingDef def) => contents.Where(t => t.def == def && !(t is Pawn)).Sum(t => t.stackCount);
        private int StoredFor(TiantuAssemblyRequirement req) => req.MatrixCore
            ? contents.Where(t => CoreMatches(t.def)).Sum(t => t.stackCount) : Stored(req.Def);
        public int Needed(ThingDef def)
        {
            if (!IsCollecting || committed || def == null) return 0;
            foreach (var req in Requirements)
                if (req.MatrixCore ? CoreMatches(def) : req.Def == def)
                    return Math.Max(0, req.Count - StoredFor(req));
            return 0;
        }
        public bool CanAcceptIngredient(Thing thing) => thing != null && !thing.Destroyed && Needed(thing.def) > 0;
        public bool TryAcceptIngredient(Thing thing)
        {
            if (!CanAcceptIngredient(thing)) return false;
            int amount = Math.Min(thing.stackCount, Needed(thing.def));
            return contents.TryAddOrTransfer(thing, amount) == amount;
        }

        public bool SelectRoute(TiantuAssemblyRoute newRoute)
        {
            MigrateLegacy();
            if (stage != TiantuAssemblyStage.Idle || committed) return false;
            if (newRoute != route && selectedRebindPawn != null)
                TWLK_AssemblyHostBinding.CancelRebind?.Invoke(selectedRebindPawn);
            if (newRoute != route && Output != null && rebindPawnLoaded && !EjectRebindPawn()) return false;
            if (newRoute != route && Donor != null && !EjectDonor()) return false;
            route = newRoute;
            routeSelected = true;
            selectedDonor = null;
            selectedRebindPawn = null;
            bindingRequested = false;
            rebindRequested = false;
            if (newRoute == TiantuAssemblyRoute.Material && string.IsNullOrEmpty(selectedCoreDef)) SetCoreChoice(false);
            return true;
        }

        // Explicit preparation; selecting a route alone never requests supplies.
        public bool Configure(TiantuAssemblyRoute newRoute, bool useCustomAppearance)
        {
            MigrateLegacy();
            if (committed || stage == TiantuAssemblyStage.Completed || IsActive) return false;
            if (newRoute != route && Output != null && rebindPawnLoaded && !EjectRebindPawn()) return false;
            if (newRoute != route && Donor != null && !EjectDonor()) return false;
            route = newRoute;
            routeSelected = true;
            if (newRoute == TiantuAssemblyRoute.Human)
            { bindingRequested = false; rebindRequested = false; selectedRebindPawn = null; selectedCoreDef = null; }
            customAppearance = rebindRequested ? false : useCustomAppearance;
            stage = TiantuAssemblyStage.Collecting;
            workLeft = TotalWork;
            humanTransferCommitted = false;
            bindingCommitted = false;
            appearanceApplied = false;
            nextAutomaticCompletionTick = 0;
            return true;
        }

        public string StartBlockedReason()
        {
            MigrateLegacy();
            if (!parent.Spawned || parent.Destroyed) return "TWLK_ProcessUnavailable".Translate();
            if (!IsCollecting || committed) return "TWLK_ProcessNotReady".Translate();
            if (!PowerOn) return "TWLK_ProcessNeedsPower".Translate();
            if (!IsRebindProject && !AppearancePlanValid) return "TWLK_ProcessChooseAppearance".Translate();
            if (IsBindingProject)
            {
                if (IsRebindProject && (!rebindPawnLoaded || Output == null ||
                    TWLK_AssemblyHostBinding.RebindEligible?.Invoke(Output) != true))
                    return "TWLK_ProcessRebindNeedsTiantu".Translate();
                if (Donor == null) return "TWLK_ProcessBindingNeedsHost".Translate();
                string hostReason = TWLK_AssemblyHostBinding.HostBlockedReason?.Invoke(Donor);
                if (TWLK_AssemblyHostBinding.Bind == null) return "TWLK_ProcessBindingUnavailable".Translate();
                if (hostReason != null) return hostReason.Translate();
            }
            if (route == TiantuAssemblyRoute.Human && Donor == null) return "TWLK_ProcessNeedsDonor".Translate();
            if (route == TiantuAssemblyRoute.Human && !TWLK_TiantuAssemblyConversion.SupportsDonor(Donor))
                return "TWLK_ProcessUnsupportedDonor".Translate();
            foreach (var req in Requirements)
                if (req.Def == null || StoredFor(req) < req.Count) return "TWLK_ProcessNeedsMaterials".Translate();
            return null;
        }

        public bool StartProcess()
        {
            if (StartBlockedReason() != null) return false;
            donorName = Donor?.Name?.ToStringShort ?? Donor?.LabelShort;
            // The complete escrow is checked before any mutation. Saves cannot
            // interleave this synchronous transaction with ingredient consumption.
            committed = true;
            foreach (var req in Requirements)
            {
                int remaining = req.Count;
                foreach (Thing item in contents.ToList())
                {
                    if (!(req.MatrixCore ? CoreMatches(item.def) : item.def == req.Def)) continue;
                    int count = Math.Min(remaining, item.stackCount);
                    if (count > 0) item.SplitOff(count).Destroy(DestroyMode.Vanish);
                    remaining -= count;
                    if (remaining == 0) break;
                }
            }
            workLeft = TotalWork;
            stage = TiantuAssemblyStage.Running;
            appearanceApplied = IsRebindProject;
            nextAutomaticCompletionTick = 0;
            return true;
        }

        public bool TogglePause()
        {
            MigrateLegacy();
            ObserveBindingCommit();
            if (route != TiantuAssemblyRoute.Material || !committed) return false;
            if (stage == TiantuAssemblyStage.Running) { stage = TiantuAssemblyStage.Paused; return true; }
            if (stage == TiantuAssemblyStage.Paused)
            {
                if (NeedsBindingHost &&
                    (Donor == null || TWLK_AssemblyHostBinding.Bind == null || TWLK_AssemblyHostBinding.HostBlockedReason?.Invoke(Donor) != null)) return false;
                if (IsRebindProject && (!rebindPawnLoaded || Output == null)) return false;
                stage = TiantuAssemblyStage.Running; return true;
            }
            return false;
        }

        public bool CanSelectDonor(Pawn pawn) => IsCollecting && (route == TiantuAssemblyRoute.Human || IsBindingProject) &&
            !committed && Donor == null && pawn != null && !pawn.Destroyed && !pawn.Dead &&
            pawn.Faction == Faction.OfPlayer && pawn.IsColonist && pawn.RaceProps.Humanlike && !ReservedElsewhere(pawn) &&
            (route == TiantuAssemblyRoute.Human ? TWLK_TiantuAssemblyConversion.SupportsDonor(pawn) :
                TWLK_AssemblyHostBinding.Bind != null && TWLK_AssemblyHostBinding.HostBlockedReason?.Invoke(pawn) == null);

        public bool CanAcceptDonor(Pawn pawn) => selectedDonor == pawn && CanSelectDonor(pawn);

        public bool CanSelectRebindPawn(Pawn pawn) => IsCollecting && IsRebindProject && !committed &&
            !rebindPawnLoaded && Output == null && pawn != null && !pawn.Destroyed && !pawn.Dead &&
            pawn.MapHeld == parent.Map && !ReservedElsewhere(pawn) &&
            TWLK_AssemblyHostBinding.RebindEligible?.Invoke(pawn) == true;

        public bool CanAcceptEnteringPawn(Pawn pawn) => IsRebindProject && selectedRebindPawn == pawn
            ? CanSelectRebindPawn(pawn)
            : CanAcceptDonor(pawn);

        public bool TryAcceptEnteringPawn(Pawn pawn) => IsRebindProject && selectedRebindPawn == pawn
            ? TryAcceptRebindPawn(pawn)
            : TryAcceptDonor(pawn);

        private bool TryAcceptRebindPawn(Pawn pawn)
        {
            if (!CanAcceptEnteringPawn(pawn)) return false;
            Map map = pawn.MapHeld;
            IntVec3 position = pawn.PositionHeld;
            if (pawn.Spawned) pawn.DeSpawnOrDeselect();
            if (!contents.TryAddOrTransfer(pawn, false))
            {
                if (!pawn.Spawned && pawn.holdingOwner == null && map != null)
                    GenSpawn.Spawn(pawn, position, map);
                return false;
            }
            output = pawn;
            rebindPawnLoaded = true;
            appearanceApplied = true;
            selectedRebindPawn = null;
            bool accepted = false;
            try
            {
                if (TWLK_AssemblyHostBinding.BeginRebind?.Invoke(pawn) != true) return false;
                pawn.jobs.StartJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("TWLK_AssemblyHeldDonor"), parent), JobCondition.InterruptForced);
                if (pawn.jobs.curDriver != null) pawn.jobs.curDriver.asleep = true;
                accepted = true;
                return true;
            }
            catch (Exception exception)
            {
                Log.Warning("[TWLK] Rebinding admission failed; original pawn retained: " + exception);
                return false;
            }
            finally
            {
                if (!accepted)
                    try
                    {
                        if (!EjectRebindPawn()) TWLK_AssemblyHostBinding.CancelRebind?.Invoke(pawn);
                    }
                    catch (Exception exception)
                    { Log.Warning("[TWLK] Rebinding admission recovery retained its original pawn: " + exception); }
            }
        }

        public bool OrderRebindEntry(Pawn pawn)
        {
            if (!CanSelectRebindPawn(pawn) || pawn.InAggroMentalState) return false;
            if (pawn.Downed || !pawn.IsColonistPlayerControlled)
            {
                selectedRebindPawn = pawn;
                return true;
            }
            if (!pawn.CanReserveAndReach(parent, PathEndMode.InteractionCell, Danger.Deadly)) return false;
            Pawn previous = selectedRebindPawn;
            selectedRebindPawn = pawn;
            try
            {
                if (pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(
                    DefDatabase<JobDef>.GetNamed("TWLK_AssemblyEnterDonor"), parent), JobTag.Misc)) return true;
                selectedRebindPawn = previous;
                return false;
            }
            catch
            {
                selectedRebindPawn = previous;
                throw;
            }
        }

        public bool TryAcceptDonor(Pawn pawn)
        {
            if (!CanAcceptDonor(pawn)) return false;
            Map map = pawn.Map;
            IntVec3 position = pawn.Position;
            if (pawn.Spawned) pawn.DeSpawnOrDeselect();
            if (!contents.TryAddOrTransfer(pawn, false))
            {
                if (!pawn.Spawned && pawn.holdingOwner == null && map != null)
                    GenSpawn.Spawn(pawn, position, map);
                return false;
            }
            donor = pawn;
            selectedDonor = null;
            pawn.jobs.StartJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("TWLK_AssemblyHeldDonor"), parent), JobCondition.InterruptForced);
            if (pawn.jobs.curDriver != null) pawn.jobs.curDriver.asleep = true;
            return true;
        }

        public bool OrderDonorEntry(Pawn pawn)
        {
            if (!CanSelectDonor(pawn)) return false;
            if (pawn.Downed)
            {
                if (!pawn.Spawned || pawn.Map != parent.Map) return false;
                selectedDonor = pawn;
                return true;
            }
            if (!pawn.Spawned || pawn.Map != parent.Map || !pawn.IsColonistPlayerControlled ||
                !pawn.CanReserveAndReach(parent, PathEndMode.InteractionCell, Danger.Deadly)) return false;
            // Job startup may evaluate its receiving predicate synchronously.
            // Publish the candidate for that check, but retain the old choice on failure.
            Pawn previous = selectedDonor;
            selectedDonor = pawn;
            try
            {
                if (pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(
                    DefDatabase<JobDef>.GetNamed("TWLK_AssemblyEnterDonor"), parent), JobTag.Misc)) return true;
                selectedDonor = previous;
                return false;
            }
            catch
            {
                selectedDonor = previous;
                throw;
            }
        }

        public bool EjectDonor()
        {
            if (committed || Donor == null || !parent.Spawned) return false;
            Pawn pawn = donor;
            if (pawn.CurJobDef?.defName == "TWLK_AssemblyHeldDonor") pawn.jobs.EndCurrentJob(JobCondition.Succeeded, false);
            if (!TryDropPawn(pawn, parent.Map)) return false;
            donor = null;
            selectedDonor = null;
            return true;
        }

        private bool EjectRebindPawn()
        {
            if (committed || !IsRebindProject || Output == null || !parent.Spawned) return false;
            Pawn pawn = output;
            if (!TryDropPawn(pawn, parent.Map)) return false;
            output = null;
            rebindPawnLoaded = false;
            selectedRebindPawn = null;
            appearanceApplied = false;
            try
            {
                if (pawn.CurJobDef?.defName == "TWLK_AssemblyHeldDonor") pawn.jobs.EndCurrentJob(JobCondition.Succeeded, false);
            }
            finally { TWLK_AssemblyHostBinding.CancelRebind?.Invoke(pawn); }
            return true;
        }
        public bool EjectRebindPawnForUi() => EjectRebindPawn();

        public override void PostExposeData()
        {
            base.PostExposeData();
            // Saving a just-loaded paused game must not discard legacy data
            // merely because no simulation tick has occurred yet.
            if (Scribe.mode == LoadSaveMode.Saving) MigrateLegacy();
            ExposeAppearance();
            Scribe_Deep.Look(ref contents, "TWLK_processContents", this);
            Scribe_Values.Look(ref route, "TWLK_processRoute", TiantuAssemblyRoute.Material);
            Scribe_Values.Look(ref routeSelected, "TWLK_processRouteSelected", false);
            Scribe_Values.Look(ref stage, "TWLK_processStage", TiantuAssemblyStage.Idle);
            Scribe_Values.Look(ref workLeft, "TWLK_processWorkLeft", TotalWork);
            Scribe_Values.Look(ref committed, "TWLK_processCommitted", false);
            Scribe_Values.Look(ref humanTransferCommitted, "TWLK_processHumanTransferCommitted", false);
            Scribe_Values.Look(ref appearanceApplied, "TWLK_processAppearanceApplied", false);
            Scribe_Values.Look(ref legacyEscrow, "TWLK_processLegacyEscrow", false);
            Scribe_Values.Look(ref customAppearance, "TWLK_processCustomAppearance", false);
            Scribe_Values.Look(ref donorName, "TWLK_processDonorName");
            Scribe_Values.Look(ref bindingRequested, "TWLK_processBindingRequested", false);
            Scribe_Values.Look(ref bindingCommitted, "TWLK_processBindingCommitted", false);
            Scribe_Values.Look(ref rebindRequested, "TWLK_processRebindRequested", false);
            Scribe_Values.Look(ref rebindPawnLoaded, "TWLK_processRebindPawnLoaded", false);
            Scribe_Values.Look(ref selectedCoreDef, "TWLK_processSelectedCoreDef");
            Scribe_References.Look(ref donor, "TWLK_processDonor", saveDestroyedThings: true);
            Scribe_References.Look(ref output, "TWLK_processOutput");
            Scribe_References.Look(ref selectedDonor, "TWLK_processSelectedDonor");
            Scribe_References.Look(ref selectedRebindPawn, "TWLK_processSelectedRebindPawn");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                Scribe_Values.Look(ref materialsPaid, "TWLK_assemblyMaterialsPaid", false);
            }
            if (Scribe.mode != LoadSaveMode.Saving)
                Scribe_Deep.Look(ref heldPawns, "TWLK_assemblyHeldPawns", this);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                // Existing completed outputs have already received the old plan.
                if (stage == TiantuAssemblyStage.Completed) appearanceApplied = true;
                if (contents == null) contents = new ThingOwner<Thing>(this, false, LookMode.Deep);
                if (rebindPawnLoaded && Output != null) appearanceApplied = true;
                // Old deep-held pawns need cross-reference resolution as well.
                // Their migration is delayed to the first map tick.
                legacyMigrationChecked = false;
                // Existing prepared/paid projects retain their current route and progress.
                if (stage != TiantuAssemblyStage.Idle) routeSelected = true;
            }
        }

        private void MigrateLegacy()
        {
            if (legacyMigrationChecked) return;
            legacyMigrationChecked = true;
            if (heldPawns != null && heldPawns.Count > 0)
            {
                Pawn old = heldPawns[0];
                if (contents.TryAddOrTransfer(old, false))
                {
                    output = old;
                    donor = null;
                    committed = true;
                    stage = TiantuAssemblyStage.Completed;
                    appearanceApplied = true;
                    routeSelected = true;
                    workLeft = 0f;
                }
            }
            if (materialsPaid && output == null && stage == TiantuAssemblyStage.Idle)
            { committed = true; routeSelected = true; workLeft = 0f; stage = TiantuAssemblyStage.Running; }
            materialsPaid = false;
            if (stage != TiantuAssemblyStage.Idle) return;
            var building = parent as Building_WorkTable;
            if (building?.BillStack == null) return;
            foreach (Bill bill in building.BillStack.Bills.ToList())
            {
                var production = bill as Bill_ProductionWithUft;
                UnfinishedThing old = production?.BoundUft;
                if (old == null || old.Destroyed || old.def.defName != "TWLK_UnfinishedTiantuBody") continue;
                foreach (Thing ingredient in old.ingredients.ToList())
                    if (!contents.TryAddOrTransfer(ingredient, false))
                        throw new InvalidOperationException("Cannot retain a legacy assembly ingredient.");
                old.ingredients.Clear();
                workLeft = Math.Max(0f, old.workLeft);
                old.BoundBill = null;
                old.Destroy(DestroyMode.Vanish);
                route = TiantuAssemblyRoute.Material;
                routeSelected = true;
                committed = true;
                legacyEscrow = true;
                stage = TiantuAssemblyStage.Paused;
                break;
            }
            // Retain historical bill records but prevent obsolete autonomous work.
            foreach (Bill bill in building.BillStack.Bills) bill.suspended = true;
        }

        public override void CompTick()
        {
            base.CompTick();
            if (!parent.Spawned) return;
            MigrateLegacy();
            ObserveBindingCommit();
            if (parent.IsHashIntervalTick(30)) TWLK_TiantuAssemblyConversion.TryEjectPendingCorpses(this);
            if (stage == TiantuAssemblyStage.Running && PowerOn)
            {
                if (route == TiantuAssemblyRoute.Human && Donor == null && output == null)
                { ForceAbort(); return; }
                if (NeedsBindingHost && parent.IsHashIntervalTick(250) &&
                    (Donor == null || TWLK_AssemblyHostBinding.Bind == null || TWLK_AssemblyHostBinding.HostBlockedReason?.Invoke(Donor) != null ||
                     IsRebindProject && (!rebindPawnLoaded || Output == null)))
                { stage = TiantuAssemblyStage.Paused; return; }
                workLeft = Math.Max(0f, workLeft - 1f);
                if (workLeft <= 0f && (Find.TickManager?.TicksGame ?? 0) >= nextAutomaticCompletionTick)
                    TryComplete();
            }
            if (stage == TiantuAssemblyStage.Completed && parent.IsHashIntervalTick(30))
                TryReleaseOnMap(parent.Map);
        }

        private bool TryComplete()
        {
            ObserveBindingCommit();
            if (!committed || completing) return HasReadyPawn;
            if (HasReadyPawn) { stage = TiantuAssemblyStage.Completed; return true; }
            // A completed binding cannot manufacture a replacement for a lost pawn.
            if (bindingCommitted && Output == null) return false;
            completing = true;
            try
            {
                if (IsRebindProject && TWLK_AssemblyHostBinding.RebindEligible?.Invoke(Output) != true)
                    throw new InvalidOperationException("The original Tiantu cannot complete rebinding.");
                Pawn created = IsRebindProject ? Output : Output ?? (route == TiantuAssemblyRoute.Human
                    ? TWLK_TiantuAssemblyConversion.Prepare(donor) : CreateMaterialPawn());
                if (created == null || created.Dead || created.Destroyed)
                    throw new InvalidOperationException("Assembly produced no living pawn.");
                if (created.holdingOwner != contents && !contents.TryAddOrTransfer(created, false))
                    throw new InvalidOperationException("Assembly could not retain its output.");
                output = created;
                if (!IsRebindProject && !appearanceApplied)
                {
                    ApplySelectedAppearance(created);
                    appearanceApplied = true;
                }
                if (route == TiantuAssemblyRoute.Human && !humanTransferCommitted)
                {
                    TWLK_TiantuAssemblyConversion.Commit(donor, created, parent.Map,
                        parent.Position + new IntVec3(-1, 0, -2));
                    humanTransferCommitted = true;
                }
                if (IsBindingProject && !bindingCommitted)
                {
                    if (Donor == null || TWLK_AssemblyHostBinding.Bind?.Invoke(created, Donor) != true)
                        throw new InvalidOperationException("Assembly host binding is not ready.");
                    bindingCommitted = true;
                }
                if (route == TiantuAssemblyRoute.Human) donor = null;
                selectedDonor = null;
                // Migrated old unfinished work retains its original full escrow.
                // Commit that escrow once the old project actually completes.
                if (legacyEscrow)
                {
                    foreach (Thing thing in contents.ToList())
                        if (!(thing is Pawn) && !(thing is Corpse)) thing.Destroy(DestroyMode.Vanish);
                    legacyEscrow = false;
                }
                stage = TiantuAssemblyStage.Completed;
                nextAutomaticCompletionTick = 0;
                return true;
            }
            catch (Exception exception)
            {
                if (HasReadyPawn) { stage = TiantuAssemblyStage.Completed; return true; }
                nextAutomaticCompletionTick = (Find.TickManager?.TicksGame ?? 0) + 600;
                if (parent.IsHashIntervalTick(600))
                    Log.Warning("[TWLK] Assembly completion retained for retry: " + exception);
                return false;
            }
            finally { completing = false; }
        }

        private IEnumerable<IntVec3> ExitCells(Map map)
        {
            IntVec3 preferred = parent.Position + new IntVec3(-1, 0, -2);
            yield return preferred;
            foreach (IntVec3 cell in parent.OccupiedRect().ExpandedBy(1).EdgeCells
                .OrderBy(c => c.DistanceToSquared(preferred))) yield return cell;
        }

        private bool TryDropPawn(Pawn pawn, Map map)
        {
            if (map == null || pawn == null || pawn.Destroyed || pawn.Dead) return false;
            foreach (IntVec3 cell in ExitCells(map).OrderBy(c => c.InBounds(map) && c.GetFirstPawn(map) == null ? 0 : 1))
                if (cell.InBounds(map) && !parent.OccupiedRect().Contains(cell) && cell.Standable(map) &&
                    contents.TryDrop(pawn, cell, map, ThingPlaceMode.Direct, out Thing dropped))
                    return dropped == pawn && pawn.Spawned;
            return false;
        }

        private bool TryReleaseOnMap(Map map)
        {
            bool lostBoundOutput = IsBindingProject && bindingCommitted && Output == null;
            if ((!HasReadyPawn && !lostBoundOutput) || releasing) return false;
            releasing = true;
            Pawn pawn = output;
            try
            {
                // Release the living host first; a blocked output remains the same saved pawn.
                if (IsBindingProject && Donor != null)
                {
                    Pawn host = Donor;
                    if (!TryDropPawn(host, map)) return false;
                    if (host.CurJobDef?.defName == "TWLK_AssemblyHeldDonor") host.jobs.EndCurrentJob(JobCondition.Succeeded, false);
                    donor = null;
                }
                bool success = lostBoundOutput || TryDropPawn(pawn, map);
                if (!success) return false;
                if (rebindPawnLoaded && pawn?.CurJobDef?.defName == "TWLK_AssemblyHeldDonor")
                    pawn.jobs.EndCurrentJob(JobCondition.Succeeded, false);
                output = null;
                committed = false;
                stage = TiantuAssemblyStage.Idle;
                routeSelected = false;
                workLeft = TotalWork;
                donorName = null;
                bindingRequested = false; bindingCommitted = false; selectedCoreDef = null;
                rebindRequested = false; rebindPawnLoaded = false; selectedRebindPawn = null;
                // The donor corpse has its own right-chamber exit. A blocked
                // corpse stays in this persisted owner after the new pawn exits.
                TWLK_TiantuAssemblyConversion.TryEjectPendingCorpses(this);
                foreach (Thing item in contents.ToList())
                    if (!TWLK_TiantuAssemblyConversion.IsConversionCorpse(item))
                        contents.TryDrop(item, parent.Position, map, ThingPlaceMode.Near, out Thing dropped);
                return true;
            }
            catch (Exception exception)
            {
                if (pawn?.Spawned == true)
                { contents.Remove(pawn); output = null; committed = false; stage = TiantuAssemblyStage.Idle; routeSelected = false; return true; }
                Log.Warning("[TWLK] Assembly output retained after release failed: " + exception);
                return false;
            }
            finally { releasing = false; }
        }

        private void ObserveBindingCommit()
        {
            if (IsBindingProject && !bindingCommitted && output != null && donor != null &&
                TWLK_AssemblyHostBinding.IsBoundPair?.Invoke(output, donor) == true)
                bindingCommitted = true;
        }

        public bool ForceAbort()
        {
            ObserveBindingCommit();
            if (stage == TiantuAssemblyStage.Completed) return false;
            if (bindingCommitted) { TryComplete(); return false; }
            // Once donor death has begun, preserve and finish that same transaction.
            // An abort must not discard its only output or orphan the source corpse.
            if (route == TiantuAssemblyRoute.Human && output != null &&
                TWLK_TiantuAssemblyConversion.Registry.FindOutput(output)?.donorDeathStarted == true)
            {
                TryComplete();
                return false;
            }
            if (IsRebindProject && rebindPawnLoaded && Output != null)
            {
                bool wasCommitted = committed;
                committed = false;
                if (!EjectRebindPawn())
                {
                    committed = wasCommitted;
                    return false;
                }
            }
            if (!IsRebindProject && output != null && !HasReadyPawn)
            {
                contents.Remove(output);
                if (!output.Destroyed) output.Destroy(DestroyMode.Vanish);
                output = null;
            }
            if (committed && route == TiantuAssemblyRoute.Human && donor != null && !donor.Dead && !donor.Destroyed)
                donor.Kill(null);
            if (!committed && Donor != null && !EjectDonor()) return false;
            if (IsBindingProject && Donor != null)
            {
                Pawn host = Donor;
                if (!TryDropPawn(host, parent.Map)) return false;
                if (host.CurJobDef?.defName == "TWLK_AssemblyHeldDonor") host.jobs.EndCurrentJob(JobCondition.Succeeded, false);
            }
            donor = null;
            selectedDonor = null;
            committed = false;
            stage = TiantuAssemblyStage.Idle;
            routeSelected = false;
            workLeft = TotalWork;
            humanTransferCommitted = false;
            if (IsRebindProject) output = null;
            bindingRequested = false; bindingCommitted = false; selectedCoreDef = null;
            rebindRequested = false; rebindPawnLoaded = false; selectedRebindPawn = null;
            legacyEscrow = false;
            nextAutomaticCompletionTick = 0;
            if (parent.Map != null) contents.TryDropAll(parent.Position, parent.Map, ThingPlaceMode.Near);
            return true;
        }

        public void Notify_RemovingFromMap()
        {
            if (removing || releasing) return;
            if (committed && route == TiantuAssemblyRoute.Material && stage == TiantuAssemblyStage.Running)
                stage = TiantuAssemblyStage.Paused;
            if (committed && route == TiantuAssemblyRoute.Human && stage == TiantuAssemblyStage.Running)
            {
                removing = true;
                try { ForceAbort(); }
                finally { removing = false; }
            }
        }

        public bool PrepareForDestruction()
        {
            MigrateLegacy();
            ObserveBindingCommit();
            if (committed && route == TiantuAssemblyRoute.Human && stage == TiantuAssemblyStage.Running)
            {
                if (!ForceAbort() && !HasReadyPawn) return false;
            }
            if (committed && route == TiantuAssemblyRoute.Material && !bindingCommitted &&
                (output != null && !HasReadyPawn || NeedsBindingHost))
                if (!ForceAbort()) return false;
            if (committed && route == TiantuAssemblyRoute.Material && Output == null)
            {
                // Destroying an unfinished paid project forfeits its consumed
                // resources; it can never accelerate the remaining work.
                committed = false;
                stage = TiantuAssemblyStage.Idle;
                routeSelected = false;
                workLeft = TotalWork;
            }
            if (IsBindingProject && Donor != null && bindingCommitted && !TryReleaseOnMap(parent.Map)) return false;
            if (Output != null && (!IsRebindProject || bindingCommitted) && !TryReleaseOnMap(parent.Map))
            {
                Pawn pawn = output;
                contents.Remove(pawn);
                Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
                if (!Find.WorldPawns.Contains(pawn)) { contents.TryAddOrTransfer(pawn, false); return false; }
                output = null;
            }
            if (!committed && Donor != null)
            {
                if (!EjectDonor())
                {
                    Pawn pawn = donor;
                    contents.Remove(pawn);
                    Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
                    if (!Find.WorldPawns.Contains(pawn)) { contents.TryAddOrTransfer(pawn, false); return false; }
                    donor = null;
                }
            }
            if (!committed && IsRebindProject && Output != null && rebindPawnLoaded)
            {
                if (!EjectRebindPawn()) return false;
            }
            if (contents.Count > 0 && (parent.Map == null ||
                !contents.TryDropAll(parent.Position, parent.Map, ThingPlaceMode.Near))) return false;
            return true;
        }

        // Historical public API/JobDefs continue to resolve in existing saves.
        public bool Notify_PaidAssemblyCompleted()
        {
            if (HasPaidAssembly) return false;
            route = TiantuAssemblyRoute.Material; routeSelected = true; committed = true; workLeft = 0f;
            appearanceApplied = false;
            nextAutomaticCompletionTick = 0;
            stage = TiantuAssemblyStage.Running;
            TryComplete();
            return true;
        }
        public bool TryGeneratePaidPawn() => HasReadyPawn || (committed && workLeft <= 0f && TryComplete());
        public bool CanOperate(Pawn pawn) => parent.Spawned && PowerOn && pawn != null &&
            pawn.IsColonistPlayerControlled && pawn.Spawned && pawn.Map == parent.Map &&
            pawn.CanReachImmediate(parent, PathEndMode.Touch);
        public bool TryRelease(Pawn pawn) => CanOperate(pawn) && HasReadyPawn && TryReleaseOnMap(parent.Map);
        public override string CompInspectStringExtra() =>
            ("TWLK_ProcessState" + stage).Translate().ToString() +
            (IsActive ? "\n" + Progress.ToStringPercent() : "") +
            (Donor != null ? "\n" + (IsBindingProject ? "TWLK_ProcessHost" : "TWLK_ProcessDonor").Translate(Donor.LabelShortCap).ToString() : "");

    }

    public sealed class RecipeWorker_TWLK_TiantuAssemblyFacility : RecipeWorker
    {
        public override void Notify_IterationCompleted(Pawn billDoer, List<Thing> ingredients)
        {
            base.Notify_IterationCompleted(billDoer, ingredients);
            var facility = billDoer?.CurJob?.bill?.billStack?.billGiver as Building_TWLK_TiantuAssemblyFacility;
            if (facility?.Assembly?.Notify_PaidAssemblyCompleted() != true)
                throw new InvalidOperationException("Legacy assembly completion has no available facility.");
        }
    }

    public sealed class UnfinishedThing_TWLK_TiantuBody : UnfinishedThing
    {
        public override string LabelNoCount => def.label;
        public override string DescriptionDetailed => def.description;
        public override string DescriptionFlavor => def.description;
        public override void SpawnSetup(Map map, bool respawningAfterLoad = false)
        {
            var facility = BoundBill?.billStack?.billGiver as Building_TWLK_TiantuAssemblyFacility;
            if (!respawningAfterLoad && facility != null && facility.OccupiedRect().Contains(Position))
                Position = facility.InteractionCell;
            base.SpawnSetup(map, respawningAfterLoad);
        }
    }

    public sealed class RecipeWorkerCounter_TWLK_TiantuAssemblyFacility : RecipeWorkerCounter
    {
        public override bool CanCountProducts(Bill_Production bill) => false;
        public override int CountProducts(Bill_Production bill) => 0;
    }

    public sealed class JobDriver_TWLK_ReleaseTiantuAssemblyFacility : JobDriver
    {
        private Comp_TWLK_TiantuAssemblyFacility Assembly => job.targetA.Thing?.TryGetComp<Comp_TWLK_TiantuAssemblyFacility>();
        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Assembly == null || !Assembly.HasReadyPawn);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Do(() => { if (!Assembly.TryRelease(pawn)) EndJobWith(JobCondition.Incompletable); });
        }
    }

    public sealed class WorkGiver_TWLK_InitializeAssembly : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForDef(DefDatabase<ThingDef>.GetNamed("TWLK_TiantuAssemblyFacility"));
        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false) => false;
        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false) => null;
    }

    public sealed class JobDriver_TWLK_AssemblyEnterDonor : JobDriver
    {
        private Comp_TWLK_TiantuAssemblyFacility Assembly => job.targetA.Thing?.TryGetComp<Comp_TWLK_TiantuAssemblyFacility>();
        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Assembly == null || !Assembly.CanAcceptEnteringPawn(pawn));
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
            Toil wait = Toils_General.Wait(500, TargetIndex.A);
            wait.FailOnCannotTouch(TargetIndex.A, PathEndMode.InteractionCell);
            wait.WithProgressBarToilDelay(TargetIndex.A);
            yield return wait;
            yield return Toils_General.Do(() => { if (!Assembly.TryAcceptEnteringPawn(pawn)) EndJobWith(JobCondition.Incompletable); });
        }
    }

    public sealed class JobDriver_TWLK_AssemblyCarryDonor : JobDriver
    {
        private Pawn Takee => job.targetA.Thing as Pawn;
        private Comp_TWLK_TiantuAssemblyFacility Assembly => job.targetB.Thing?.TryGetComp<Comp_TWLK_TiantuAssemblyFacility>();
        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed) &&
            pawn.Reserve(job.targetB, job, 1, -1, null, errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            // A pawn is one carried thing. Also normalize jobs queued by older
            // saves before Toils_Haul.ErrorCheckForCarry validates the count.
            job.count = 1;
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOnDespawnedNullOrForbidden(TargetIndex.B);
            this.FailOnAggroMentalState(TargetIndex.A);
            this.FailOn(() => Assembly == null || !Assembly.CanAcceptEnteringPawn(Takee));
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.OnCell).FailOnSomeonePhysicallyInteracting(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.InteractionCell);
            Toil wait = Toils_General.Wait(500, TargetIndex.B);
            wait.FailOnCannotTouch(TargetIndex.B, PathEndMode.InteractionCell);
            wait.WithProgressBarToilDelay(TargetIndex.B);
            yield return wait;
            yield return Toils_General.Do(() => { if (!Assembly.TryAcceptEnteringPawn(Takee)) EndJobWith(JobCondition.Incompletable); });
        }
    }

    public sealed class JobDriver_TWLK_AssemblyHeldDonor : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;
        protected override IEnumerable<Toil> MakeNewToils()
        {
            Toil rest = ToilMaker.MakeToil("TiantuConversionRest");
            rest.initAction = () => asleep = true;
            rest.defaultCompleteMode = ToilCompleteMode.Never;
            yield return rest;
        }
    }

    public sealed class JobDriver_TWLK_AssemblyHaulIngredient : JobDriver
    {
        private Comp_TWLK_TiantuAssemblyFacility Assembly => job.targetB.Thing?.TryGetComp<Comp_TWLK_TiantuAssemblyFacility>();
        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, job.count, null, errorOnFailed) &&
            pawn.Reserve(job.targetB, job, 1, -1, null, errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.B);
            this.FailOn(() => Assembly == null || !Assembly.IsCollecting);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.InteractionCell);
            yield return Toils_General.Do(() =>
            {
                Thing carried = pawn.carryTracker.CarriedThing;
                if (!Assembly.TryAcceptIngredient(carried)) EndJobWith(JobCondition.Incompletable);
            });
        }
    }

    public sealed class WorkGiver_TWLK_AssemblySupply : WorkGiver_Scanner
    {
        private static ThingDef FacilityDef => DefDatabase<ThingDef>.GetNamed("TWLK_TiantuAssemblyFacility");
        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForDef(FacilityDef);
        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn) => pawn.Map.listerBuildings.AllBuildingsColonistOfDef(FacilityDef);
        private Job FindJob(Pawn pawn, Thing t, bool forced)
        {
            var assembly = t.TryGetComp<Comp_TWLK_TiantuAssemblyFacility>();
            if (assembly == null || !assembly.IsCollecting || t.IsForbidden(pawn) ||
                !pawn.CanReserveAndReach(t, PathEndMode.InteractionCell, Danger.Some)) return null;
            Pawn donor = assembly.IsRebindProject
                ? assembly.SelectedRebindPawn ?? assembly.SelectedDonor
                : assembly.SelectedDonor;
            if (donor != null && donor.Downed && donor.Spawned && donor.Map == pawn.Map &&
                assembly.CanAcceptEnteringPawn(donor) && pawn.CanReserveAndReach(donor, PathEndMode.OnCell, Danger.Some))
            {
                Job carry = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("TWLK_AssemblyCarryDonor"), donor, t);
                carry.count = 1;
                return carry;
            }
            Thing ingredient = GenClosest.ClosestThingReachable(pawn.Position, pawn.Map,
                ThingRequest.ForGroup(ThingRequestGroup.HaulableEver), PathEndMode.ClosestTouch,
                TraverseParms.For(pawn), 9999f, item => assembly.CanAcceptIngredient(item) &&
                    !item.IsForbidden(pawn) && pawn.CanReserve(item));
            if (ingredient == null) return null;
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("TWLK_AssemblyHaulIngredient"), ingredient, t);
            job.count = Math.Min(ingredient.stackCount, assembly.Needed(ingredient.def));
            return job;
        }
        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false) => FindJob(pawn, t, forced) != null;
        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false) => FindJob(pawn, t, forced);
    }
}
