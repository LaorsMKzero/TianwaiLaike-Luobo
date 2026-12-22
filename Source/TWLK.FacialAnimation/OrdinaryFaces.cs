using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using FacialAnimation;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK.FA
{
    // Ordinary units share the verified race/controller anatomy and animation
    // machinery. Every visible graphic comes from that individual's face profile.
    internal static class OrdinaryFaceAdapter
    {
        private sealed class PaletteSlot { internal OrdinaryFacePalette palette; }
        private static readonly ConditionalWeakTable<Pawn, PaletteSlot> palettes =
            new ConditionalWeakTable<Pawn, PaletteSlot>();

        internal static OrdinaryFacePalette Prepare(Pawn pawn)
        {
            PaletteSlot slot = palettes.GetValue(pawn, value => new PaletteSlot());
            if (slot.palette == null || !slot.palette.Matches(pawn)) slot.palette = new OrdinaryFacePalette(pawn);
            return slot.palette;
        }

        internal static void Adapt(Pawn pawn, List<PawnRenderNode> nodes)
        {
            TWLK_TiantuOrdinaryFaceUtility.EnsureAppearance(pawn);
            OrdinaryFacePalette palette = Prepare(pawn);
            EyeballControllerComp eyes = pawn.GetComp<EyeballControllerComp>();
            var replaced = new List<PawnRenderNode>();
            foreach (PawnRenderNode node in nodes)
            {
                if (!(node is NLFacialAnimationPartNode part))
                {
                    replaced.Add(node); // Keep FA's real animation master node.
                    continue;
                }
                string layer = null;
                if (part.controller is HeadControllerComp && part.layerType == NLFacialAnimationLayerType.Basic) layer = "Head";
                else if (part.controller is LidControllerComp && part.layerType == NLFacialAnimationLayerType.Bottom) layer = "Sclera";
                else if (part.controller is EyeballControllerComp && part.layerType == NLFacialAnimationLayerType.Basic) layer = "Iris";
                else if (part.controller is LidControllerComp && part.layerType == NLFacialAnimationLayerType.Basic) layer = "Lid";
                else if (part.controller is BrowControllerComp && part.layerType == NLFacialAnimationLayerType.Basic) layer = "Brow";
                else if (part.controller is MouthControllerComp && part.layerType == NLFacialAnimationLayerType.Basic) layer = "Mouth";
                if (layer == null) continue;
                replaced.Add(Create(pawn, part, layer, palette, eyes));
                if (layer == "Iris")
                {
                    replaced.Add(Create(pawn, part, "Pupil", palette, eyes));
                    if (TWLK_TiantuOrdinaryFaceUtility.Face(pawn).separatedEyeColors)
                        replaced.Add(Create(pawn, part, "EyeHighlight", palette, eyes));
                }
                if (layer == "Lid") replaced.Add(Create(pawn, part, "Lashes", palette, eyes));
            }
            nodes.Clear();
            nodes.AddRange(replaced);
        }

        private static NLFacialAnimationPartNode Create(Pawn pawn, NLFacialAnimationPartNode original,
            string layer, OrdinaryFacePalette palette, EyeballControllerComp eyes)
        {
            bool head = layer == "Head";
            var props = new OrdinaryFaceNodeProperties
            {
                Layer = layer,
                workerClass = head ? typeof(NLFacialAnimationHeadNodeWorker) : typeof(NLFacialAnimationPartNodeWorker),
                parentTagDef = PawnRenderNodeTagDefOf.Head,
                debugLabel = "TWLK Ordinary FA " + layer,
                // Keep the established FA layer order; independent pupil sits
                // between iris and eyelid, sharing the exact same eye controller.
                baseLayer = TWLK_TiantuOrdinaryFaceUtility.Face(pawn).authoredFaceLayers
                    ? TWLK_TiantuOrdinaryFaceUtility.AuthoredLayerDepth(layer, original.Props.baseLayer)
                    : layer == "Pupil" ? original.Props.baseLayer + .01f : layer == "EyeHighlight" ? original.Props.baseLayer + .02f : layer == "Lashes" ? original.Props.baseLayer + .01f : original.Props.baseLayer
            };
            return new OrdinaryFaceNode(pawn, props, pawn.Drawer.renderer.renderTree)
            {
                controller = new OrdinaryFaceDisplay(original.controller, pawn, layer, palette, eyes),
                layerType = original.layerType,
                rotDrawMode = original.rotDrawMode,
                overrideHeadRot = original.overrideHeadRot
            };
        }
    }

    internal sealed class OrdinaryFaceNodeProperties : PawnRenderNodeProperties
    {
        internal string Layer;
    }

    internal sealed class OrdinaryFaceNode : NLFacialAnimationPartNode
    {
        public OrdinaryFaceNode(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree)
            : base(pawn, props, tree) { }

        public override GraphicMeshSet MeshSetFor(Pawn pawn)
        {
            var result=TWLK_OrdinaryFaceCanvas.Meshes(pawn,HumanlikeMeshPoolUtility.GetHumanlikeHeadSetForPawn(pawn));
            // PawnRenderNode calls this virtual method in its base constructor,
            // before the controller object initializer runs. Props are already
            // assigned there; use the explicit layer so map meshes get cropped
            // too. HAR's Portrait-only mesh refresh used to hide this error.
            string layer=(Props as OrdinaryFaceNodeProperties)?.Layer;
            if (layer == "Mouth") return TWLK_TiantuMouthStyles.Meshes(result, TWLK_TiantuOrdinaryFaceUtility.Face(pawn),
                TWLK_TiantuMouthStyles.Selected(pawn));
            if (layer == "Pupil" && TWLK_TiantuEyeStyles.Enabled(TWLK_TiantuOrdinaryFaceUtility.Face(pawn)))
                return TWLK_TiantuEyeStyles.Meshes(result);
            return (layer=="Lid"||layer=="Lashes")&&TWLK_TiantuLashes.Ready(TWLK_TiantuOrdinaryFaceUtility.Face(pawn))
                ?TWLK_TiantuLashes.Meshes(result):result;
        }
    }

    internal sealed class OrdinaryFacePalette
    {
        private readonly Dictionary<string, Dictionary<string, Graphic>> layers =
            new Dictionary<string, Dictionary<string, Graphic>>(StringComparer.Ordinal);
        internal readonly Graphic Head;
        internal readonly string FaceName;
        private readonly TWLK_TiantuFaceDef faceDef;
        private readonly Color skin, hair, iris, pupil;
        private readonly string eyeStyle;
        private readonly string mouthStyle;
        private readonly bool completeEyeStyles;
        private readonly Graphic[][] completeEyeFrames = new Graphic[4][];
        private readonly Shader skinShader;

        internal OrdinaryFacePalette(Pawn pawn)
        {
            Comp_TWLK_Tiantu state = pawn.GetComp<Comp_TWLK_Tiantu>();
            TWLK_TiantuFaceDef face = state.face;
            if (face == null) throw new InvalidOperationException("Ordinary FA face must be selected before palette preparation.");
            if (face.authoredFaceLayers && !TWLK_TiantuOrdinaryFaceUtility.LayersReady(face))
                throw new InvalidOperationException("Approved dedicated face layers are incomplete.");
            FaceName = face.defName;
            faceDef = face;
            skin = pawn.story.SkinColor;
            // Eyebrows belong to the authored hair palette. Keep this separate
            // from skin and from the two eye channels so a hair recolor cannot
            // be replaced by FA's whiteColor default.
            hair = pawn.story.HairColor;
            iris = state.irisColor;
            pupil = state.pupilColor;
            completeEyeStyles = TWLK_TiantuEyeStyles.Enabled(face);
            eyeStyle = completeEyeStyles ? TWLK_TiantuEyeStyles.Normalize(state.eyeStyle) : null;
            mouthStyle = TWLK_TiantuMouthStyles.Selected(pawn);
            skinShader = ShaderUtility.GetSkinShader(pawn);
            Head = Load(face.headTexPath, face.authoredFaceLayers ? ShaderDatabase.Transparent : skinShader, face.authoredFaceLayers ? Color.white : skin);
            foreach (string layer in new[] { "Sclera", "Iris", "Pupil", "Lid", "Brow", "Mouth", "Lashes", "EyeHighlight" })
            {
                if (layer == "EyeHighlight" && !face.separatedEyeColors && !completeEyeStyles) continue;
                var frames = new Dictionary<string, Graphic>(StringComparer.Ordinal);
                layers.Add(layer, frames);
                if (completeEyeStyles && (layer == "Iris" || layer == "EyeHighlight")) continue;
                if (completeEyeStyles && layer == "Pupil")
                {
                    for (int mask = 1; mask <= 3; mask++)
                    {
                        var gazeFrames = new Graphic[9];
                        completeEyeFrames[mask] = gazeFrames;
                        for (int gaze = 0; gaze < gazeFrames.Length; gaze++)
                            gazeFrames[gaze] = TWLK_TiantuEyeStyles.Graphic(face, eyeStyle, mask, gaze);
                    }
                    frames.Add("normal", completeEyeFrames[3][4]);
                    frames.Add("LeftOnly/normal", completeEyeFrames[1][4]);
                    frames.Add("RightOnly/normal", completeEyeFrames[2][4]);
                    continue;
                }
                Color color = layer == "Iris" ? TWLK_TiantuOrdinaryFaceUtility.EyeTint(face, state.irisColor, false) :
                    layer == "Pupil" ? TWLK_TiantuOrdinaryFaceUtility.EyeTint(face, state.pupilColor, true) :
                    layer == "Brow" || layer == "Lashes" ? hair : Color.white;
                string prefix=layer == "Mouth" ? TWLK_TiantuMouthStyles.Prefix(pawn) : TWLK_TiantuLashes.Prefix(face,layer);
                if(prefix==null)continue;
                string[] names = layer == "Lid" || layer == "Lashes" ? new[] { "normal", "closed" } :
                    layer == "Brow" || layer == "Mouth" ? new[] { "normal", "happy", "combat", "pain", "sleep" } : new[] { "normal" };
                foreach (string name in names)
                    frames.Add(name, Load(prefix +
                        TWLK_TiantuOrdinaryFaceUtility.LayerFrame(face, layer, name), TWLK_TiantuOrdinaryFaceUtility.LayerShader(face, layer), color));
                if (face.opticalSensorVariants && TWLK_TiantuOrdinaryFaceUtility.IsEyeLayer(layer))
                foreach (string variant in new[] { "LeftOnly/", "RightOnly/" })
                foreach (string name in names)
                    frames.Add(variant + name, Load(prefix + variant + name,
                        TWLK_TiantuOrdinaryFaceUtility.LayerShader(face, layer), color));
                if (layer == "Mouth" && ContentFinder<Texture2D>.Get(prefix + "talk_south", false) != null)
                    frames.Add("talk", Load(prefix + "talk", ShaderDatabase.Transparent, color));
            }
        }

        internal bool Matches(Pawn pawn)
        {
            Comp_TWLK_Tiantu state = pawn.GetComp<Comp_TWLK_Tiantu>();
            return state?.face == faceDef && state.irisColor == iris && state.pupilColor == pupil &&
                TWLK_TiantuEyeStyles.Enabled(state.face) == completeEyeStyles &&
                (!completeEyeStyles || TWLK_TiantuEyeStyles.Normalize(state.eyeStyle) == eyeStyle) &&
                TWLK_TiantuMouthStyles.Selected(pawn) == mouthStyle &&
                pawn.story.SkinColor == skin && pawn.story.HairColor == hair &&
                ShaderUtility.GetSkinShader(pawn) == skinShader;
        }

        private static Graphic Load(string path, Shader shader, Color color)
        {
            Graphic graphic = GraphicDatabase.Get<Graphic_Multi>(path, shader, Vector2.one, color);
            // Palette construction runs during render-tree/load setup, so draw
            // workers never create a new directional material on a state change.
            foreach (Rot4 rotation in Rot4.AllRotations) graphic.MatAt(rotation);
            return graphic;
        }

        internal Graphic GetEye(int eyeMask, int gaze)
        {
            if (eyeMask < 1 || eyeMask > 3) return null;
            Graphic[] frames = completeEyeFrames[eyeMask];
            return frames == null ? null : frames[gaze >= 0 && gaze < frames.Length ? gaze : 4];
        }

        internal Graphic Get(string layer, string frame, int eyeMask = 3)
        {
            Dictionary<string, Graphic> frames = layers[layer];
            if(frames.Count==0)return null;
            if ((faceDef.opticalSensorVariants || completeEyeStyles && layer == "Pupil") &&
                TWLK_TiantuOrdinaryFaceUtility.IsEyeLayer(layer))
            {
                if (eyeMask == 0) return faceDef.authoredFaceLayers && layer == "Lid" ? frames["closed"] : null;
                frame = TWLK_TiantuOrdinaryFaceUtility.EyeVariant(eyeMask) + frame;
            }
            return frames.TryGetValue(frame, out Graphic graphic) ? graphic : frames["normal"];
        }
    }

    internal sealed class OrdinaryFaceDisplay : IFacialAnimationController
    {
        private readonly IFacialAnimationController inner;
        private readonly Pawn pawn;
        private readonly EyeballControllerComp eyes;
        private OrdinaryFacePalette palette;
        private readonly Comp_TWLK_OrdinaryFace ordinary;
        private readonly ExpressionComp expressions;
        public string Layer { get; }
        private OrdinaryFacePalette Palette => palette.Matches(pawn) ? palette : palette = OrdinaryFaceAdapter.Prepare(pawn);
        public string FaceName => Palette.FaceName;

        internal OrdinaryFaceDisplay(IFacialAnimationController inner, Pawn pawn, string layer,
            OrdinaryFacePalette palette, EyeballControllerComp eyes)
        {
            this.inner = inner;
            this.pawn = pawn;
            this.eyes = eyes;
            this.palette = palette;
            ordinary = pawn.GetComp<Comp_TWLK_OrdinaryFace>();
            expressions = pawn.GetComp<ExpressionComp>();
            Layer = layer;
        }

        public string FaceTypeDefName
        {
            get => Bridge.FaceTypeName(inner);
            set => Bridge.SetFaceTypeName(inner, value);
        }

        public bool Closed => Expressions.Closed(ActiveExpression) ||
            SubtleExpressions.SlowBlink(ActiveExpression, expressions?.VisualAge ?? 0) ||
            eyes == null || eyes.GetGraphic(NLFacialAnimationLayerType.Basic, pawn.Drawer.renderer.CurRotDrawMode) == null;

        private FaceExpression ActiveExpression
        {
            get
            {
                // Preserve the shared FA interaction/expression hooks, while
                // using the ordinary profile's own authored shape vocabulary.
                FaceExpression active = expressions?.Current ?? FaceExpression.Neutral;
                // The native comp receives damage immediately and observes real
                // sleep/combat each game tick. FA's social refresh is slower;
                // those critical states must not show a stale friendly mouth.
                if (pawn.Dead || ordinary?.Expression == TWLK_OrdinaryFaceExpression.Sleeping || active == FaceExpression.Sleeping) return FaceExpression.Sleeping;
                if (ordinary?.Expression == TWLK_OrdinaryFaceExpression.Pain || active == FaceExpression.Pain) return FaceExpression.Pain;
                if (ordinary?.Expression == TWLK_OrdinaryFaceExpression.Combat || active == FaceExpression.Combat) return FaceExpression.Combat;
                if (active == FaceExpression.Neutral && ordinary?.Expression == TWLK_OrdinaryFaceExpression.Happy) return FaceExpression.Happy;
                return active;
            }
        }

        private string Frame => SubtleExpressions.Frame(ActiveExpression, Layer);

        public Graphic GetGraphic(NLFacialAnimationLayerType layer, RotDrawMode mode)
        {
            OrdinaryFacePalette palette = Palette;
            // Use the same expression selection for standing and lying pawns.
            // FA's node supplies its dummy graphic when a closed eye layer is
            // absent, while lids, brows and mouth keep their authored frames.
            if (Layer == "Head") return palette.Head;
            if (Layer == "Pupil" && TWLK_TiantuEyeStyles.Enabled(TWLK_TiantuOrdinaryFaceUtility.Face(pawn)))
                return Closed ? null : palette.GetEye(ordinary?.EyeMask ?? 3,
                    TWLK_TiantuEyeStyles.GazeIndex(SubtleExpressions.Gaze(ActiveExpression, eyes?.GetOffset() ?? Vector3.zero)));
            if (Layer == "Iris" || Layer == "Pupil" || Layer == "EyeHighlight" || Layer == "Sclera")
                return Closed ? null : palette.Get(Layer, "normal", ordinary?.EyeMask ?? 3);
            if (Layer == "Lid" || Layer == "Lashes") return palette.Get(Layer, Closed ? "closed" : "normal", ordinary?.EyeMask ?? 3);
            string frame = Frame;
            FaceExpression active = ActiveExpression;
            if (Layer == "Mouth" && active != FaceExpression.Combat && active != FaceExpression.Pain && active != FaceExpression.Sleeping)
            {
                Graphic native = inner.GetGraphic(layer, mode);
                if (native?.path?.IndexOf("/open", StringComparison.OrdinalIgnoreCase) >= 0)
                    return palette.Get(Layer, "talk");
            }
            return palette.Get(Layer, frame);
        }

        public Vector3 GetOffset(NLFacialAnimationLayerType layer, bool portrait, Rot4 facing)
        {
            // Complete eye atlases already encode gaze inside a fixed eyelid mask.
            if (Layer == "Pupil" && TWLK_TiantuEyeStyles.Enabled(TWLK_TiantuOrdinaryFaceUtility.Face(pawn)))
                return Vector3.zero;
            if (Layer == "Brow" || Layer == "Mouth")
                return SubtleExpressions.FeatureOffset(ActiveExpression, Layer, inner.GetOffset(layer, portrait, facing));
            // Legacy independently colored eye layers retain the real FA gaze.
            if (Layer != "Iris" && Layer != "Pupil" && Layer != "EyeHighlight") return Vector3.zero;
            return SubtleExpressions.Gaze(ActiveExpression, eyes?.GetOffset() ?? Vector3.zero);
        }

        public void InitializeIfNeed() => inner.InitializeIfNeed();
        public void ReloadIfNeed() => inner.ReloadIfNeed();
        public void SetDirty() => Bridge.SetDirty(inner);
        public void SetGeneChanged() => Bridge.SetGeneChanged(inner);
    }
}
