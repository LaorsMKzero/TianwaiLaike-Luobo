using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Optional adapter for NHT's doll only. Its overview, operations and hediff
    // widgets retain their own rendering and controls; no other mod is patched.
    [HarmonyPatch]
    public static class TWLK_NiceHealthTabReplacement
    {
        private const string PackageId = "andromeda.nicehealthtab";
        internal const float DollColumnWidth = 213.40001f;
        internal static readonly MethodInfo DrawWindow = FindMethod("NiceHealthTab.NewTabViewRenderer", "DrawWindow",
            typeof(Rect), typeof(Pawn), typeof(bool), typeof(bool), typeof(Thing), typeof(bool));
        internal static readonly MethodInfo LegacyDraw = FindMethod("NiceHealthTab.LegacyTabViewRenderer", "Draw",
            typeof(Rect), typeof(Pawn), typeof(bool), typeof(bool));
        internal static readonly MethodInfo WindowWidth = FindMethod("NiceHealthTab.NewTabViewRenderer", "WindowWidthFor", typeof(Pawn));
        private static readonly Type SettingsType = AccessTools.TypeByName("NiceHealthTab.NiceHediffTabSettings");
        private static readonly PropertyInfo UseLegacy = SettingsType == null ? null : AccessTools.Property(SettingsType, "UseLegacyTab");
        private static readonly FieldInfo ShowVanilla = SettingsType == null ? null : AccessTools.Field(SettingsType, "ShowVanilla");
        private static readonly MethodInfo NonHumanlike = AccessTools.Method(typeof(WildManUtility), "NonHumanlikeOrWildMan", new[] { typeof(Pawn) });
        internal static bool DollHookInstalled;
        [ThreadStatic] internal static ITab_Pawn_Health SizingTab;

        private static MethodInfo FindMethod(string type, string method, params Type[] parameters)
        {
            var target = AccessTools.TypeByName(type);
            return target == null ? null : AccessTools.DeclaredMethod(target, method, parameters);
        }

        internal static bool Available => ModsConfig.IsActive(PackageId)
            && DrawWindow?.ReturnType == typeof(bool) && LegacyDraw?.ReturnType == typeof(bool)
            && WindowWidth?.ReturnType == typeof(float) && NonHumanlike != null
            && UseLegacy?.PropertyType == typeof(bool) && ShowVanilla?.FieldType == typeof(bool);

        internal static bool SelectedTiantu(Pawn pawn)
        {
            // Extension profiles do not opt other races into this adapter.
            if (pawn?.def?.defName != TWLK_TiantuUtility.TiantuRaceDefName || Current.Game == null) return false;
            Thing selected = Find.Selector.SingleSelectedThing;
            return pawn == (selected as Pawn ?? (selected as Corpse)?.InnerPawn);
        }

        internal static bool Replaces(Pawn pawn) => TWLK_TiantuHealthVisualization.TabDrawActive
            && TWLK_TiantuHealthVisualization.ActiveTab != null && SelectedTiantu(pawn);

        [HarmonyPrepare]
        public static bool Prepare()
        {
            if (ModsConfig.IsActive(PackageId) && !Available)
                Log.WarningOnce("[TWLK] Nice Health Tab doll adapter: optional API unavailable; retaining NHT behavior.", 241024071);
            return Available;
        }

        public static MethodBase TargetMethod() => DrawWindow;

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            DollHookInstalled = false;
            var matches = new List<int>();
            for (int index = 0; index < code.Count; index++)
                if (code[index].Calls(NonHumanlike)) matches.Add(index);
            // This local condition owns NHT's doll geometry, drawing, context
            // and filters. Never patch the global race predicate.
            if (matches.Count != 1 || matches[0] == 0 || matches[0] + 3 >= code.Count
                || code[matches[0] - 1].opcode != OpCodes.Ldarg_2
                || code[matches[0] + 1].opcode != OpCodes.Ldc_I4_0
                || code[matches[0] + 2].opcode != OpCodes.Ceq
                || code[matches[0] + 3].opcode != OpCodes.Stloc_0
                || !code.Any(x => x.opcode == OpCodes.Ldc_R4
                && x.operand is float width && Mathf.Abs(width - DollColumnWidth) < 0.001f))
            {
                Log.WarningOnce("[TWLK] Nice Health Tab doll adapter: layout anchor changed; retaining NHT behavior.", 241024072);
                return code;
            }
            code.InsertRange(matches[0] + 1, new[] {
                new CodeInstruction(OpCodes.Ldarg_2),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(TWLK_NiceHealthTabReplacement), nameof(WithoutDoll)))
            });
            DollHookInstalled = true;
            return code;
        }

        public static bool WithoutDoll(bool original, Pawn pawn) => original || Replaces(pawn);

        internal static bool Resizes(Pawn pawn) => DollHookInstalled && SizingTab != null && SelectedTiantu(pawn)
            && !(bool)UseLegacy.GetValue(null, null) && !(bool)ShowVanilla.GetValue(null);
    }

    [HarmonyPatch]
    public static class TWLK_NiceHealthTabReplacementWidth
    {
        [HarmonyPrepare] public static bool Prepare() => TWLK_NiceHealthTabReplacement.Available;
        public static MethodBase TargetMethod() => TWLK_NiceHealthTabReplacement.WindowWidth;
        [HarmonyPriority(Priority.Last)]
        public static void Postfix(Pawn pawn, ref float __result)
        {
            if (TWLK_NiceHealthTabReplacement.Resizes(pawn)
                && __result > TWLK_NiceHealthTabReplacement.DollColumnWidth)
                __result -= TWLK_NiceHealthTabReplacement.DollColumnWidth;
        }
    }

    [HarmonyPatch(typeof(InspectTabBase), "UpdateSize")]
    public static class TWLK_NiceHealthTabReplacementSizeScope
    {
        public struct ScopeState
        {
            internal ITab_Pawn_Health Previous;
            internal bool Entered;
        }
        [HarmonyPrepare] public static bool Prepare() => TWLK_NiceHealthTabReplacement.Available;
        public static void Prefix(InspectTabBase __instance, out ScopeState __state)
        {
            __state = new ScopeState { Previous = TWLK_NiceHealthTabReplacement.SizingTab, Entered = true };
            TWLK_NiceHealthTabReplacement.SizingTab = __instance as ITab_Pawn_Health;
        }
        public static Exception Finalizer(Exception __exception, ScopeState __state)
        {
            // A foreign prefix may skip this prefix. A default state must not
            // erase a surrounding sizing scope in that case.
            if (__state.Entered) TWLK_NiceHealthTabReplacement.SizingTab = __state.Previous;
            return __exception;
        }
    }

    [HarmonyPatch]
    public static class TWLK_NiceHealthTabReplacementLegacy
    {
        [HarmonyPrepare] public static bool Prepare() => TWLK_NiceHealthTabReplacement.Available;
        public static MethodBase TargetMethod() => TWLK_NiceHealthTabReplacement.LegacyDraw;
        public static bool Prefix(Pawn pawn, ref bool __result)
        {
            if (!TWLK_NiceHealthTabReplacement.Replaces(pawn)) return true;
            // Legacy bundles its doll into the list renderer. Request its
            // existing vanilla-list fallback, retaining NHT's card/left summary.
            __result = false;
            return false;
        }
    }
}
