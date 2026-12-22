using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    public sealed class TWLK_TiantuFaceDef : Def
    {
        public string headTexPath;
        public string faceTexPath;
        public string fallbackTexPath;
        public bool neutralExpressionFallback;
        public bool opticalSensorVariants;
        public bool preserveEyeHighlights;
        public bool separatedEyeColors;
        public bool dedicatedCombatPain;
        // Complete author-approved layers use a face mask above the intact eye.
        public bool authoredFaceLayers;
        public TWLK_FaceCanvasRegistration southRegistration;
        public TWLK_FaceCanvasRegistration eastRegistration;
        public TWLK_FaceCanvasRegistration northRegistration;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (string.IsNullOrEmpty(headTexPath) || string.IsNullOrEmpty(faceTexPath) ||
                string.IsNullOrEmpty(fallbackTexPath))
                yield return defName + ": ordinary face requires head, layered face and complete fallback paths.";
            foreach (var registration in new[] { southRegistration, eastRegistration, northRegistration })
                if (registration != null && (registration.scale <= 0f || registration.scale > 2f))
                    yield return defName + ": face canvas scale must be greater than zero and at most two.";
        }
    }

    public enum TWLK_OrdinaryFaceExpression { Neutral, Happy, Combat, Pain, Sleeping }
    public enum TWLK_OrdinaryFaceLayer { Sclera, Iris, Pupil, Lid, Brow, Mouth, Lashes, EyeHighlight }

    public static class TWLK_TiantuOrdinaryFaceUtility
    {
        private static readonly ConcurrentDictionary<TWLK_TiantuFaceDef, bool> readyFaces =
            new ConcurrentDictionary<TWLK_TiantuFaceDef, bool>();

        public static bool IsOrdinary(Pawn pawn) => TWLK_TiantuUtility.IsTiantuPawn(pawn) &&
            !TWLK_TiantuProfiles.HasTusiYuanProfile(pawn);

        // Face rendering is independent of ordinary-body selection. The named
        // character keeps her identity/body/hair/events and receives her own face.
        public static bool UsesLayeredFace(Pawn pawn) => TWLK_TiantuUtility.IsTiantuPawn(pawn);
        public static bool SupportsLayeredFace(Pawn pawn) => UsesLayeredFace(pawn) &&
            (TWLK_TiantuProfiles.HasTusiYuanProfile(pawn) ||
                (pawn.gender == Gender.Female && pawn.ageTracker.AgeBiologicalYears >= 20));

        // A selected face marks the whole palette transaction as complete. No game
        // RNG is consumed and neither graphics refresh nor load can reroll it.
        public static void EnsureAppearance(Pawn pawn)
        {
            if (!SupportsLayeredFace(pawn)) return;
            Comp_TWLK_Tiantu state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if (state == null) return;
            if (TWLK_TiantuProfiles.HasTusiYuanProfile(pawn))
            {
                // Also migrate an already-selected legacy face on existing saves.
                state.face = TusiYuanFace();
                // Defaults already live in the component/Scribe. A repaired
                // missing face must not discard a saved cosmetic iris choice.
                state.irisColor = TWLK_TiantuEyeColor.Sanitize(state.irisColor);
                state.pupilColor = Color.black;
                return;
            }
            if (state.face != null) return;
            TWLK_TiantuAppearanceDef appearance = TWLK_TiantuProfiles.Appearance(pawn);
            if (appearance?.faceChoices == null || appearance.faceChoices.Count == 0)
                appearance = TWLK_TiantuProfiles.Race(pawn)?.defaultAppearance;
            if (appearance?.faceChoices == null || appearance.faceChoices.Count == 0) return;
            state.face = appearance.faceChoices[Choice(pawn, 17041, appearance.faceChoices.Count)];
            // Manual eye recoloring is cosmetic; newly generated pawns retain
            // the authored neutral defaults rather than rerolling an eye palette.
            state.irisColor = Color.white;
            state.pupilColor = Color.black;
        }

        private static int Choice(Pawn pawn, int salt, int count) =>
            TWLK_TiantuAppearanceChoice.Index(pawn.thingIDNumber, (uint)salt, count);

        private static Color PickColor(Pawn pawn, List<Color> colors, int salt, Color fallback) =>
            colors == null || colors.Count == 0 ? fallback : colors[Choice(pawn, salt, colors.Count)];

        public static TWLK_TiantuFaceDef Face(Pawn pawn)
        {
            if(!SupportsLayeredFace(pawn))return null;
            var state=pawn.TryGetComp<Comp_TWLK_Tiantu>();
            if(TWLK_TiantuProfiles.HasTusiYuanProfile(pawn)&&state?.face!=TusiYuanFace())
                EnsureAppearance(pawn);
            return state?.face;
        }

        private static TWLK_TiantuFaceDef TusiYuanFace() =>
            DefDatabase<TWLK_TiantuFaceDef>.GetNamedSilentFail("TWLK_TiantuFaceTusiYuan") ??
            DefDatabase<TWLK_TiantuFaceDef>.GetNamedSilentFail("TWLK_TiantuFaceClearMoe02");

        public static float AuthoredLayerDepth(string layer, float legacy)
        {
            switch (layer)
            {
                case "Sclera": return 50.15f;
                case "Iris": return 50.27f;
                case "Pupil": return 50.39f;
                case "Lid": return 50.51f;
                case "Lashes": return 50.52f;
                case "Brow": return 50.63f;
                case "Mouth": return 50.75f;
                default: return legacy;
            }
        }

        // Authored face skin and complete eyes are opaque surfaces for every
        // face using this layout. All three must write depth: transparent
        // skin lets underlying surfaces show through as colored face patches.
        // Keep normal world lighting and the authored RGB; do not make eyes
        // emissive or change brows, lashes and expression overlays.
        public static Shader LayerShader(TWLK_TiantuFaceDef face, string layer) =>
            face?.authoredFaceLayers == true &&
                (layer == "Lid" || layer == "Sclera" || layer == "Pupil")
                ? ShaderDatabase.Cutout : ShaderDatabase.Transparent;

        public static string ExpressionFrame(TWLK_OrdinaryFaceExpression expression)
        {
            switch (expression)
            {
                case TWLK_OrdinaryFaceExpression.Happy: return "happy";
                case TWLK_OrdinaryFaceExpression.Combat: return "combat";
                case TWLK_OrdinaryFaceExpression.Pain: return "pain";
                case TWLK_OrdinaryFaceExpression.Sleeping: return "sleep";
                default: return "normal";
            }
        }

        // New-source profiles opt into their dedicated combat/pain parts.
        // Legacy external profiles retain their previous neutral/closed route.
        public static string LayerFrame(TWLK_TiantuFaceDef face, string layer, string frame)
        {
            if (face.neutralExpressionFallback && (layer == "Brow" || layer == "Mouth"))
            {
                if (face.dedicatedCombatPain && (frame == "combat" || frame == "pain")) return frame;
                if (frame == "combat") return "normal";
                if (frame == "pain" || frame == "sleep") return "closed";
            }
            return frame;
        }

        public static bool IsEyeLayer(string layer) =>
            layer == "Sclera" || layer == "Iris" || layer == "Pupil" || layer == "EyeHighlight" || layer == "Lid" || layer == "Lashes";

        // Authored grayscale already includes the pupil's dark center and eye
        // highlights. Applying a near-black multiplier darkens both a second
        // time. Preserve saved hue as a restrained tint, without changing saves.
        public static Color EyeTint(TWLK_TiantuFaceDef face, Color selected, bool pupil)
        {
            // New assets separate the neutral iris from painted dark pupils
            // and white highlights. Only the iris receives the selected dye.
            if (face?.authoredFaceLayers == true) return Color.white;
            if (face?.separatedEyeColors == true) return pupil ? Color.white : selected;
            if (face?.preserveEyeHighlights != true) return selected;
            float peak = Mathf.Max(selected.r, Mathf.Max(selected.g, selected.b));
            Color hue = peak > .001f ? new Color(selected.r / peak, selected.g / peak, selected.b / peak, 1f) : Color.white;
            return Color.Lerp(Color.white, hue, pupil ? .07f : .18f);
        }

        public static string EyeVariant(int mask) => mask == 1 ? "LeftOnly/" : mask == 2 ? "RightOnly/" : "";

        // Load-time only: the draw worker reads cached graphics and cached game
        // state. Every layer uses the same full canvas and head mesh as the base.
        public static bool LayersReady(TWLK_TiantuFaceDef face)
        {
            if (face == null) return false;
            if (readyFaces.TryGetValue(face, out bool ready)) return ready;
            var paths = new List<string> { face.headTexPath };
            bool completeEyeStyles = TWLK_TiantuEyeStyles.Enabled(face);
            foreach (string layer in completeEyeStyles ? new[] { "Sclera" } : new[] { "Sclera", "Iris", "Pupil" })
                paths.Add(face.faceTexPath + "/" + layer + "/normal");
            if (!completeEyeStyles && face.separatedEyeColors) paths.Add(face.faceTexPath + "/EyeHighlight/normal");
            foreach (string frame in new[] { "normal", "closed" })
                paths.Add(face.faceTexPath + "/Lid/" + frame);
            foreach (string layer in new[] { "Brow", "Mouth" })
            foreach (string frame in new[] { "normal", "happy", "combat", "pain", "sleep" })
                paths.Add(face.faceTexPath + "/" + layer + "/" + LayerFrame(face, layer, frame));
            if (face.opticalSensorVariants)
            foreach (string layer in completeEyeStyles ? new[] { "Sclera", "Lid" } :
                face.separatedEyeColors ? new[] { "Sclera", "Iris", "Pupil", "EyeHighlight", "Lid" } : new[] { "Sclera", "Iris", "Pupil", "Lid" })
            foreach (string variant in new[] { "LeftOnly/", "RightOnly/" })
            foreach (string frame in layer == "Lid" ? new[] { "normal", "closed" } : new[] { "normal" })
                paths.Add(face.faceTexPath + "/" + layer + "/" + variant + frame);
            if (face.authoredFaceLayers)
            {
                paths.Add(face.faceTexPath + "/Mouth/talk");
                foreach (string variant in new[] { "", "LeftOnly/", "RightOnly/" })
                foreach (string frame in new[] { "normal", "closed" })
                    paths.Add(face.faceTexPath + "/Lashes/" + variant + frame);
            }
            if (face.authoredFaceLayers)
            foreach (string path in paths.Concat(new[] { face.fallbackTexPath }))
            foreach (string direction in new[] { "south", "east", "north", "west" })
            {
                var texture = ContentFinder<Texture2D>.Get(path + "_" + direction, false);
                if (texture == null) continue;
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Trilinear;
            }
            ready = paths.All(path => ContentFinder<Texture2D>.Get(path + "_south", false) != null &&
                ContentFinder<Texture2D>.Get(path + "_east", false) != null &&
                ContentFinder<Texture2D>.Get(path + "_north", false) != null &&
                (!face.opticalSensorVariants || ContentFinder<Texture2D>.Get(path + "_west", false) != null));
            readyFaces[face] = ready;
            if (!ready) Log.Warning("[TWLK] Ordinary layered face incomplete: " + face.defName +
                "; using its authored complete fallback head.");
            return ready;
        }
    }

    public sealed class CompProperties_TWLK_OrdinaryFace : CompProperties
    {
        public CompProperties_TWLK_OrdinaryFace() { compClass = typeof(Comp_TWLK_OrdinaryFace); }
    }

    public sealed class Comp_TWLK_OrdinaryFace : ThingComp
    {
        private List<PawnRenderNode> nodes;
        private int lastRefresh = int.MinValue;
        private int painUntil = -1;
        private bool eyesClosed;
        private bool usesFA;
        private TWLK_OrdinaryFaceExpression expression;
        private BodyPartRecord leftSensor, rightSensor;
        public int EyeMask { get; private set; } = 3;
        public TWLK_OrdinaryFaceExpression Expression => expression;
        public bool EyesClosed => eyesClosed;
        public bool UsesFA => usesFA;
        public int VisualVersion { get; private set; }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref painUntil, "TWLK_ordinaryFacePainUntil", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                lastRefresh = int.MinValue;
                TWLK_TiantuOrdinaryFaceUtility.EnsureAppearance((Pawn)parent);
                Refresh();
            }
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            TWLK_TiantuOrdinaryFaceUtility.EnsureAppearance((Pawn)parent);
            Refresh();
        }

        public override void CompTick() { Refresh(); }
        public override void CompTickInterval(int delta) { Refresh(); }

        public override void Notify_Killed(Map previousMap, DamageInfo? dinfo = null)
        {
            base.Notify_Killed(previousMap, dinfo);
            lastRefresh = int.MinValue;
            Refresh();
        }

        public override void PostPostApplyDamage(DamageInfo dinfo, float totalDamageDealt)
        {
            base.PostPostApplyDamage(dinfo, totalDamageDealt);
            if (totalDamageDealt <= 0f || !TWLK_TiantuOrdinaryFaceUtility.SupportsLayeredFace((Pawn)parent)) return;
            painUntil = (Find.TickManager?.TicksGame ?? 0) + 120;
            lastRefresh = int.MinValue;
            Refresh();
        }

        public void Refresh()
        {
            Pawn pawn = parent as Pawn;
            if (!TWLK_TiantuOrdinaryFaceUtility.SupportsLayeredFace(pawn)) return;
            int tick = Find.TickManager?.TicksGame ?? 0;
            if (lastRefresh == tick) return;
            lastRefresh = tick;
            if (leftSensor == null || rightSensor == null)
            {
                leftSensor = pawn.RaceProps.body.AllParts.FirstOrDefault(p => p.untranslatedCustomLabel == "Left optical sensor");
                rightSensor = pawn.RaceProps.body.AllParts.FirstOrDefault(p => p.untranslatedCustomLabel == "Right optical sensor");
            }
            int mask = (leftSensor != null && !pawn.health.hediffSet.PartIsMissing(leftSensor) ? 1 : 0) |
                (rightSensor != null && !pawn.health.hediffSet.PartIsMissing(rightSensor) ? 2 : 0);
            TWLK_OrdinaryFaceExpression next;
            if (pawn.Dead || !pawn.Awake()) next = TWLK_OrdinaryFaceExpression.Sleeping;
            else if (tick < painUntil || pawn.Downed || (pawn.health?.hediffSet.PainTotal ?? 0f) >= .22f)
                next = TWLK_OrdinaryFaceExpression.Pain;
            else if (InCombat(pawn, tick)) next = TWLK_OrdinaryFaceExpression.Combat;
            // Ordinary daily faces retain their authored calm expression. Mood
            // alone must not leave a permanent smile; the optional FA adapter
            // supplies brief, contextual friendly/social expression changes.
            else next = TWLK_OrdinaryFaceExpression.Neutral;
            // Six ticks closed, every 3-5 seconds, with an individual phase.
            // Absolute tick/ID makes it stable through saves without using Rand.
            int period = 180 + (int)((uint)Gen.HashCombineInt(pawn.thingIDNumber, 49109) % 121u);
            int phase = (int)(((long)tick + (uint)pawn.thingIDNumber * 43L) % period);
            bool closed = next == TWLK_OrdinaryFaceExpression.Sleeping ||
                next == TWLK_OrdinaryFaceExpression.Pain || (!usesFA && phase < 6);
            if (next == expression && closed == eyesClosed && mask == EyeMask) return;
            EyeMask = mask;
            expression = next;
            eyesClosed = closed;
            VisualVersion++;
            // Invalidate draw requests, not the whole graph or materials. Native
            // render trees otherwise reuse requests for a stationary pawn.
            if (nodes != null) foreach (PawnRenderNode node in nodes) node.requestRecache = true;
            PortraitsCache.SetDirty(pawn);
        }

        private static bool InCombat(Pawn pawn, int tick)
        {
            string job = pawn.CurJobDef?.defName;
            if (job == "AttackMelee" || job == "AttackStatic" || job == "SocialFight" ||
                (job == "UseVerbOnThing" && pawn.CurJob.verbToUse?.verbProps.violent == true))
                return pawn.CurJob.targetA.HasThing && !pawn.CurJob.targetA.Thing.Destroyed;
            LocalTargetInfo aim = pawn.TargetCurrentlyAimingAt;
            if (aim.HasThing && aim.Thing.HostileTo(pawn)) return true;
            return tick >= pawn.LastAttackTargetTick && tick - pawn.LastAttackTargetTick < 180 &&
                pawn.LastAttackedTarget.HasThing && pawn.LastAttackedTarget.Thing.HostileTo(pawn);
        }

        public override List<PawnRenderNode> CompRenderNodes()
        {
            Pawn pawn = (Pawn)parent;
            if (!TWLK_TiantuOrdinaryFaceUtility.SupportsLayeredFace(pawn)) return null;
            TWLK_TiantuOrdinaryFaceUtility.EnsureAppearance(pawn);
            usesFA = TWLK_FacialAnimationCompat.ShouldUseOrdinaryFA(pawn);
            if (usesFA)
            {
                nodes = null;
                lastRefresh = int.MinValue;
                Refresh();
                return null;
            }
            if (!TWLK_TiantuOrdinaryFaceUtility.LayersReady(TWLK_TiantuOrdinaryFaceUtility.Face(pawn))) return null;
            Refresh();
            nodes = new List<PawnRenderNode>();
            foreach (TWLK_OrdinaryFaceLayer layer in Enum.GetValues(typeof(TWLK_OrdinaryFaceLayer)))
            {
                if (layer == TWLK_OrdinaryFaceLayer.EyeHighlight && !TWLK_TiantuOrdinaryFaceUtility.Face(pawn).separatedEyeColors) continue;
                var props = new TWLK_OrdinaryFaceNodeProperties
                {
                    nodeClass = typeof(TWLK_OrdinaryFaceNode),
                    workerClass = typeof(TWLK_OrdinaryFaceWorker),
                    parentTagDef = PawnRenderNodeTagDefOf.Head,
                    rotDrawMode = RotDrawMode.Fresh | RotDrawMode.Rotting,
                    baseLayer = layer == TWLK_OrdinaryFaceLayer.EyeHighlight ? 50.45f : layer == TWLK_OrdinaryFaceLayer.Lashes ? 50.52f : 50.15f + (int)layer * .12f,
                    visibleFacing = new List<Rot4> { Rot4.South, Rot4.East, Rot4.West },
                    debugLabel = "TWLK Ordinary " + layer,
                    layer = layer,
                    color = Color.white
                };
                nodes.Add(new TWLK_OrdinaryFaceNode(pawn, props, pawn.Drawer.renderer.renderTree));
            }
            return nodes;
        }

    }

    public sealed class TWLK_OrdinaryFaceNodeProperties : PawnRenderNodeProperties
    {
        public TWLK_OrdinaryFaceLayer layer;
    }

    public sealed class TWLK_OrdinaryFaceNode : PawnRenderNode
    {
        private Graphic[] frames;
        private Graphic[] leftFrames, rightFrames;
        private TWLK_TiantuFaceDef framesFace;
        private Color framesColor;
        private string framesEyeStyle;
        private string framesMouthStyle;
        private bool framesUseEyeStyles;
        public TWLK_OrdinaryFaceLayer Layer => ((TWLK_OrdinaryFaceNodeProperties)props).layer;
        public Comp_TWLK_OrdinaryFace FaceComp => tree.pawn.GetComp<Comp_TWLK_OrdinaryFace>();

        public TWLK_OrdinaryFaceNode(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree)
            : base(pawn, props, tree) { }

        public override GraphicMeshSet MeshSetFor(Pawn pawn)
        {
            var result=TWLK_OrdinaryFaceCanvas.Meshes(pawn,HumanlikeMeshPoolUtility.GetHumanlikeHeadSetForPawn(pawn));
            if (Layer == TWLK_OrdinaryFaceLayer.Mouth)
                return TWLK_TiantuMouthStyles.Meshes(result, TWLK_TiantuOrdinaryFaceUtility.Face(pawn),
                    TWLK_TiantuMouthStyles.Selected(pawn));
            if (Layer == TWLK_OrdinaryFaceLayer.Pupil &&
                TWLK_TiantuEyeStyles.Enabled(TWLK_TiantuOrdinaryFaceUtility.Face(pawn)))
                return TWLK_TiantuEyeStyles.Meshes(result);
            return (Layer==TWLK_OrdinaryFaceLayer.Lid||Layer==TWLK_OrdinaryFaceLayer.Lashes)&&
                TWLK_TiantuLashes.Ready(TWLK_TiantuOrdinaryFaceUtility.Face(pawn))?TWLK_TiantuLashes.Meshes(result):result;
        }

        private Graphic[] Frames(Pawn pawn)
        {
            Comp_TWLK_Tiantu state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            TWLK_TiantuFaceDef face = state?.face;
            if (face == null)
            {
                framesFace = null;
                framesEyeStyle = null;
                framesUseEyeStyles = false;
                leftFrames = rightFrames = null;
                return frames = Array.Empty<Graphic>();
            }
            bool completeEyeStyles = TWLK_TiantuEyeStyles.Enabled(face);
            string eyeStyle = completeEyeStyles ? TWLK_TiantuEyeStyles.Normalize(state.eyeStyle) : null;
            string mouthStyle = Layer == TWLK_OrdinaryFaceLayer.Mouth ? TWLK_TiantuMouthStyles.Selected(pawn) : null;
            Color color = completeEyeStyles && Layer == TWLK_OrdinaryFaceLayer.Pupil ? Color.white :
                Layer == TWLK_OrdinaryFaceLayer.Iris ? TWLK_TiantuOrdinaryFaceUtility.EyeTint(state.face, state.irisColor, false) :
                Layer == TWLK_OrdinaryFaceLayer.Pupil ? TWLK_TiantuOrdinaryFaceUtility.EyeTint(state.face, state.pupilColor, true) :
                Layer == TWLK_OrdinaryFaceLayer.Brow || Layer == TWLK_OrdinaryFaceLayer.Lashes ? pawn.story.HairColor : Color.white;
            if (frames != null && framesFace == face && framesColor == color &&
                framesEyeStyle == eyeStyle && framesMouthStyle == mouthStyle && framesUseEyeStyles == completeEyeStyles) return frames;
            framesFace = face;
            framesColor = color;
            framesEyeStyle = eyeStyle;
            framesMouthStyle = mouthStyle;
            framesUseEyeStyles = completeEyeStyles;
            leftFrames = rightFrames = null;
            if (completeEyeStyles && (Layer == TWLK_OrdinaryFaceLayer.Iris || Layer == TWLK_OrdinaryFaceLayer.EyeHighlight))
                return frames = Array.Empty<Graphic>();
            if (completeEyeStyles && Layer == TWLK_OrdinaryFaceLayer.Pupil)
            {
                // The authored complete eye is white-multiplied once. Its mask
                // variants retain the existing missing-eye and closed-eye gates.
                frames = new[] { TWLK_TiantuEyeStyles.Graphic(face, eyeStyle, 3) };
                leftFrames = new[] { TWLK_TiantuEyeStyles.Graphic(face, eyeStyle, 1) };
                rightFrames = new[] { TWLK_TiantuEyeStyles.Graphic(face, eyeStyle, 2) };
                return frames;
            }
            // Pink eyelid folds/highlights stay on the fixed layer. Only the
            // extracted lash strokes and brows consume the hair channel.
            string prefix = Layer == TWLK_OrdinaryFaceLayer.Mouth ? TWLK_TiantuMouthStyles.Prefix(pawn) : TWLK_TiantuLashes.Prefix(face,Layer.ToString());
            if(prefix==null)return frames=Array.Empty<Graphic>();
            string[] names = Layer == TWLK_OrdinaryFaceLayer.Lid || Layer == TWLK_OrdinaryFaceLayer.Lashes ? new[] { "normal", "closed" } :
                Layer == TWLK_OrdinaryFaceLayer.Brow || Layer == TWLK_OrdinaryFaceLayer.Mouth
                    ? new[] { "normal", "happy", "combat", "pain", "sleep" } : new[] { "normal" };
            frames = names.Select(name => GraphicDatabase.Get<Graphic_Multi>(prefix +
                TWLK_TiantuOrdinaryFaceUtility.LayerFrame(face, Layer.ToString(), name),
                TWLK_TiantuOrdinaryFaceUtility.LayerShader(face, Layer.ToString()), Vector2.one, color)).ToArray();
            if (face.opticalSensorVariants && TWLK_TiantuOrdinaryFaceUtility.IsEyeLayer(Layer.ToString()))
            {
                leftFrames = names.Select(name => GraphicDatabase.Get<Graphic_Multi>(prefix + "LeftOnly/" + name,
                    TWLK_TiantuOrdinaryFaceUtility.LayerShader(face, Layer.ToString()), Vector2.one, color)).ToArray();
                rightFrames = names.Select(name => GraphicDatabase.Get<Graphic_Multi>(prefix + "RightOnly/" + name,
                    TWLK_TiantuOrdinaryFaceUtility.LayerShader(face, Layer.ToString()), Vector2.one, color)).ToArray();
            }
            return frames;
        }

        public override Graphic GraphicFor(Pawn pawn) => Frames(pawn).FirstOrDefault();

        protected override IEnumerable<Graphic> GraphicsFor(Pawn pawn)
        {
            Frames(pawn);
            return frames.Concat(leftFrames ?? Array.Empty<Graphic>()).Concat(rightFrames ?? Array.Empty<Graphic>());
        }

        public Graphic CurrentGraphic()
        {
            Graphic[] values = Frames(tree.pawn);
            if (values == null || values.Length == 0) return null;
            Comp_TWLK_OrdinaryFace comp = FaceComp;
            if (leftFrames != null)
            {
                if (comp?.EyeMask == 0 && !(Layer == TWLK_OrdinaryFaceLayer.Lid && framesFace.authoredFaceLayers)) return null;
                if (comp?.EyeMask == 1) values = leftFrames;
                if (comp?.EyeMask == 2) values = rightFrames;
            }
            int index = Layer == TWLK_OrdinaryFaceLayer.Lid || Layer == TWLK_OrdinaryFaceLayer.Lashes ? (comp?.EyesClosed == true || Layer == TWLK_OrdinaryFaceLayer.Lid && framesFace.authoredFaceLayers && comp?.EyeMask == 0 ? 1 : 0) :
                values.Length > 2 ? (int)(comp?.Expression ?? TWLK_OrdinaryFaceExpression.Neutral) : 0;
            return values[index];
        }
    }

    public sealed class TWLK_OrdinaryFaceWorker : PawnRenderNodeWorker
    {
        public override bool CanDrawNow(PawnRenderNode node, PawnDrawParms parms)
        {
            if (!base.CanDrawNow(node, parms) || !parms.pawn.health.hediffSet.HasHead ||
                parms.flags.FlagSet(PawnRenderFlags.HeadStump)) return false;
            // Facial layers share the head's parent transform and canvas mesh.
            // Keep lids, brows and mouth while lying; closed eyes only suppress
            // sclera, iris and pupil below.
            var face = (TWLK_OrdinaryFaceNode)node;
            if (TWLK_TiantuOrdinaryFaceUtility.IsEyeLayer(face.Layer.ToString()) && face.FaceComp?.EyeMask == 0 &&
                !(face.Layer == TWLK_OrdinaryFaceLayer.Lid && TWLK_TiantuOrdinaryFaceUtility.Face(parms.pawn)?.authoredFaceLayers == true)) return false;
            bool eyeLayer = face.Layer == TWLK_OrdinaryFaceLayer.Sclera ||
                face.Layer == TWLK_OrdinaryFaceLayer.Iris || face.Layer == TWLK_OrdinaryFaceLayer.Pupil || face.Layer == TWLK_OrdinaryFaceLayer.EyeHighlight;
            return !eyeLayer || face.FaceComp?.EyesClosed != true;
        }

        protected override Graphic GetGraphic(PawnRenderNode node, PawnDrawParms parms) =>
            ((TWLK_OrdinaryFaceNode)node).CurrentGraphic();
    }

    [HarmonyPatch(typeof(PawnRenderNode_Head), nameof(PawnRenderNode_Head.GraphicFor))]
    public static class TWLK_TiantuOrdinaryHeadGraphic
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(PawnRenderNode_Head __instance, Pawn pawn, ref Graphic __result)
        {
            TWLK_TiantuFaceDef face = TWLK_TiantuOrdinaryFaceUtility.Face(pawn);
            if (face == null || !pawn.health.hediffSet.HasHead ||
                pawn.Drawer.renderer.CurRotDrawMode == RotDrawMode.Dessicated) return;
            bool layered = pawn.GetComp<Comp_TWLK_OrdinaryFace>() != null &&
                TWLK_TiantuOrdinaryFaceUtility.LayersReady(face);
            string path = layered ? face.headTexPath : face.fallbackTexPath;
            Shader shader = face.authoredFaceLayers ? ShaderDatabase.Transparent : ShaderUtility.GetSkinShader(pawn);
            Color color = face.authoredFaceLayers ? Color.white : __instance.ColorFor(pawn);
            __result = TWLK_TiantuOrdinaryBodyUtility.ReplacePath(__result, path, shader, color);
        }
    }
}
