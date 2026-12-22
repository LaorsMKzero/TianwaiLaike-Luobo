using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace TWLK
{
    internal static class TWLK_RimTalkVirtualPawnScope
    {
        [ThreadStatic] private static int depth;
        private static bool resolved, applicable;
        internal static MethodInfo InitializeTarget, GenerateTarget;
        internal struct CallState { internal int Previous; internal bool Entered; }
        internal static int Depth => depth;
        internal static bool Prepare()
        {
            if (resolved) return applicable;
            resolved = true;
            Type cache = AccessTools.TypeByName("RimTalk.Data.Cache");
            if (cache == null) return false; // Optional compatibility; no RimTalk assembly reference.
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;
            InitializeTarget = cache.GetMethod("InitializePlayerPawn", flags, null, Type.EmptyTypes, null);
            MethodInfo getPlayer = cache.GetMethod("GetPlayer", flags, null, Type.EmptyTypes, null);
            GenerateTarget = typeof(PawnGenerator).GetMethod("GeneratePawn", flags, null, new[] { typeof(PawnGenerationRequest) }, null);
            MethodInfo relationsSetter = typeof(PawnGenerationRequest).GetProperty(nameof(PawnGenerationRequest.CanGeneratePawnRelations))?.GetSetMethod(false);
            MethodInfo freshSetter = typeof(PawnGenerationRequest).GetProperty(nameof(PawnGenerationRequest.ForceGenerateNewPawn))?.GetSetMethod(false);
            applicable = cache.Assembly.GetName().Name == "RimTalk"
                && InitializeTarget != null && InitializeTarget.ReturnType == typeof(void)
                && getPlayer != null && getPlayer.ReturnType == typeof(Pawn)
                && GenerateTarget != null && GenerateTarget.ReturnType == typeof(Pawn)
                && ValidSetter(relationsSetter) && ValidSetter(freshSetter);
            if (!applicable) Log.Warning("[TWLK] RimTalk virtual-player compatibility degraded: exact public Cache/PawnGenerationRequest API unavailable; optional patches skipped.");
            return applicable;
        }
        private static bool ValidSetter(MethodInfo setter)
        {
            if (setter == null || !setter.IsPublic || setter.IsStatic || setter.ReturnType != typeof(void)) return false;
            ParameterInfo[] parameters = setter.GetParameters();
            return parameters.Length == 1 && parameters[0].ParameterType == typeof(bool);
        }
        internal static void Enter(out CallState state)
        {
            state = new CallState { Previous = depth, Entered = true };
            depth++;
        }
        internal static void Exit(CallState state)
        {
            if (state.Entered) depth = state.Previous;
        }
        internal static void Adjust(ref PawnGenerationRequest request)
        {
            if (depth <= 0) return;
            request.CanGeneratePawnRelations = false;
            request.ForceGenerateNewPawn = true;
        }
    }
    [HarmonyPatch]
    internal static class TWLK_RimTalkVirtualPawn_A_Initialize
    {
        private static bool Prepare() => TWLK_RimTalkVirtualPawnScope.Prepare();
        private static MethodBase TargetMethod() => TWLK_RimTalkVirtualPawnScope.InitializeTarget;
        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        private static void Prefix(out TWLK_RimTalkVirtualPawnScope.CallState __state) => TWLK_RimTalkVirtualPawnScope.Enter(out __state);
        // Void finalizer never replaces or suppresses the original exception.
        [HarmonyFinalizer]
        private static void Finalizer(TWLK_RimTalkVirtualPawnScope.CallState __state) => TWLK_RimTalkVirtualPawnScope.Exit(__state);
    }
    [HarmonyPatch]
    internal static class TWLK_RimTalkVirtualPawn_B_Generate
    {
        private static bool Prepare() => TWLK_RimTalkVirtualPawnScope.Prepare();
        private static MethodBase TargetMethod() => TWLK_RimTalkVirtualPawnScope.GenerateTarget;
        [HarmonyPrefix, HarmonyPriority(Priority.Last)]
        private static void Prefix(ref PawnGenerationRequest request) => TWLK_RimTalkVirtualPawnScope.Adjust(ref request);
    }
}
