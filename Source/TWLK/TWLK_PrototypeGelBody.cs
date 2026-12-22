using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Installed on the chassis as an implant; the underlying body tree remains intact.
    public static class TWLK_PrototypeGelBody
    {
        public const string HediffName = "TWLK_PrototypeGelBody";
        public const string TexturePath = "Things/Pawn/Tiantu/PrototypeGelBody/Body";
        private sealed class State { internal int Count = -1; internal int Tick = int.MinValue; internal int MaintenanceTick = int.MinValue; internal bool Active; }
        private static readonly ConditionalWeakTable<Pawn, State> states = new ConditionalWeakTable<Pawn, State>();
        [ThreadStatic] internal static Pawn RestoringPawn;
        [ThreadStatic] internal static Apparel RestoringApparel;
        private static readonly HashSet<string> AllowedArmor = new HashSet<string>(StringComparer.Ordinal)
        {
            "TWLK_Apparel_RiotVest", "TWLK_Apparel_TacticalVest", "TWLK_Apparel_HeavyVest",
            "TWLK_Apparel_FaceArmor", "TWLK_Apparel_RiotHelmet", "TWLK_Apparel_TacticalHelmet",
            "TWLK_Apparel_HeavyHelmet", "TWLK_Apparel_ExtraArmorModule"
        };

        public static bool Active(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || pawn.health?.hediffSet?.hediffs == null) return false;
            var list = pawn.health.hediffSet.hediffs;
            var state = states.GetOrCreateValue(pawn);
            int tick = Find.TickManager?.TicksGame ?? -1;
            if (state.Count == list.Count && state.Tick == tick) return state.Active;
            state.Active = list.Any(h => h.def.defName == HediffName);
            state.Count = list.Count;
            state.Tick = tick;
            return state.Active;
        }

        public static bool Allows(ThingDef def) => def?.apparel == null || AllowedArmor.Contains(def.defName) ||
            TWLK_VanillaUtilityCompatibility.AllowsApparel(def) ||
            def.GetModExtension<TWLK_GelBodyApparelCompatibility>()?.allowed == true;

        public static void Refresh(Pawn pawn)
        {
            if (pawn == null) return;
            states.GetOrCreateValue(pawn).Count = -1;
            foreach (var stat in ControlledStats())
            {
                // Explicit cached requests must also change immediately after surgery.
                var cache = AccessTools.Field(typeof(StatWorker), "temporaryStatCache")?.GetValue(stat.Worker) as IDictionary;
                cache?.Remove(pawn);
            }
            EnforceApparel(pawn);
            if (pawn.Drawer?.renderer != null) pawn.Drawer.renderer.SetAllGraphicsDirty();
        }

        public static void EnforceApparel(Pawn pawn)
        {
            if (!Active(pawn) || pawn.apparel == null) return;
            foreach (var apparel in pawn.apparel.WornApparel.ToArray())
            {
                if (Allows(apparel.def)) continue;
                if (pawn.Spawned && pawn.Map != null && pawn.apparel.TryDrop(apparel, out _, pawn.Position, false)) continue;
                if (pawn.inventory?.innerContainer == null) continue;
                try
                {
                    pawn.apparel.Remove(apparel);
                    pawn.inventory.innerContainer.TryAdd(apparel);
                }
                finally
                {
                    // Preserve the same object even if another inventory patch throws.
                    if (!apparel.Destroyed && !apparel.Spawned && apparel.ParentHolder == null &&
                        !pawn.apparel.WornApparel.Contains(apparel))
                    {
                        Pawn priorPawn = RestoringPawn; Apparel priorApparel = RestoringApparel;
                        try { RestoringPawn = pawn; RestoringApparel = apparel; pawn.apparel.Wear(apparel, false); }
                        finally { RestoringPawn = priorPawn; RestoringApparel = priorApparel; }
                    }
                }
            }
        }

        public static IEnumerable<StatDef> ControlledStats()
        {
            yield return StatDefOf.ArmorRating_Sharp;
            yield return StatDefOf.ArmorRating_Blunt;
            yield return StatDefOf.ArmorRating_Heat;
            yield return StatDefOf.ComfyTemperatureMin;
            yield return StatDefOf.ComfyTemperatureMax;
        }

        public static bool FinalValue(StatDef stat, out float value)
        {
            value = 0;
            if (stat == StatDefOf.ComfyTemperatureMin) { value = -100f; return true; }
            if (stat == StatDefOf.ComfyTemperatureMax) { value = 100f; return true; }
            if (stat == StatDefOf.ArmorRating_Sharp || stat == StatDefOf.ArmorRating_Blunt || stat == StatDefOf.ArmorRating_Heat)
            { value = 1f; return true; }
            return false;
        }

        public static Graphic Graphic() => GraphicDatabase.Get<Graphic_Multi>(TexturePath,
            ShaderDatabase.Cutout, Vector2.one, Color.white);

        public static void Maintain(Pawn pawn, int delta = 1)
        {
            if (pawn == null) return;
            int tick = Find.TickManager?.TicksGame ?? 0;
            if ((tick + pawn.thingIDNumber) % 250 >= Math.Min(250, Math.Max(1, delta))) return;
            var state = states.GetOrCreateValue(pawn);
            if (state.MaintenanceTick == tick) return;
            state.MaintenanceTick = tick;
            state.Count = -1;
            EnforceApparel(pawn);
        }
    }

    // Explicit opt-in for future authored armor; ordinary clothes never qualify by armor stats alone.
    public sealed class TWLK_GelBodyApparelCompatibility : DefModExtension { public bool allowed = true; }

    public sealed class TWLK_HediffCompProperties_PrototypeGelBody : HediffCompProperties
    {
        public TWLK_HediffCompProperties_PrototypeGelBody() { compClass = typeof(TWLK_HediffComp_PrototypeGelBody); }
    }

    public sealed class TWLK_HediffComp_PrototypeGelBody : HediffComp
    {
        public override void CompPostPostAdd(DamageInfo? dinfo) { TWLK_PrototypeGelBody.Refresh(Pawn); }
        public override void CompPostPostRemoved() { TWLK_PrototypeGelBody.Refresh(Pawn); }
        public override void CompExposeData()
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                LongEventHandler.ExecuteWhenFinished(() => TWLK_PrototypeGelBody.Refresh(Pawn));
        }
        public override void CompPostTick(ref float severityAdjustment)
        {
            TWLK_PrototypeGelBody.Maintain(Pawn);
        }
    }

    [HarmonyPatch(typeof(TWLK_TiantuEquipmentUtility), nameof(TWLK_TiantuEquipmentUtility.CanUseTiantuThing))]
    public static class TWLK_Patch_GelBodyEquipment
    {
        public static void Postfix(Pawn pawn, ThingDef def, ref string reason, ref bool __result)
        {
            // Wear itself calls PawnCanWear in 1.7. Let the exact preservation
            // operation pass this second gate as well as the direct Wear gate.
            if (TWLK_PrototypeGelBody.RestoringPawn == pawn &&
                TWLK_PrototypeGelBody.RestoringApparel?.def == def) return;
            if (__result && TWLK_PrototypeGelBody.Active(pawn) && !TWLK_PrototypeGelBody.Allows(def))
            { __result = false; reason = "TWLK_GelBodyApparelBlocked".Translate(); }
        }
    }

    // 1.7 interval ticking keeps the same low-frequency fallback without changing 1.6 build references.
    [HarmonyPatch]
    public static class TWLK_Patch_GelBodyInterval
    {
        private static System.Reflection.MethodBase Interval() => AccessTools.Method(typeof(HediffComp),
            "CompPostTickInterval", new Type[] { typeof(float).MakeByRefType(), typeof(int) });
        public static bool Prepare() => Interval() != null;
        public static System.Reflection.MethodBase TargetMethod() => Interval();
        public static void Postfix(HediffComp __instance, int delta)
        { if (__instance is TWLK_HediffComp_PrototypeGelBody) TWLK_PrototypeGelBody.Maintain(__instance.Pawn, delta); }
    }

    [HarmonyPatch(typeof(Pawn_ApparelTracker), nameof(Pawn_ApparelTracker.Wear))]
    public static class TWLK_Patch_GelBodyWear
    {
        public static bool Prefix(Pawn_ApparelTracker __instance, Apparel newApparel) =>
            (TWLK_PrototypeGelBody.RestoringPawn == __instance.pawn && TWLK_PrototypeGelBody.RestoringApparel == newApparel) ||
            !TWLK_PrototypeGelBody.Active(__instance.pawn) ||
            TWLK_PrototypeGelBody.Allows(newApparel?.def);
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.SpawnSetup))]
    public static class TWLK_Patch_GelBodySpawn
    {
        public static void Postfix(Pawn __instance)
        { if (TWLK_PrototypeGelBody.Active(__instance)) TWLK_PrototypeGelBody.Refresh(__instance); }
    }

    [HarmonyPatch(typeof(StatWorker), nameof(StatWorker.GetValue), new Type[] { typeof(StatRequest), typeof(bool) })]
    public static class TWLK_Patch_GelBodyStats
    {
        [HarmonyPriority(int.MinValue)]
        public static void Postfix(StatRequest req, StatDef ___stat, ref float __result)
        {
            if (TWLK_PrototypeGelBody.FinalValue(___stat, out float value) && req.HasThing &&
                TWLK_PrototypeGelBody.Active(req.Thing as Pawn)) __result = value;
        }
    }

    [HarmonyPatch(typeof(StatWorker), nameof(StatWorker.GetExplanationFull))]
    public static class TWLK_Patch_GelBodyStatExplanation
    {
        public static bool Prefix(StatRequest req, StatDef ___stat, ref string __result)
        {
            if (!TWLK_PrototypeGelBody.FinalValue(___stat, out float value) || !req.HasThing ||
                !TWLK_PrototypeGelBody.Active(req.Thing as Pawn)) return true;
            string shown = ___stat == StatDefOf.ComfyTemperatureMin || ___stat == StatDefOf.ComfyTemperatureMax
                ? value.ToStringTemperature() : value.ToStringPercent();
            __result = ___stat.LabelCap + ": " + shown + "\n\n" + "TWLK_GelBodyStatExplanation".Translate();
            return false;
        }
    }

    [HarmonyPatch(typeof(PawnRenderNode_Body), nameof(PawnRenderNode_Body.GraphicFor))]
    public static class TWLK_Patch_GelBodyGraphic
    {
        [HarmonyPriority(int.MinValue)]
        public static void Postfix(Pawn pawn, ref Graphic __result)
        { if (TWLK_PrototypeGelBody.Active(pawn) && pawn.Drawer.renderer.CurRotDrawMode != RotDrawMode.Dessicated)
                __result = TWLK_PrototypeGelBody.Graphic(); }
    }

    [HarmonyPatch(typeof(PawnRenderNodeWorker), "GetGraphic")]
    public static class TWLK_Patch_GelBodyWorkerGraphic
    {
        [HarmonyPriority(int.MinValue)]
        public static void Postfix(PawnRenderNode node, PawnDrawParms parms, ref Graphic __result)
        { if (node is PawnRenderNode_Body && parms.rotDrawMode != RotDrawMode.Dessicated &&
                TWLK_PrototypeGelBody.Active(parms.pawn)) __result = TWLK_PrototypeGelBody.Graphic(); }
    }

    [HarmonyPatch(typeof(PawnRenderNodeWorker), nameof(PawnRenderNodeWorker.CanDrawNow))]
    public static class TWLK_Patch_GelBodySuppressOldLayers
    {
        public static void Postfix(PawnRenderNode node, PawnDrawParms parms, ref bool __result)
        {
            if (!__result || !TWLK_PrototypeGelBody.Active(parms.pawn)) return;
            string label = node.Props?.debugLabel;
            if (node is TWLK_OrdinaryLimbNode || label == "TiantuMechanicalOverlay" || label == "TiantuRabbitTail")
                __result = false;
        }
    }
}
