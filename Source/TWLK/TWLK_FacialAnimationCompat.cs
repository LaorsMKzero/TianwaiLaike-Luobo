using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using HarmonyLib;
using Verse;

namespace TWLK
{
    public static class TWLK_FacialAnimationCompat
    {
        public static readonly bool IsActive = ModLister.GetActiveModWithIdentifier("Nals.FacialAnimation") != null;
        private static readonly FieldInfo CompsByType = AccessTools.Field(typeof(ThingWithComps), "compsByType");
        private static readonly MethodInfo CheckDrawing =
            AccessTools.Method("FacialAnimation.DrawFaceGraphicsComp:CheckEnableDrawing");

        private static Action<Pawn> ensureAdaptation;
        private static Func<Pawn, bool> drawingAllowed;
        private static volatile bool adapterReady;
        public static bool AdapterReady { get => adapterReady; private set => adapterReady = value; }
        private static readonly object FallbackGate = new object();
        private static volatile bool runtimeFallbackPending;
        private static volatile bool runtimeFallbackQueued;
        private static volatile bool runtimeFallbackCompleted;
        private static Pawn failedDrawingPawn;
        private static Harmony mainHarmony;
        private static readonly HashSet<MethodBase> nativeIsolationTargets = new HashSet<MethodBase>();
        public static bool NativeFallbackActive => runtimeFallbackCompleted;

        public static bool ShouldUseOrdinaryFA(Pawn pawn)
        {
            return IsActive && AdapterReady && TWLK_TiantuOrdinaryFaceUtility.SupportsLayeredFace(pawn) &&
                // A missing ordinary Face Def must keep the authored vanilla head
                // fallback; FA must never be enabled solely because its mod is active.
                TWLK_TiantuOrdinaryFaceUtility.Face(pawn) != null &&
                DrawingAllowed(pawn);
        }

        public static bool ShouldUseDedicatedFA(Pawn pawn) =>
            IsActive && AdapterReady && TWLK_TiantuProfiles.HasTusiYuanProfile(pawn) &&
            !TWLK_TiantuOrdinaryFaceUtility.SupportsLayeredFace(pawn) &&
            DrawingAllowed(pawn);

        private static bool DrawingAllowed(Pawn pawn)
        {
            Func<Pawn, bool> probe = drawingAllowed;
            if (!AdapterReady || probe == null) return false;
            try { return probe(pawn); }
            catch (Exception exception)
            {
                lock (FallbackGate)
                {
                    if (runtimeFallbackPending || runtimeFallbackQueued || runtimeFallbackCompleted) return false;
                    AdapterReady = false;
                    drawingAllowed = null;
                    ensureAdaptation = null;
                    failedDrawingPawn = pawn;
                    runtimeFallbackPending = true;
                }
                TWLK_PatchSafety.Degraded("fa-runtime-probe", "drawing probe threw " + exception.GetType().Name + "; adapter disabled, Native isolation queued outside node enumeration");
                return false;
            }
        }

        private static void RuntimeFallbackPump()
        {
            // Only a fixed pending flag on ordinary frames. No global scan until
            // the one failure transition, and no component removal in a query.
            if (!runtimeFallbackPending || !UnityData.IsInMainThread || Current.Game == null) return;
            lock (FallbackGate)
            {
                if (!runtimeFallbackPending || runtimeFallbackQueued) return;
                runtimeFallbackPending = false;
                runtimeFallbackQueued = true;
            }
            try
            {
                LongEventHandler.QueueLongEvent(CompleteRuntimeFallback, "LoadingGame", false,
                    exception => TWLK_PatchSafety.Degraded("fa-runtime-fallback", "deferred recovery failed: " + exception.GetType().Name));
            }
            catch (Exception exception)
            {
                TWLK_PatchSafety.Degraded("fa-runtime-fallback", "could not queue recovery: " + exception.GetType().Name + "; adapter remains disabled, no retry loop");
            }
        }

