using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Verse;

namespace TWLK.LegAppearance
{
    // No saved state. Cache only the last displayed combination, per pawn.
    [StaticConstructorOnStartup]
    internal static class LegArt
    {
        const string Base = "Things/Pawn/Tiantu/";
        const string Body = Base + "Bodies/TusiYuanBody";
        const string Overlay = Base + "Bodies/TusiYuanMechanicalOverlay";
        const string Folder = Base + "LegAppearance/";
        static readonly string[] Variants = { "", "MissingLeft", "MissingRight", "MissingBoth" };
        static readonly Dictionary<string,string> Clothing = new Dictionary<string,string>(StringComparer.Ordinal);
        sealed class State { public int last; }
        static readonly ConditionalWeakTable<HediffSet,State> observed = new ConditionalWeakTable<HediffSet,State>();

        static LegArt()
        {
            foreach (var n in new[] { "CombatBodysuit", "TacticalJK", "TightUniform", "MaidDress", "BunnySuit",
                "WhiteThighHighs", "BlackThighHighs", "HeteroThighHighs", "Swimsuit", "WorkUniform" })
                Clothing.Add(Base+"Apparel/"+n+"/"+n+"_TWLK_TiantuBody", n);
            var harmony = new Harmony("laors.tianwailaike.leg-appearance");
            harmony.PatchAll(typeof(LegArt).Assembly);
            Log.Message("[TWLK] Leg appearance ready");
        }

        static int Missing(HediffSet set)
        {
            int value = 0;
            var list = set.hediffs;
            for (int i=0; i<list.Count; ++i)
            {
                if (!(list[i] is Hediff_MissingPart missing)) continue;
                var part = missing.Part;
                if (part?.def?.defName != "TWLK_TiantuLegModule") continue;
                if (part.woundAnchorTag == "LeftLeg") value |= 1;
                if (part.woundAnchorTag == "RightLeg") value |= 2;
            }
            return value;
        }

        // A missing foot is never evidence for an absent leg. Rebuild the render
        // tree (including portraits and apparel) only on a change of leg state.
        [HarmonyPatch(typeof(HediffSet), nameof(HediffSet.DirtyCache))]
        static class Refresh
        {
            static void Postfix(HediffSet __instance)
            {
                if (!observed.TryGetValue(__instance, out var state)) return;
                int mask = Missing(__instance);
                if (state.last == mask) return;
                state.last = mask;
                __instance.pawn?.Drawer?.renderer?.SetAllGraphicsDirty();
            }
        }

        static int StateOf(Pawn pawn)
        {
            if (pawn?.def?.defName != "TWLK_Tiantu" || pawn.health?.hediffSet?.hediffs == null
                || pawn.Drawer.renderer.CurRotDrawMode == RotDrawMode.Dessicated
                || TWLK_PrototypeGelBody.Active(pawn)) return 0;
            var selected = pawn.TryGetComp<Comp_TWLK_Tiantu>()?.bodyAppearance;
            if (selected != null && selected.bodyTexPath != Body && TWLK_TiantuOrdinaryBodyUtility.IsOrdinary(pawn)) return 0;
            var set = pawn.health.hediffSet;
            return observed.GetValue(set, s => new State { last = Missing(s) }).last;
        }

        static Graphic Change(Graphic original, int mask, string key)
        {
            if (mask == 0 || original == null) return original;
            string path = Folder + key + "/" + Variants[mask];
            return GraphicDatabase.Get<Graphic_Multi>(path, original.Shader, original.drawSize, original.color, original.colorTwo);
        }

        [HarmonyPatch(typeof(PawnRenderNode_Body), nameof(PawnRenderNode_Body.GraphicFor))]
        static class BodyGraphic
        {
            [HarmonyAfter("TWLK.Tiantu"), HarmonyPriority(int.MinValue)]
            static void Postfix(Pawn pawn, ref Graphic __result)
            {
                if (__result?.path == Body) __result = Change(__result, StateOf(pawn), "Body");
            }
        }

        [HarmonyPatch(typeof(PawnRenderNode), nameof(PawnRenderNode.GraphicFor))]
        static class MechanicalGraphic
        {
            [HarmonyAfter("TWLK.Tiantu"), HarmonyPriority(int.MinValue)]
            static void Postfix(Pawn pawn, PawnRenderNode __instance, ref Graphic __result)
            {
                if (__result?.path == Overlay && __instance.Props?.debugLabel == "TiantuMechanicalOverlay")
                    __result = Change(__result, StateOf(pawn), "Mechanical");
            }
        }

        [HarmonyPatch(typeof(PawnRenderNode_Apparel), "GraphicsFor", new Type[]{typeof(Pawn)})]
        static class WornGraphics
        {
            static void Postfix(Pawn pawn, ref IEnumerable<Graphic> __result)
            {
                int mask = StateOf(pawn);
                if (mask != 0 && __result != null) __result = Replace(__result,mask);
            }
            static IEnumerable<Graphic> Replace(IEnumerable<Graphic> original, int mask)
            {
                foreach (var image in original)
                    yield return image?.path != null && Clothing.TryGetValue(image.path,out string key)
                        ? Change(image,mask,key) : image;
            }
        }
    }
}
