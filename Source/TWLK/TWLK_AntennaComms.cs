using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace TWLK
{
    // Mobile counterpart of Building_CommsConsole. It uses native communication
    // targets and dialogs, without spawning a console or relaxing trading rules.
    public static class TWLK_AntennaComms
    {
        public const float ConnectionEnergy = 0.002f;
        private static readonly MethodInfo ShipPermission = AccessTools.Method(typeof(PassingShip), "CanCommunicateWith", new[] { typeof(Pawn) });
        private static readonly MethodInfo LeaderAvailable = AccessTools.Method(typeof(Faction), "LeaderIsAvailableToTalk");

        public static IEnumerable<ICommunicable> Targets(Pawn pawn)
        {
            if (pawn?.Map == null) yield break;
            foreach (PassingShip ship in pawn.Map.passingShipManager.passingShips)
                yield return ship;
            foreach (Faction faction in Find.FactionManager.AllFactionsVisibleInViewOrder)
                if (!faction.temporary && !faction.IsPlayer) yield return faction;
        }

        public static bool CanUse(Pawn pawn, out string reason)
        {
            reason = null;
            if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed || pawn.InMentalState || !pawn.IsColonistPlayerControlled)
                reason = "TWLK_AntennaCommsUnavailable".Translate();
            else if (!TWLK_AntennaAccess.CanCommunicate(pawn))
                reason = "TWLK_AntennaCommsUnavailable".Translate();
            else if (pawn.Map.gameConditionManager.ElectricityDisabled(pawn.Map))
                reason = "CannotUseSolarFlare".Translate();
            else if (!pawn.health.capacities.CapableOf(PawnCapacityDefOf.Talking))
                reason = "IncapableOfCapacity".Translate(PawnCapacityDefOf.Talking.label, pawn.Named("PAWN"));
            else if (ShipPermission == null || LeaderAvailable == null)
                reason = "TWLK_AntennaCommsUnsupported".Translate();
            return reason == null;
        }

        public static bool CanCall(Pawn pawn, ICommunicable target, out string reason)
        {
            if (!CanUse(pawn, out reason)) return false;
            if (target == null || !Targets(pawn).Any(x => ReferenceEquals(x, target)))
                reason = "NoCommsTarget".Translate();
            else if (target is Faction faction)
            {
                if (!(bool)LeaderAvailable.Invoke(faction, null))
                    reason = faction.leader == null ? (string)"LeaderUnavailableNoLeader".Translate()
                        : (string)"LeaderUnavailable".Translate(faction.leader.LabelShort, faction.leader);
            }
            else if (target is PassingShip ship)
            {
                if (ship.Departed || ship.Map != pawn.Map)
                    reason = "NoCommsTarget".Translate();
                else
                {
                    // Invoke the virtual native method, including each native ship subtype's restrictions.
                    AcceptanceReport report = (AcceptanceReport)ShipPermission.Invoke(ship, new object[] { pawn });
                    if (!report.Accepted)
                        reason = report.Reason.NullOrEmpty() ? (string)"TWLK_AntennaCommsUnavailable".Translate() : report.Reason;
                    else if (!Building_OrbitalTradeBeacon.AllPowered(pawn.Map).Any())
                        reason = "MessageNeedBeaconToTradeWithShip".Translate();
                }
            }
            return reason == null;
        }

        public static Gizmo GetGizmo(Pawn pawn)
        {
            UnityEngine.Texture2D icon = ThingDefOf.CommsConsole.uiIcon;
            var command = new Command_Action
            {
                defaultLabel = "TWLK_AntennaCommsLabel".Translate(),
                defaultDesc = "TWLK_AntennaCommsDescription".Translate(),
                icon = icon,
                // CommsConsole.uiIcon is a wide building texture. Without the
                // source proportions the gizmo stretches it into a square.
                iconProportions = icon != null
                    ? new UnityEngine.Vector2(icon.width, icon.height)
                    : UnityEngine.Vector2.one,
                action = () => OpenMenu(pawn)
            };
            if (!CanUse(pawn, out string reason)) command.Disable(reason);
            return command;
        }

        private static void OpenMenu(Pawn pawn)
        {
            if (!CanUse(pawn, out string failure))
            {
                Messages.Message(failure, pawn, MessageTypeDefOf.RejectInput, false);
                return;
            }
            var options = new List<FloatMenuOption>();
            foreach (ICommunicable target in Targets(pawn).ToList())
            {
                ICommunicable captured = target;
                string label = "CallOnRadio".Translate(target.GetCallLabel());
                if (target is Faction faction)
                    label += " (" + faction.PlayerRelationKind.GetLabelCap() + ", " + faction.PlayerGoodwill.ToStringWithSign() + ")";
                bool allowed = CanCall(pawn, target, out string reason);
                if (!allowed) label += " (" + reason + ")";
                options.Add(new FloatMenuOption(label, allowed ? (Action)(() => OrderCall(pawn, captured)) : null));
            }
            if (options.Count == 0) options.Add(new FloatMenuOption("NoCommsTarget".Translate(), null));
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private static void OrderCall(Pawn pawn, ICommunicable target)
        {
            // The antenna is the communication device: connect immediately instead
            // of ordering a 120-tick job. Native TryOpenComms still handles the
            // actual faction/ship dialog and all of its rules.
            Connect(pawn, target);
        }

        public static bool Connect(Pawn pawn, ICommunicable target)
        {
            if (!CanCall(pawn, target, out string reason))
            {
                Messages.Message(reason, pawn, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            // All known native rejection conditions are checked before charging.
            // TrySpend also refuses a payment that would itself suspend the pawn (v2 R1
            // rule), so a successful charge always leaves the caller able to complete the call.
            if (!TWLK_AntennaAccess.TrySpend(pawn, ConnectionEnergy))
            {
                Messages.Message("TWLK_AntennaCommsInsufficientEnergy".Translate(), pawn, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            target.TryOpenComms(pawn);
            PlayerKnowledgeDatabase.KnowledgeDemonstrated(ConceptDefOf.OpeningComms, KnowledgeAmount.Total);
            return true;
        }

        public static void AnnounceTradeShips(Map map)
        {
            Pawn receiver = map.mapPawns.FreeColonists.FirstOrDefault(p => CanUse(p, out _));
            if (receiver == null) return;
            foreach (TradeShip ship in map.passingShipManager.passingShips.OfType<TradeShip>())
            {
                if (ship.WasAnnounced || ship.Departed) continue;
                TaggedString text = "TraderArrival".Translate(ship.name, ship.def.label,
                    ship.Faction == null ? "TraderArrivalNoFaction".Translate() : "TraderArrivalFromFaction".Translate(ship.Faction.Named("FACTION")));
                var parms = new IncidentParms { target = map, traderKind = ship.TraderKind };
                IncidentWorker.SendIncidentLetter(ship.def.LabelCap, text, LetterDefOf.PositiveEvent, parms, LookTargets.Invalid, null);
                ship.WasAnnounced = true;
            }
        }
    }

    public class JobDriver_TWLK_AntennaCommunicate : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => !TWLK_AntennaComms.CanCall(pawn, job.commTarget, out _));
            yield return Toils_General.Wait(120);
            Toil connect = ToilMaker.MakeToil("TWLK_AntennaConnect");
            connect.initAction = () => TWLK_AntennaComms.Connect(pawn, job.commTarget);
            connect.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return connect;
        }
    }

    public class MapComponent_TWLK_AntennaComms : MapComponent
    {
        public MapComponent_TWLK_AntennaComms(Map map) : base(map) { }
        public override void MapComponentTick()
        {
            if (Find.TickManager.TicksGame % 250 == 0) TWLK_AntennaComms.AnnounceTradeShips(map);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    internal static class Patch_TWLK_AntennaCommsGizmos
    {
        private static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, Pawn __instance)
        {
            foreach (Gizmo gizmo in __result) yield return gizmo;
            // Access is the shared race/hardware/power boundary; do not expose controls to NPCs.
            if (__instance.IsColonistPlayerControlled && TWLK_TiantuUtility.IsTiantuPawn(__instance))
                yield return TWLK_AntennaComms.GetGizmo(__instance);
        }
    }

    [HarmonyPatch(typeof(PassingShip), nameof(PassingShip.Depart))]
    internal static class Patch_TWLK_AntennaShipDeparture
    {
        private static void Prefix(PassingShip __instance)
        {
            Map map = __instance.Map;
            // The native method already announces departure when any colonist console exists.
            if (map == null || map.listerBuildings.ColonistsHaveBuilding(b => b.def.IsCommsConsole)) return;
            if (map.mapPawns.FreeColonists.Any(p => TWLK_AntennaComms.CanUse(p, out _)))
                Messages.Message("MessageShipHasLeftCommsRange".Translate(__instance.FullTitle), MessageTypeDefOf.SituationResolved);
        }
    }
}
