using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    public sealed class TWLK_TiantuBodyAppearanceDef : Def
    {
        public string bodyTexPath;
        public string mechanicalTexPath;
        public string limbTexPath;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (bodyTexPath.NullOrEmpty() || mechanicalTexPath.NullOrEmpty())
                yield return defName + ": body and mechanical texture paths are required.";
        }
    }

    public sealed class TWLK_TiantuAddonAppearanceDef : Def
    {
        public string earLeftTexPath;
        public string earRightTexPath;
        public string tailTexPath;
        public string antennaLeftTexPath;
        public string antennaRightTexPath;

        public string AccessoryPath(string debugLabel)
        {
            if (debugLabel.NullOrEmpty()) return null;
            if (debugLabel.Contains("RabbitEarLeft")) return earLeftTexPath;
            if (debugLabel.Contains("RabbitEarRight")) return earRightTexPath;
            if (debugLabel.Contains("RabbitTail")) return tailTexPath;
            if (debugLabel.Contains("CrystalHornLeft")) return antennaLeftTexPath;
            if (debugLabel.Contains("CrystalHornRight")) return antennaRightTexPath;
            return null;
        }
    }

    public static class TWLK_TiantuOrdinaryBodyUtility
    {
        public static Graphic ReplacePath(Graphic original, string path, Shader fallbackShader, Color color)
        {
            return GraphicDatabase.Get<Graphic_Multi>(path, original?.Shader ?? fallbackShader,
                original?.drawSize ?? Vector2.one, color, original?.colorTwo ?? Color.white);
        }
        private static int ChoiceIndex(uint seed, uint salt, int count)
        {
            uint mixed = seed ^ salt;
            mixed ^= mixed >> 16;
            mixed = unchecked(mixed * 0x7feb352du);
            mixed ^= mixed >> 15;
            mixed = unchecked(mixed * 0x846ca68bu);
            mixed ^= mixed >> 16;
            return (int)(mixed % (uint)count);
        }
        public static bool IsOrdinary(Pawn pawn) => TWLK_TiantuProfiles.Race(pawn) != null &&
            !TWLK_TiantuProfiles.HasTusiYuanProfile(pawn);

        public static bool SupportsAppearance(Pawn pawn) => IsOrdinary(pawn) &&
            pawn.gender == Gender.Female && pawn.ageTracker.AgeBiologicalYears >= 20;

        public static void EnsureAppearance(Pawn pawn)
        {
            if (!IsOrdinary(pawn)) return;
            if (!SupportsAppearance(pawn))
            {
                Log.WarningOnce("[TWLK] Unsupported ordinary Tiantu gender or manufacturing age; " +
                    "retaining legacy graphics for " + pawn.ThingID, pawn.thingIDNumber ^ 1624719);
                return;
            }
            var state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (state == null) return;
            var appearance = TWLK_TiantuProfiles.Appearance(pawn);
            var choices = appearance?.bodyChoices;
            uint hash = unchecked((uint)pawn.thingIDNumber * 2654435761u + 1013904223u);
            if (state.bodyAppearance == null && choices != null && choices.Count > 0)
                state.bodyAppearance = choices[(int)(hash % (uint)choices.Count)];
            var addons = appearance?.addonChoices;
            if (state.addonAppearance == null && addons != null && addons.Count > 0)
                state.addonAppearance = addons[ChoiceIndex(hash, 0x85ebca6bu, addons.Count)];
            if (state.earAppearance == null && appearance?.earChoices?.Count > 0)
                state.earAppearance = appearance.earChoices[ChoiceIndex(hash, 0xc2b2ae35u, appearance.earChoices.Count)];
            if (state.tailAppearance == null && appearance?.tailChoices?.Count > 0)
                state.tailAppearance = appearance.tailChoices[ChoiceIndex(hash, 0x27d4eb2fu, appearance.tailChoices.Count)];
            if (state.antennaAppearance == null && appearance?.antennaChoices?.Count > 0)
                state.antennaAppearance = appearance.antennaChoices[ChoiceIndex(hash, 0x165667b1u, appearance.antennaChoices.Count)];
        }

        public static TWLK_TiantuBodyAppearanceDef Body(Pawn pawn) => SupportsAppearance(pawn)
            ? pawn.TryGetComp<Comp_TWLK_Tiantu>()?.bodyAppearance : null;

        public static List<PawnRenderNode> CreateLimbNodes(Pawn pawn)
        {
            if (!SupportsAppearance(pawn)) return null;
            EnsureAppearance(pawn);
            if (Body(pawn) == null) return null;
            var nodes = new List<PawnRenderNode>();
            if (!Body(pawn).limbTexPath.NullOrEmpty())
            foreach (string kind in new[] { "Arm", "Hand", "Leg", "Foot" })
                for (int side = 0; side < 2; side++)
                {
                    string name = (side == 0 ? "Left" : "Right") + kind;
                    BodyPartRecord part = pawn.RaceProps.body.AllParts
                        .Where(p => p.def.defName == "TWLK_Tiantu" + kind + "Module")
                        .Skip(side).FirstOrDefault();
                    if (part == null) continue;
                    var props = new TWLK_OrdinaryLimbProperties
                    {
                        nodeClass = typeof(TWLK_OrdinaryLimbNode),
                        workerClass = typeof(TWLK_OrdinaryLimbWorker),
                        parentTagDef = PawnRenderNodeTagDefOf.Body,
                        rotDrawMode = RotDrawMode.Fresh | RotDrawMode.Rotting,
                        baseLayer = kind == "Hand" || kind == "Foot" ? 0.12f : 0.10f,
                        debugLabel = "TWLK Ordinary " + name,
                        limb = name,
                        part = part,
                        color = Color.white
                    };
                    nodes.Add(new TWLK_OrdinaryLimbNode(pawn, props, pawn.Drawer.renderer.renderTree));
                }
            var hair = pawn.story?.hairDef?.GetModExtension<TWLK_TiantuLayeredHairExtension>();
            if (!string.IsNullOrEmpty(hair?.backTexPath))
            {
                var props = new PawnRenderNodeProperties
                {
                    nodeClass = typeof(TWLK_OrdinaryHairBackNode),
                    workerClass = typeof(TWLK_OrdinaryHairBackWorker),
                    parentTagDef = PawnRenderNodeTagDefOf.Head,
                    rotDrawMode = RotDrawMode.Fresh | RotDrawMode.Rotting,
                    colorType = PawnRenderNodeProperties.AttachmentColorType.Hair,
                    skipFlag = RenderSkipFlagDefOf.Hair,
                    baseLayer = -1f,
                    debugLabel = "TWLK Ordinary Hair Back",
                    texPath = hair.backTexPath
                };
                nodes.Add(new TWLK_OrdinaryHairBackNode(pawn, props, pawn.Drawer.renderer.renderTree));
            }
            return nodes;
        }
    }

    [HarmonyPatch(typeof(PawnRenderNode_Body), nameof(PawnRenderNode_Body.GraphicFor))]
    public static class TWLK_Patch_OrdinaryTiantuBodyGraphic
    {
        [HarmonyPriority(Priority.Last)]
        public static void Postfix(PawnRenderNode_Body __instance, Pawn pawn, ref Graphic __result)
        {
            var body = TWLK_TiantuOrdinaryBodyUtility.Body(pawn);
            if (body == null || pawn.Drawer.renderer.CurRotDrawMode == RotDrawMode.Dessicated) return;
            Shader shader = __instance.ShaderFor(pawn);
            if (shader != null)
                __result = TWLK_TiantuOrdinaryBodyUtility.ReplacePath(__result, body.bodyTexPath,
                    shader, __instance.ColorFor(pawn));
        }
    }

    [HarmonyPatch(typeof(PawnRenderNode), nameof(PawnRenderNode.GraphicFor))]
    public static class TWLK_Patch_OrdinaryTiantuMechanicalGraphic
    {
        [HarmonyPriority(Priority.Last)]
        public static void Postfix(PawnRenderNode __instance, Pawn pawn, ref Graphic __result)
        {
            string label = __instance.Props?.debugLabel;
            if (TWLK_TiantuOrdinaryBodyUtility.SupportsAppearance(pawn))
            {
                TWLK_TiantuOrdinaryBodyUtility.EnsureAppearance(pawn);
                var state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
                TWLK_TiantuAddonAppearanceDef selected = null;
                if (label != null && label.Contains("RabbitEar")) selected = state?.earAppearance;
                else if (label == "TiantuRabbitTail") selected = state?.tailAppearance;
                else if (label != null && label.Contains("CrystalHorn")) selected = state?.antennaAppearance;
                string path = (selected ?? state?.addonAppearance)?.AccessoryPath(label);
                if (!path.NullOrEmpty())
                {
                    Shader shader = __instance.ShaderFor(pawn);
                    if (shader != null)
                        __result = GraphicDatabase.Get<Graphic_Multi>(path, shader,
                            Vector2.one, __instance.ColorFor(pawn));
                    if (label != null && label.Contains("RabbitEar"))
                        __result = TWLK_TiantuLinkedHair.EarGraphic(pawn, path, __result);
                    return;
                }
            }
            if (label != null && label.Contains("RabbitEar"))
            {
                __result = TWLK_TiantuLinkedHair.EarGraphic(pawn, __instance.Props.texPath, __result);
                return;
            }
            if (label != "TiantuMechanicalOverlay") return;
            var body = TWLK_TiantuOrdinaryBodyUtility.Body(pawn);
            if (body == null) return;
            __result = GraphicDatabase.Get<Graphic_Multi>(body.mechanicalTexPath,
                ShaderDatabase.Cutout, Vector2.one, Color.white);
        }
    }

    public sealed class TWLK_OrdinaryLimbProperties : PawnRenderNodeProperties
    {
        public string limb;
        public BodyPartRecord part;
    }

    public sealed class TWLK_TiantuLayeredHairExtension : DefModExtension
    {
        public string backTexPath;
    }

    public sealed class TWLK_OrdinaryHairBackNode : PawnRenderNode
    {
        public TWLK_OrdinaryHairBackNode(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree)
            : base(pawn, props, tree) { }

        public override GraphicMeshSet MeshSetFor(Pawn pawn) =>
            HumanlikeMeshPoolUtility.GetHumanlikeHairSetForPawn(pawn);

        public override Graphic GraphicFor(Pawn pawn) => GraphicDatabase.Get<Graphic_Multi>(
            Props.texPath, ShaderDatabase.CutoutHair, Vector2.one, ColorFor(pawn));
    }

    public sealed class TWLK_OrdinaryHairBackWorker : PawnRenderNodeWorker_FlipWhenCrawling
    {
        public override bool CanDrawNow(PawnRenderNode node, PawnDrawParms parms) =>
            base.CanDrawNow(node, parms) && parms.facing != Rot4.North &&
            parms.pawn.health.hediffSet.HasHead && !parms.flags.FlagSet(PawnRenderFlags.HeadStump);
    }

    public sealed class TWLK_OrdinaryLimbNode : PawnRenderNode
    {
        public TWLK_OrdinaryLimbNode(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree)
            : base(pawn, props, tree) { }

        public override GraphicMeshSet MeshSetFor(Pawn pawn) =>
            HumanlikeMeshPoolUtility.GetHumanlikeBodySetForPawn(pawn);

        public override Graphic GraphicFor(Pawn pawn)
        {
            var body = TWLK_TiantuOrdinaryBodyUtility.Body(pawn);
            if (body == null) return null;
            return GraphicDatabase.Get<Graphic_Multi>(body.limbTexPath + "/" +
                ((TWLK_OrdinaryLimbProperties)props).limb,
                ShaderDatabase.CutoutSkin, Vector2.one, pawn.story.SkinColor);
        }
    }

    public sealed class TWLK_OrdinaryLimbWorker : PawnRenderNodeWorker_Body
    {
        public override bool CanDrawNow(PawnRenderNode node, PawnDrawParms parms) =>
            base.CanDrawNow(node, parms) && ((TWLK_OrdinaryLimbProperties)node.Props).part != null &&
            !parms.pawn.health.hediffSet.PartIsMissing(((TWLK_OrdinaryLimbProperties)node.Props).part);
    }
}