        private static void CompleteRuntimeFallback()
        {
            if (Current.Game == null || !UnityData.IsInMainThread)
            {
                TWLK_PatchSafety.Degraded("fa-runtime-fallback", "game changed during queued recovery; adapter remains disabled, no unsafe component mutation");
                return;
            }
            bool isolated = InstallNativeIsolation(mainHarmony);
            var pawns = new HashSet<Pawn>();
            if (failedDrawingPawn != null) pawns.Add(failedDrawingPawn);
            foreach (Map map in Find.Maps.ToArray())
            {
                foreach (Pawn pawn in map.mapPawns.AllPawns.ToArray()) pawns.Add(pawn);
                foreach (Corpse corpse in map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).OfType<Corpse>())
                    if (corpse.InnerPawn != null) pawns.Add(corpse.InnerPawn);
            }
            foreach (Pawn pawn in pawns)
            {
                if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || pawn.Destroyed) continue;
                bool rebuilt = false;
                TWLK_PatchSafety.Run("fa-runtime-pawn:" + pawn.ThingID, () =>
                {
                    StripPawnComps(pawn);
                    pawn.Drawer?.renderer?.SetAllGraphicsDirty();
                    RimWorld.PortraitsCache.SetDirty(pawn);
                    rebuilt = true;
                });
                isolated &= rebuilt;
            }
            failedDrawingPawn = null;
            runtimeFallbackCompleted = isolated;
            TWLK_PatchSafety.CaptureOwned(mainHarmony);
            if (isolated) Log.Warning("[TWLK] Failed FA adapter isolated once; loaded Tiantu face graphs will rebuild through Native. FA animation semantics are unavailable until a new process.");
        }

        public static void InstallPatches(Harmony harmony)
        {
            if (!IsActive) return;
            mainHarmony = harmony;
            MethodInfo pump = TWLK_PatchSafety.ExactMethod(typeof(Root_Play), "Update", typeof(void), Type.EmptyTypes);
            if (pump != null)
                TWLK_PatchSafety.Run("fa-runtime-fallback-pump", () => harmony.Patch(pump, postfix: new HarmonyMethod(typeof(TWLK_FacialAnimationCompat), nameof(RuntimeFallbackPump))));
            else TWLK_PatchSafety.Degraded("fa-runtime-fallback-pump", "Root_Play.Update unavailable; runtime probe still disables adapter, deferred component isolation unavailable");
            // Dedicated owner is a transaction boundary for this optional
            // adapter, including its texture and expression hooks.
            var adapter = new Harmony("TWLK.Tiantu.FAAdapter");
            AdapterReady = false;
            ensureAdaptation = null;
            try
            {
                Type bridge = AccessTools.TypeByName("TWLK.FA.Bridge");
                MethodInfo initialize = bridge == null ? null : AccessTools.Method(bridge, "Initialize");
                if (initialize != null && (bool)initialize.Invoke(null, new object[] { adapter }))
                {
                    if (CheckDrawing == null || !CheckDrawing.IsStatic || CheckDrawing.ReturnType != typeof(bool) ||
                        !CheckDrawing.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(new[] { typeof(Pawn) }))
                        throw new MissingMethodException("FA drawing probe is not static bool(Pawn)");
                    drawingAllowed = (Func<Pawn, bool>)Delegate.CreateDelegate(typeof(Func<Pawn, bool>), CheckDrawing);
                    ensureAdaptation = (Action<Pawn>)Delegate.CreateDelegate(typeof(Action<Pawn>), AccessTools.Method(bridge, "EnsureComponents"));
                    TWLK_PatchSafety.CaptureOwned(adapter);
                    AdapterReady = true;
                    Log.Message("[TWLK] Tiantu Facial Animation full-face adaptation enabled.");
                    return;
                }
            }
            catch (Exception exception)
            {
                Log.Error("[TWLK] FA adapter initialization failed; retaining the original head. " + (exception.InnerException ?? exception));
            }
            InstallNativeIsolation(harmony);
        }

        private static bool InstallNativeIsolation(Harmony harmony)
        {
            bool complete = true;
            var adapter = new Harmony("TWLK.Tiantu.FAAdapter");
            bool rolledBack = false;
            TWLK_PatchSafety.Run("fa-adapter-rollback", () =>
            {
                adapter.UnpatchAll(adapter.Id);
                rolledBack = !adapter.GetPatchedMethods().Any();
            });
            complete &= rolledBack;
            TWLK_PatchSafety.ForgetOwner(adapter.Id);
            AdapterReady = false;
            ensureAdaptation = null;
            drawingAllowed = null;
            bool raceStripped = false;
            TWLK_PatchSafety.Run("fa-strip-race-components", () => { StripRaceDefComps(); raceStripped = true; });
            complete &= raceStripped;
            if (CheckDrawing != null) complete &= InstallIsolationTarget(harmony, CheckDrawing, nameof(DisableDrawing));
            else { complete = false; TWLK_PatchSafety.Degraded("fa-native-isolation", "drawing entry missing; cannot promise complete FA isolation"); }
            Type drawFace = AccessTools.TypeByName("FacialAnimation.DrawFaceGraphicsComp");
            Type[] types = Type.EmptyTypes;
            if (drawFace?.Assembly != null)
                TWLK_PatchSafety.Run("fa-native-type-list", () => types = drawFace.Assembly.GetTypes());
            else complete = false;
            if (types.Length == 0) complete = false;
            int nodeEntries = 0;
            foreach (Type type in types)
            {
                if (type?.Namespace != "FacialAnimation" || !typeof(ThingComp).IsAssignableFrom(type)) continue;
                MethodInfo nodes = TWLK_PatchSafety.ExactMethod(type, "CompRenderNodes", typeof(List<PawnRenderNode>), Type.EmptyTypes);
                if (nodes != null) { nodeEntries++; complete &= InstallIsolationTarget(harmony, nodes, nameof(SkipFaceNodes)); }
            }
            if (nodeEntries == 0) complete = false;
            if (complete) Log.Warning("[TWLK] Optional FA adapter unavailable; Tiantu-only Native isolation entries installed.");
            return complete;
        }

        private static bool InstallIsolationTarget(Harmony harmony, MethodInfo target, string hook)
        {
            if (nativeIsolationTargets.Contains(target))
            {
                MethodInfo prior = AccessTools.Method(typeof(TWLK_FacialAnimationCompat), hook);
                if (Harmony.GetPatchInfo(target)?.Prefixes.Any(patch => patch.owner == harmony.Id && patch.PatchMethod == prior) == true) return true;
                nativeIsolationTargets.Remove(target);
            }
            bool installed = false;
            TWLK_PatchSafety.Run("fa-native-isolation:" + target.DeclaringType.Name + "." + target.Name, () =>
            {
                MethodInfo method = AccessTools.Method(typeof(TWLK_FacialAnimationCompat), hook);
                harmony.Patch(target, prefix: new HarmonyMethod(method));
                installed = Harmony.GetPatchInfo(target)?.Prefixes.Any(patch => patch.owner == harmony.Id && patch.PatchMethod == method) == true;
                if (installed) nativeIsolationTargets.Add(target);
            });
            return installed;
        }

        public static void EnsureComponents(Pawn pawn)
        {
            if (!IsActive || !TWLK_TiantuUtility.IsTiantuPawn(pawn)) return;
            if (ensureAdaptation != null) ensureAdaptation(pawn);
            else StripPawnComps(pawn);
        }

        private static bool DisableDrawing(Pawn __0, ref bool __result)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(__0)) return true;
            __result = false;
            return false;
        }

        private static bool SkipFaceNodes(ThingComp __instance, ref List<PawnRenderNode> __result)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(__instance?.parent as Pawn)) return true;
            __result = new List<PawnRenderNode>();
            return false;
        }

        // The optional companion (assembly TWLK.FacialAnimation, type TWLK.FA.Bridge)
        // owns expression drawing for this race. When it is present the race keeps its
        // FA components so the native FA settings page can list and configure Tiantu;
        // without it, stripping stays the safe isolation path. Probing the type as well
        // as the assembly name also covers a companion that failed to load one of its
        // own dependencies: the page still gets the race, while drawing stays disabled
        // because the adapter was never installed.
        private static bool CompanionAdapterLoaded =>
            AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "TWLK.FacialAnimation") ||
            AccessTools.TypeByName("TWLK.FA.Bridge") != null;

        private static void StripRaceDefComps()
        {
            if (CompanionAdapterLoaded) return;
            ThingDef race = DefDatabase<ThingDef>.GetNamedSilentFail("TWLK_Tiantu");
            if (race?.comps == null) return;
            race.comps = new List<CompProperties>(race.comps);
            race.comps.RemoveAll(props => IsFaceComponent(props?.compClass));
        }

        private static void StripPawnComps(Pawn pawn)
        {
            if (!IsActive || !TWLK_TiantuUtility.IsTiantuPawn(pawn) || pawn.AllComps == null) return;
            if (CompsByType == null || CompsByType.IsStatic || CompsByType.FieldType.IsValueType)
                throw new MissingFieldException("Cannot invalidate the pawn component cache; no unsafe component removal attempted.");
            int removed = pawn.AllComps.RemoveAll(comp =>
                comp != null && IsFaceComponent(comp.GetType()));
            if (removed > 0)
            {
                CompsByType.SetValue(pawn, null);
            }
        }

        // Keep the main assembly independent of the optional adapter's types.
        private static bool IsFaceComponent(Type type) => type != null && (type.Namespace == "FacialAnimation"
            || type.FullName == "TWLK.FA.ExpressionComp");
    }
}
