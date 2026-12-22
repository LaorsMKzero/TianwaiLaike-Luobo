using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FacialAnimation;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TWLK.FA
{
    [StaticConstructorOnStartup]
    public static class Diagnostics
    {
        private static bool holdAnimation;
        private static bool faceOnly;
        private static Material referenceMaterial;
        private static readonly Dictionary<string, Texture2D> referenceTextures = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Vector4> styleGeometry = new Dictionary<string, Vector4>();
        private static readonly List<string> report = new List<string>();
        private static readonly FieldInfo RequestsField = AccessTools.Field(typeof(PawnRenderTree), "drawRequests");

        public static void Run(List<Pawn> pawns, Pawn human, string folder, Action<Pawn, string, Rot4, float, float, bool> capture)
        {
            if (!GenCommandLine.CommandLineArgPassed("twlk-fa-validate")) throw new InvalidOperationException("Diagnostics require an explicit test launch.");
            report.Clear();
            styleGeometry.Clear();
            var harmony = new Harmony("TWLK.FA.Diagnostics");
            MethodInfo update = AccessTools.Method(typeof(FacialAnimationControllerComp), nameof(FacialAnimationControllerComp.UpdateAnimation));
            harmony.Patch(update, prefix: new HarmonyMethod(typeof(Diagnostics), nameof(AllowAnimation)));
            MethodInfo preDraw = AccessTools.Method(typeof(PawnRenderTree), "ParallelPreDraw");
            if (GenCommandLine.CommandLineArgPassed("twlk-fa-style"))
                harmony.Patch(preDraw, postfix: new HarmonyMethod(typeof(Diagnostics), nameof(FilterStyleDrawRequests)) { priority = Priority.Last });
            try
            {
                foreach (Pawn pawn in pawns)
                {
                    Bridge.EnsureComponents(pawn);
                    Bridge.EnsureComponents(pawn);
                    Require(pawn.AllComps.Where(c => c.GetType().Namespace == "FacialAnimation").GroupBy(c => c.GetType()).All(g => g.Count() == 1), "no duplicate native controllers: " + pawn.kindDef.defName);
                    Require(Bridge.FaceTypeName(pawn.GetComp<HeadControllerComp>()) == "TWLK_TiantuFAHead", "race head assignment: " + pawn.kindDef.defName);
                    capture(pawn, pawn.kindDef.defName + "-native", Rot4.South, 1f, 0, true);
                    Require(Requests(pawn).Count(r => r.node is PawnRenderNode_Head) == 0, "original head removed: " + pawn.kindDef.defName);
                    Require(Requests(pawn).Any(r => r.material?.mainTexture?.name == "TWLK_FA/Head/Unisex/normal_south"), "native FA head material: " + pawn.kindDef.defName);
                    capture(pawn, pawn.kindDef.defName + "-face", Rot4.South, 3f, 0, true);
                    CaptureStyle(pawn, pawn.kindDef.defName + "-adapted", folder, capture);
                }
                Pawn target = pawns.First();
                target.GetComp<ExpressionComp>().SetPreview(null, true);
                holdAnimation = true;
                foreach (Rot4 direction in new[] { Rot4.South, Rot4.East, Rot4.West, Rot4.North })
                {
                    Frame(target, "normal", "normal", "normal", Vector3.zero);
                    capture(target, "neutral-" + direction, direction, 3f, 0, true);
                    var depthDetails = new List<string>();
                    if (direction != Rot4.North)
                        CheckFaceDepth(Requests(target).First(r => r.material?.mainTexture?.name?.StartsWith("TWLK_FA/Head/") == true),
                            Requests(target), depthDetails, "neutral-" + direction);
                    File.WriteAllLines(Path.Combine(folder, "depth-neutral-" + direction + ".txt"), depthDetails);
                    Frame(target, "close", "normal", "normal", Vector3.zero);
                    capture(target, "closed-" + direction, direction, 3f, 0, true);
                    Require(!Requests(target).Any(r => r.material?.mainTexture?.name?.StartsWith("TWLK_FA/Gaze/") == true
                        || r.material?.mainTexture?.name?.StartsWith("TWLK_FA/Sclera/") == true), "closed eyes hide iris and whites: " + direction);
                    Frame(target, "normal", "angled", "open", new Vector3(0.005f, 0, 0.002f));
                    capture(target, "determined-" + direction, direction, 3f, 0, true);
                    Frame(target, "normal", "s-shaped", "normal", new Vector3(-0.005f, 0, 0));
                    capture(target, "worried-" + direction, direction, 3f, 0, true);
                    if (direction != Rot4.North)
                    {
                        Frame(target, "normal", "normal", "normal", Vector3.zero, new Vector3(0.02f, 0, -0.02f));
                        capture(target, "mouth-offset-stress-" + direction, direction, 3f, 0, true);
                        PawnGraphicDrawRequest head = Requests(target).First(r => r.material?.mainTexture?.name?.StartsWith("TWLK_FA/Head/") == true);
                        PawnGraphicDrawRequest mouth = Requests(target).First(r => r.material?.mainTexture?.name?.StartsWith("TWLK_FA/Mouth/") == true);
                        Vector3 origin = head.preDrawnComputedMatrix.MultiplyPoint3x4(Vector3.zero);
                        Vector3 mouthOrigin = mouth.preDrawnComputedMatrix.MultiplyPoint3x4(Vector3.zero);
                        float height = head.preDrawnComputedMatrix.MultiplyVector(Vector3.forward * head.mesh.bounds.size.z).magnitude;
                        Require(Mathf.Abs(mouthOrigin.x - origin.x) < 0.000001f && Mathf.Abs(mouthOrigin.z - origin.z - height / 32) < 0.000001f,
                            "mouth animation retains original center: " + direction);
                    }
                }
                CheckExpressionMatrix(target, folder, capture);
                Frame(target, "close", "normal", "normal", Vector3.zero);
                capture(target, "sleeping-rotated", Rot4.South, 2f, 85f, false);
                Frame(target, "normal", "flat", "open", Vector3.zero);
                capture(target, "flat-open-map", Rot4.South, 3f, 0, false);
                target.GetComp<ExpressionComp>().SetPreview(null);
                CheckNewExpressions(target, folder, capture);
                CheckExpressionAnimation(target, folder, capture);
                holdAnimation = false;
                var controller = target.GetComp<FacialAnimationControllerComp>();
                var seenShapes = new HashSet<string>();
                var seenOffsets = new HashSet<int>();
                int start = Find.TickManager.TicksGame;
                for (int tick = start + 1; tick < start + 1801; tick++)
                {
                    controller.UpdateStatus(tick);
                    controller.UpdateAnimation();
                    string shape = target.GetComp<LidControllerComp>().GetGraphic(NLFacialAnimationLayerType.Basic, RotDrawMode.Fresh)?.path ?? "null";
                    if (seenShapes.Add(shape) && (shape.Contains("/close") || shape.Contains("/normal")))
                    {
                        string state = shape.Contains("/close") ? "close" : "normal";
                        // Capture the controller's own blink without substituting
                        // a diagnostic frame or allowing another tick mid-capture.
                        holdAnimation = true;
                        try
                        {
                            foreach (Rot4 direction in new[] { Rot4.South, Rot4.East, Rot4.West, Rot4.North })
                            foreach (bool portrait in new[] { false, true })
                            {
                                string name = "native-blink-" + state + "-" + direction + "-" + (portrait ? "portrait" : "map");
                                capture(target, name, direction, 3f, 0, portrait);
                                RequireFaceState(target, direction, state, null, null, name);
                            }
                        }
                        finally { holdAnimation = false; }
                    }
                    seenOffsets.Add(Mathf.RoundToInt(target.GetComp<EyeballControllerComp>().GetOffset().x * 100000));
                }
                Require(seenShapes.Any(s => s.Contains("close")) && seenShapes.Any(s => s.Contains("normal")), "native animation produces both blink states");
                Require(seenOffsets.Count > 3, "native animation moves gaze");
                holdAnimation = true;
                object settings = FacialAnimationMod.Settings;
                Require(settings != null, "native FA settings available");
                MemberInfo[] genderSettings = new[] { "EnableFemaleDrawing", "EnableMaleDrawing", "EnableNeitherDrawing" }
                    .Select(name => (MemberInfo)AccessTools.Field(settings.GetType(), name) ?? AccessTools.Property(settings.GetType(), name)).ToArray();
                object[] saved = genderSettings.Select(member => GetSetting(settings, member)).ToArray();
                try
                {
                    foreach (MemberInfo member in genderSettings) SetSetting(settings, member, false);
                    target.Drawer.renderer.SetAllGraphicsDirty();
                    capture(target, "fa-disabled-original", Rot4.South, 3f, 0, true);
                    Require(Requests(target).Count(r => r.node is PawnRenderNode_Head) == 1, "FA settings restore exactly one original head");
                    Require(!Requests(target).Any(r => r.material?.mainTexture?.name?.StartsWith("TWLK_FA/") == true), "FA disabled leaves no adaptation layers");
                    foreach (Pawn pawn in pawns) CaptureStyle(pawn, pawn.kindDef.defName + "-original", folder, capture);
                }
                finally
                {
                    for (int i = 0; i < genderSettings.Length; i++) SetSetting(settings, genderSettings[i], saved[i]);
                    target.Drawer.renderer.SetAllGraphicsDirty();
                }
                Frame(target, "normal", "normal", "normal", Vector3.zero);
                capture(target, "fa-restored", Rot4.South, 3f, 0, true);
                Require(Requests(target).All(r => !(r.node is PawnRenderNode_Head)), "FA re-enable replaces original head");
                capture(human, "human-native-fa", Rot4.South, 1f, 0, true);
                    Require(!human.AllComps.OfType<IFacialAnimationController>().Any(c => Bridge.FaceTypeName(c)?.StartsWith("TWLK_") == true), "human controllers retain human face types");
                Require(!Requests(human).Any(r => r.material?.mainTexture?.name?.StartsWith("TWLK_FA/") == true), "human render does not use Tiantu materials");
                CheckSilverPalettes(pawns);
                CheckExpressionPolicy(target, human, capture);
                CheckSleepingInBed(target, capture);
                File.WriteAllLines(Path.Combine(folder, "fa-checks.txt"), report);
            }
            finally
            {
                holdAnimation = false;
                faceOnly = false;
                if (referenceMaterial != null) UnityEngine.Object.Destroy(referenceMaterial);
                referenceMaterial = null;
                foreach (Texture2D texture in referenceTextures.Values) UnityEngine.Object.Destroy(texture);
                referenceTextures.Clear();
                foreach (Pawn pawn in pawns) pawn.GetComp<ExpressionComp>()?.SetPreview(null);
                harmony.Unpatch(update, HarmonyPatchType.Prefix, harmony.Id);
                harmony.Unpatch(preDraw, HarmonyPatchType.Postfix, harmony.Id);
            }
        }

        private static bool AllowAnimation() => !holdAnimation;

        private static void CheckNewExpressions(Pawn pawn, string folder, Action<Pawn, string, Rot4, float, float, bool> capture)
        {
            ExpressionComp controller = pawn.GetComp<ExpressionComp>();
            var materials = new List<string>();
            try
            {
                faceOnly = GenCommandLine.CommandLineArgPassed("twlk-fa-style");
                foreach (FaceExpression expression in Enum.GetValues(typeof(FaceExpression)))
                foreach (bool blink in new[] { false, true })
                {
                    controller.SetPreview(expression);
                    Frame(pawn, blink ? "close" : "normal", "angled", "normal", Vector3.zero);
                    string lid = blink ? "close" : Expressions.Lid(expression);
                    string brow = Expressions.Brow(expression), mouth = Expressions.Mouth(expression) ?? "normal";
                    foreach (Rot4 direction in new[] { Rot4.South, Rot4.East, Rot4.West, Rot4.North })
                    foreach (bool portrait in new[] { false, true })
                    {
                        string label = "policy-" + expression + "-" + (blink ? "blink" : "open") + "-" + direction + "-" + (portrait ? "portrait" : "map");
                        capture(pawn, label, direction, faceOnly ? 4.5f : 3f, 0, portrait);
                        RequireFaceState(pawn, direction, lid, brow, mouth, label);
                        string[] paths = Requests(pawn).Select(r => r.material?.mainTexture?.name ?? "null").ToArray();
                        if (direction != Rot4.North && lid != "close")
                        {
                            string family = Expressions.GazeFamily(expression);
                            Require(paths.Any(p => p.StartsWith("TWLK_FA/Gaze/Unisex/" + family)), "correct clipped iris family: " + label);
                        }
                        if (direction != Rot4.North)
                        {
                            Require(paths.Any(p => p.StartsWith("TWLK_FA/Accent/Unisex/" + Expressions.Accent(expression))), "correct non-destructive facial accent: " + label);
                            bool vapor = paths.Any(p => p.StartsWith("TWLK_FA/Vapor/"));
                            Require(vapor == (Expressions.VaporFrame(expression, 24) >= 0), "breath effect matches the sigh/tired state: " + label);
                        }
                        materials.Add(label + "\t" + string.Join(" | ", paths));
                    }
                }
                // The inspection filter edits cached draw requests. Rebuild
                // once before the separate full-appearance gallery so hair and
                // body return; keep the preceding expression cache test intact.
                faceOnly = false;
                pawn.Drawer.renderer.SetAllGraphicsDirty();
                bool checkedAppearance = false;
                foreach (FaceExpression expression in Enum.GetValues(typeof(FaceExpression)))
                foreach (bool blink in new[] { false, true })
                {
                    controller.SetPreview(expression);
                    Frame(pawn, blink ? "close" : "normal", "normal", "normal", Vector3.zero);
                    foreach (Rot4 direction in new[] { Rot4.South, Rot4.East, Rot4.West, Rot4.North })
                    {
                        capture(pawn, "appearance-" + expression + "-" + (blink ? "blink" : "open") + "-" + direction, direction, 3f, 0, false);
                        if (!checkedAppearance)
                        {
                            Require(Requests(pawn).Any(r => r.node is PawnRenderNode_Hair && r.material != null), "full appearance gallery restores actual hair after face inspection");
                            checkedAppearance = true;
                        }
                    }
                }
                File.WriteAllLines(Path.Combine(folder, "policy-materials.txt"), materials);
            }
            finally
            {
                controller.SetPreview(null);
                faceOnly = false;
                pawn.Drawer.renderer.SetAllGraphicsDirty();
            }
        }

        private static void CheckExpressionAnimation(Pawn pawn, string folder, Action<Pawn, string, Rot4, float, float, bool> capture)
        {
            ExpressionComp expression = pawn.GetComp<ExpressionComp>();
            try
            {
                holdAnimation = true;
                faceOnly = true;
                pawn.Drawer.renderer.SetAllGraphicsDirty();
                foreach (FaceExpression state in new[] { FaceExpression.Happy, FaceExpression.Love, FaceExpression.Playful })
                foreach (int age in new[] { 24, 156 })
                {
                    expression.SetPreview(state, false, age);
                    Frame(pawn, "normal", "normal", "normal", Vector3.zero);
                    foreach (Rot4 facing in new[] { Rot4.South, Rot4.East, Rot4.West })
                    {
                        string label = "motion-" + state + "-" + age + "-" + facing;
                        capture(pawn, label, facing, 4.5f, 0, false);
                        RequireFaceState(pawn, facing, Expressions.Lid(state), Expressions.Brow(state), Expressions.Mouth(state, age), label);
                        Require(!Requests(pawn).Any(r => r.material?.mainTexture?.name?.StartsWith("TWLK_FA/Vapor/") == true), "cheerful expressions do not emit the tired/sigh effect: " + label);
                    }
                }
                foreach (int frame in Enumerable.Range(0, 12))
                {
                    expression.SetPreview(FaceExpression.Tired, false, frame * 6);
                    Frame(pawn, "normal", "normal", "normal", Vector3.zero);
                    foreach (Rot4 facing in new[] { Rot4.South, Rot4.East, Rot4.West, Rot4.North })
                    foreach (bool portrait in new[] { false, true })
                    {
                        string label = "vapor-" + frame.ToString("00") + "-" + facing + "-" + (portrait ? "portrait" : "map");
                        capture(pawn, label, facing, 3f, 0, portrait);
                        bool shown = Requests(pawn).Any(r => r.material?.mainTexture?.name?.StartsWith("TWLK_FA/Vapor/Unisex/f" + frame.ToString("00")) == true);
                        Require(shown == (facing != Rot4.North), "vapor frame follows facing and game/portrait path: " + label);
                    }
                }
                expression.SetPreview(FaceExpression.Tired, false, 120);
                capture(pawn, "vapor-between-puffs", Rot4.South, 3f, 0, false);
                Require(!Requests(pawn).Any(r => r.material?.mainTexture?.name?.StartsWith("TWLK_FA/Vapor/") == true), "vapor disappears between puffs without rebuilding graphics");
            }
            finally
            {
                expression.SetPreview(null);
                faceOnly = false;
                pawn.Drawer.renderer.SetAllGraphicsDirty();
            }
        }

        private static void CheckSilverPalettes(List<Pawn> pawns)
        {
            foreach (string layer in new[] { "Brow", "Lid", "Eye", "Sclera", "Gaze", "Accent" })
            foreach (string state in layer == "Gaze" ? new[] { "g22", "h22", "l22", "s22" } : layer == "Accent" ? new[] { "warm" } : new[] { "normal" })
            {
                Graphic original = Artwork.Named(layer, state);
                foreach (Pawn pawn in pawns)
                {
                    Graphic prepared = Artwork.WithSkin(pawn, original);
                    Require(ReferenceEquals(prepared, original), "skin-independent feature or expression color: " + layer + "/" + state + " / " + pawn.kindDef.defName);
                    foreach (Rot4 facing in new[] { Rot4.South, Rot4.East })
                    {
                        Material material = prepared.MatAt(facing);
                        TextureFormat? format = (material.mainTexture as Texture2D)?.format;
                        Require(material.color == Color.white && (format == TextureFormat.RGBA32 || format == TextureFormat.ARGB32),
                            "white material tint and uncompressed alpha for silver: " + layer + "/" + state + " / " + pawn.kindDef.defName + " / " + facing);
                    }
                }
            }
            Require(pawns.Select(p => p.story.SkinColor).Distinct().Count() >= 2, "silver check covers different actual skin colors");
            Require(!typeof(TWLK_FacialAnimationCompat).Assembly.GetReferencedAssemblies().Any(a => a.Name == "FacialAnimation" || a.Name == "TWLK.FacialAnimation"),
                "main assembly has no hard reference to FA or the optional adapter");
        }

        private static void CheckExpressionPolicy(Pawn pawn, Pawn human, Action<Pawn, string, Rot4, float, float, bool> capture)
        {
            ExpressionComp expression = pawn.GetComp<ExpressionComp>();
            float originalMood = pawn.needs.mood.CurLevel;
            float? originalRest = pawn.needs.rest?.CurLevel;
            bool drafted = pawn.Drafted;
            IntVec3 humanPosition = human.Position;
            var memories = pawn.needs.mood.thoughts.memories;
            var savedMemories = new HashSet<Thought_Memory>(memories.Memories);
            var savedHediffs = new HashSet<Hediff>(pawn.health.hediffSet.hediffs);
            FieldInfo socialUntil = AccessTools.Field(typeof(ExpressionComp), "socialUntil"), painUntil = AccessTools.Field(typeof(ExpressionComp), "painUntil");
            object savedSocialUntil = socialUntil.GetValue(expression), savedPainUntil = painUntil.GetValue(expression);
            try
            {
                expression.SetPreview(null);
                if (pawn.needs.rest != null) pawn.needs.rest.CurLevel = .8f;
                socialUntil.SetValue(expression, -1); painUntil.SetValue(expression, -1);
                pawn.drafter.Drafted = false;
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                pawn.needs.mood.CurLevel = .5f;
                CapturePolicyState(pawn, FaceExpression.Neutral, "everyday-ignores-native-angry-brow", capture);
                pawn.drafter.Drafted = true;
                pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_Combat), JobCondition.InterruptForced);
                CapturePolicyState(pawn, FaceExpression.Neutral, "drafted-without-a-target-stays-gentle", capture);
                pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.AttackMelee, human), JobCondition.InterruptForced);
                CapturePolicyState(pawn, FaceExpression.Combat, "real-attack-job-selects-combat-brow", capture);
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                pawn.drafter.Drafted = false;
                CapturePolicyState(pawn, FaceExpression.Neutral, "leaving-combat-restores-gentle-brow", capture);

                // Keep this short ticking fixture awake and unavailable for
                // random chats. Those have deliberately higher priority than
                // mood, and otherwise make the assertion depend on the save.
                pawn.drafter.Drafted = true;
                pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_Combat), JobCondition.InterruptForced);
                pawn.needs.mood.CurLevel = .95f;
                for (int tick = 0; tick < 61; tick++) Find.TickManager.DoSingleTick();
                Require(expression.Current == FaceExpression.Neutral, "high mood keeps the original everyday expression / actual=" + expression.Current
                    + " job=" + pawn.CurJobDef?.defName + " awake=" + pawn.Awake() + " mood=" + pawn.needs.mood.CurLevel);
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                pawn.drafter.Drafted = false;
                // Real ticks may also produce an unrelated friendly chat. Clear
                // that short event before testing mood thresholds in isolation.
                socialUntil.SetValue(expression, -1);
                CapturePolicyState(pawn, FaceExpression.Neutral, "high-mood", capture);
                pawn.needs.mood.CurLevel = .1f;
                CapturePolicyState(pawn, FaceExpression.Sad, "low-mood", capture);
                pawn.needs.mood.CurLevel = .5f;

                human.Position = pawn.Position + new IntVec3(1, 0, 0);
                human.Notify_Teleported();
                human.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                ResetInteractionClock(pawn, human);
                Require(human.interactions.TryInteractWith(pawn, InteractionDefOf.Insult), "real insult interaction completed");
                // A social fight correctly outranks the brief reaction. End any
                // resulting fixture fight before inspecting the received insult.
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                human.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                CapturePolicyState(pawn, FaceExpression.Unimpressed, "received-insult", capture);
                socialUntil.SetValue(expression, -1);
                ResetInteractionClock(pawn, human);
                Require(pawn.interactions.TryInteractWith(human, InteractionDefOf.Insult), "real outgoing interaction completed");
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                human.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                CapturePolicyState(pawn, FaceExpression.Silent, "after-sharp-conversation", capture);
                socialUntil.SetValue(expression, -1);
                ResetInteractionClock(pawn, human);
                Require(human.interactions.TryInteractWith(pawn, InteractionDefOf.Chitchat), "real friendly conversation completed");
                CapturePolicyState(pawn, FaceExpression.Happy, "friendly-conversation", capture);
                socialUntil.SetValue(expression, -1);

                pawn.needs.mood.CurLevel = .9f;
                ResetInteractionClock(pawn, human);
                Require(pawn.interactions.TryInteractWith(human, InteractionDefOf.Chitchat), "real cheerful conversation completed");
                CapturePolicyState(pawn, FaceExpression.Playful, "playful-friendly-conversation", capture);
                pawn.drafter.Drafted = true;
                pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Wait_Combat), JobCondition.InterruptForced);
                for (int tick = 0; tick < 96; tick++) Find.TickManager.DoSingleTick();
                Require(expression.Current == FaceExpression.Playful && expression.VisualAge >= 90
                    && Expressions.Mouth(expression.Current, expression.VisualAge) == "smile",
                    "real ticks retract the playful tongue into a smile / age=" + expression.VisualAge);
                CapturePolicyState(pawn, FaceExpression.Playful, "playful-natural-smile", capture);
                socialUntil.SetValue(expression, -1);
                pawn.needs.mood.CurLevel = .5f;
                pawn.needs.rest.CurLevel = .1f;
                CapturePolicyState(pawn, FaceExpression.Tired, "low-rest-sigh", capture);
                for (int tick = 0; tick < 36; tick++) Find.TickManager.DoSingleTick();
                Require(expression.Current == FaceExpression.Tired && expression.VisualAge >= 30
                    && Expressions.VaporFrame(expression.Current, expression.VisualAge) >= 5,
                    "real ticks advance the breath animation / age=" + expression.VisualAge);
                CapturePolicyState(pawn, FaceExpression.Tired, "tired-natural-breath", capture);
                pawn.needs.rest.CurLevel = .8f;
                CapturePolicyState(pawn, FaceExpression.Neutral, "rest-recovers", capture);
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                pawn.drafter.Drafted = false;

                memories.TryGainMemory(DefDatabase<ThoughtDef>.GetNamed("RebuffedMyRomanceAttemptMood"), human);
                CapturePolicyState(pawn, FaceExpression.Embarrassed, "romantic-rejection-memory", capture);
                foreach (Thought_Memory memory in memories.Memories.ToList())
                    if (!savedMemories.Contains(memory)) memories.RemoveMemory(memory);
                memories.TryGainMemory(DefDatabase<ThoughtDef>.GetNamed("GotSomeLovin"), human);
                CapturePolicyState(pawn, FaceExpression.Love, "recent-loving-memory", capture);
                foreach (Thought_Memory memory in memories.Memories.Where(m => !savedMemories.Contains(m))) memory.age = 901;
                CapturePolicyState(pawn, FaceExpression.Neutral, "brief-love-expression-expires", capture);

                pawn.TakeDamage(new DamageInfo(DamageDefOf.Blunt, 2f, 999f, -1f, human));
                CapturePolicyState(pawn, FaceExpression.Pain, "actual-damage-reaction", capture);
                Require(Expressions.Brow(FaceExpression.Pain) != "angled" && Expressions.Brow(FaceExpression.Sad) != "angled", "hurt and sad expressions do not reuse the combat-only angry brow");
            }
            finally
            {
                foreach (Thought_Memory memory in memories.Memories.ToList())
                    if (!savedMemories.Contains(memory)) memories.RemoveMemory(memory);
                foreach (Hediff hediff in pawn.health.hediffSet.hediffs.ToList())
                    if (!savedHediffs.Contains(hediff)) pawn.health.RemoveHediff(hediff);
                socialUntil.SetValue(expression, savedSocialUntil); painUntil.SetValue(expression, savedPainUntil);
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                pawn.drafter.Drafted = drafted;
                pawn.needs.mood.CurLevel = originalMood;
                if (originalRest.HasValue) pawn.needs.rest.CurLevel = originalRest.Value;
                human.Position = humanPosition;
                human.Notify_Teleported();
                expression.SetPreview(null);
                expression.Refresh();
            }
        }

        private static void ResetInteractionClock(Pawn a, Pawn b)
        {
            FieldInfo time = AccessTools.Field(typeof(Pawn_InteractionsTracker), "lastInteractionTime");
            time.SetValue(a.interactions, -9999); time.SetValue(b.interactions, -9999);
        }

        private static void CapturePolicyState(Pawn pawn, FaceExpression expected, string label, Action<Pawn, string, Rot4, float, float, bool> capture)
        {
            pawn.GetComp<ExpressionComp>().Refresh();
            Require(pawn.GetComp<ExpressionComp>().Current == expected, "automatic expression trigger: " + label + " / actual=" + pawn.GetComp<ExpressionComp>().Current);
            Frame(pawn, "normal", "angled", "normal", Vector3.zero);
            string lid = Expressions.Lid(expected);
            foreach (Rot4 direction in new[] { Rot4.South, Rot4.East })
            {
                string name = "trigger-" + label + "-" + direction;
                capture(pawn, name, direction, 3f, 0, false);
                RequireFaceState(pawn, direction, lid, Expressions.Brow(expected), Expressions.Mouth(expected, pawn.GetComp<ExpressionComp>().VisualAge) ?? "normal", name);
            }
        }

        private static void CheckExpressionMatrix(Pawn pawn, string folder, Action<Pawn, string, Rot4, float, float, bool> capture)
        {
            var materials = new List<string>();
            try
            {
                holdAnimation = true;
                faceOnly = GenCommandLine.CommandLineArgPassed("twlk-fa-style");
                foreach (Rot4 direction in new[] { Rot4.South, Rot4.East, Rot4.West, Rot4.North })
                foreach (string lid in new[] { "normal", "close" })
                foreach (string brow in new[] { "normal", "flat", "angled", "s-shaped" })
                foreach (string mouth in new[] { "normal", "open" })
                {
                    // Returning from a closed frame to an open frame is part of
                    // the matrix, so stale graphic or portrait caches are visible.
                    Frame(pawn, lid, brow, mouth, new Vector3(0.005f, 0, -0.002f));
                    foreach (bool portrait in new[] { false, true })
                    {
                        string name = "expressions-" + direction + "-" + lid + "-" + brow + "-" + mouth + "-" + (portrait ? "portrait" : "map");
                        capture(pawn, name, direction, faceOnly ? 4.5f : 3f, 0, portrait);
                        RequireFaceState(pawn, direction, lid, brow, mouth, name);
                        materials.Add(name + "\t" + string.Join(" | ", Requests(pawn).Select(r => r.material?.mainTexture?.name ?? "null")));
                    }
                }
                File.WriteAllLines(Path.Combine(folder, "expression-materials.txt"), materials);
            }
            finally
            {
                faceOnly = false;
                pawn.Drawer.renderer.SetAllGraphicsDirty();
            }
        }

        private static void RequireFaceState(Pawn pawn, Rot4 direction, string lid, string brow, string mouth, string label)
        {
            List<PawnGraphicDrawRequest> requests = Requests(pawn);
            string[] textures = requests.Select(r => r.material?.mainTexture?.name ?? "null").ToArray();
            string suffix = direction == Rot4.South ? "south" : direction == Rot4.North ? "north" : "east";
            bool head = requests.Count(r => r.node is PawnRenderNode_Head) == 0
                && textures.Count(t => t.StartsWith("TWLK_FA/Head/")) == 1
                && textures.Contains("TWLK_FA/Head/Unisex/normal_" + suffix);
            bool features;
            if (direction == Rot4.North)
                // FA retains disabled north-facing nodes as null-material
                // requests. Only a request with a material can draw a feature.
                features = !requests.Any(r => r.node is CroppedFaceNode && r.material != null);
            else
            {
                bool lids = textures.Count(t => t.StartsWith("TWLK_FA/Lid/")) == 1
                    && textures.Contains("TWLK_FA/Lid/Unisex/" + lid + "_" + suffix);
                bool brows = textures.Count(t => t.StartsWith("TWLK_FA/Brow/")) == 1
                    && (brow == null || textures.Contains("TWLK_FA/Brow/Unisex/" + brow + "_" + suffix));
                bool mouths = textures.Count(t => t.StartsWith("TWLK_FA/Mouth/")) == 1
                    && (mouth == null || textures.Contains("TWLK_FA/Mouth/Unisex/" + mouth + "_" + suffix));
                int irises = textures.Count(t => t.StartsWith("TWLK_FA/Gaze/"));
                int whites = textures.Count(t => t.StartsWith("TWLK_FA/Sclera/"));
                bool eyes = lid == "close" ? irises == 0 && whites == 0 : irises == 1 && whites == 1;
                features = lids && brows && mouths && eyes;
            }
            if (!head || !features)
                throw new InvalidOperationException("[TWLK/FA validation] Incorrect rendered face state: " + label + "\n" + string.Join("\n", textures));
            Require(true, "rendered head, eye visibility and expression layers match: " + label);
        }

        private static void FilterStyleDrawRequests(PawnRenderTree __instance)
        {
            if (!faceOnly) return;
            var requests = (List<PawnGraphicDrawRequest>)RequestsField.GetValue(__instance);
            requests.RemoveAll(r => !(r.node is PawnRenderNode_Head) && !(r.node is NLFacialAnimationPartNode));
            if (referenceMaterial != null)
                for (int i = 0; i < requests.Count; i++)
                    if (requests[i].node is PawnRenderNode_Head)
                    {
                        PawnGraphicDrawRequest request = requests[i];
                        request.material = referenceMaterial;
                        requests[i] = request;
                    }
        }

        private static void CaptureStyle(Pawn pawn, string name, string folder, Action<Pawn, string, Rot4, float, float, bool> capture)
        {
            if (!GenCommandLine.CommandLineArgPassed("twlk-fa-style")) return;
            bool previousHold = holdAnimation;
            ExpressionComp expression = pawn.GetComp<ExpressionComp>();
            bool previousNative = expression.NativePreview;
            expression.SetPreview(null, true);
            try
            {
                holdAnimation = true;
                faceOnly = true;
                Frame(pawn, "normal", "normal", "normal", Vector3.zero);
                foreach (Rot4 direction in new[] { Rot4.South, Rot4.East })
                {
                    pawn.Drawer.renderer.SetAllGraphicsDirty();
                    string key = "style-" + name + "-" + direction;
                    capture(pawn, key, direction, 4.5f, 0, true);
                    var details = new List<string> { "skin=" + pawn.story.SkinColor.ToString("F6"), "headType=" + pawn.story.headType.defName,
                        "colorSpace=" + QualitySettings.activeColorSpace };
                    PawnGraphicDrawRequest head = Requests(pawn).First(r => r.node is PawnRenderNode_Head
                        || r.material?.mainTexture?.name?.StartsWith("TWLK_FA/Head/") == true);
                    Matrix4x4 headMatrix = head.preDrawnComputedMatrix;
                    float headWidth = headMatrix.MultiplyVector(Vector3.right * head.mesh.bounds.size.x).magnitude;
                    float headHeight = headMatrix.MultiplyVector(Vector3.forward * head.mesh.bounds.size.z).magnitude;
                    Vector3 headOrigin = headMatrix.MultiplyPoint3x4(Vector3.zero);
                    Vector4 geometry = new Vector4(headWidth, headHeight, headOrigin.x, headOrigin.z);
                    string geometryKey = pawn.kindDef.defName + "-" + direction;
                    if (name.EndsWith("-adapted"))
                    {
                        styleGeometry[geometryKey] = geometry;
                        Require(Requests(pawn).Where(r => r.node is CroppedFaceNode).All(r =>
                            Mathf.Abs(r.preDrawnComputedMatrix.MultiplyVector(Vector3.right * r.mesh.bounds.size.x).magnitude - headWidth / 4) < 0.000001f
                            && Mathf.Abs(r.preDrawnComputedMatrix.MultiplyVector(Vector3.forward * r.mesh.bounds.size.z).magnitude - headHeight / 8) < 0.000001f
                            && Mathf.Abs(r.preDrawnComputedMatrix.MultiplyPoint3x4(Vector3.zero).x - headOrigin.x) < 0.000001f
                            && Mathf.Abs(r.preDrawnComputedMatrix.MultiplyPoint3x4(Vector3.zero).z - headOrigin.z - headHeight / 32) < 0.000001f),
                            "all facial crops align to original canvas: " + geometryKey);
                        CheckFaceDepth(head, Requests(pawn), details, geometryKey);
                    }
                    else Require(styleGeometry.TryGetValue(geometryKey, out Vector4 adapted) && (geometry - adapted).sqrMagnitude < 0.000000000001f,
                        "adapted and original head dimensions and position match: " + geometryKey);
                    foreach (PawnGraphicDrawRequest request in Requests(pawn))
                    {
                        if (request.material == null || request.mesh == null) continue;
                        Material material = request.material;
                        Matrix4x4 matrix = request.preDrawnComputedMatrix;
                        Vector3 size = request.mesh.bounds.size;
                        details.Add("node=" + request.node.GetType().Name + " texture=" + material.mainTexture?.name + " shader=" + material.shader.name
                            + " format=" + (material.mainTexture as Texture2D)?.format + " mesh=" + size.ToString("F7")
                            + " worldWidth=" + matrix.MultiplyVector(Vector3.right * size.x).magnitude.ToString("F7")
                            + " worldHeight=" + matrix.MultiplyVector(Vector3.forward * size.z).magnitude.ToString("F7")
                            + " origin=" + matrix.MultiplyPoint3x4(Vector3.zero).ToString("F7"));
                        foreach (string property in new[] { "_Color", "_ColorTwo", "_ColorThree", "_SkinColor", "_ShadowColor" })
                            if (material.HasProperty(property)) details.Add(property + "=" + material.GetColor(property).ToString("F6"));
                    }
                    File.WriteAllLines(Path.Combine(folder, key + ".txt"), details);
                    if (name.EndsWith("-adapted"))
                    {
                        Frame(pawn, "close", "normal", "normal", Vector3.zero);
                        string closedName = "style-" + pawn.kindDef.defName + "-closed-" + direction;
                        capture(pawn, closedName, direction, 4.5f, 0, true);
                        RequireFaceState(pawn, direction, "close", "normal", "normal", closedName);
                        Frame(pawn, "normal", "normal", "normal", Vector3.zero);
                    }
                    if (name.EndsWith("-original"))
                    {
                        string facing = direction == Rot4.South ? "south" : "east";
                        if (!referenceTextures.TryGetValue(facing, out Texture2D reference))
                        {
                            string file = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(Artwork).Assembly.Location), "..", "..",
                                "Textures", "Things", "Pawn", "Tiantu", "Heads", "TusiYuanHead_" + facing + ".png"));
                            reference = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                            Require(ImageConversion.LoadImage(reference, File.ReadAllBytes(file), false), "uncompressed author reference loaded: " + facing);
                            reference.name = "AuthorReference-" + facing;
                            reference.wrapMode = TextureWrapMode.Clamp;
                            reference.filterMode = FilterMode.Trilinear;
                            reference.anisoLevel = 2;
                            Artwork.BuildMipmaps(reference);
                            reference.Apply(false, true);
                            referenceTextures.Add(facing, reference);
                        }
                        referenceMaterial = new Material(head.material) { mainTexture = reference };
                        try { capture(pawn, "style-" + pawn.kindDef.defName + "-source-" + direction, direction, 4.5f, 0, true); }
                        finally { UnityEngine.Object.Destroy(referenceMaterial); referenceMaterial = null; }
                    }
                }
            }
            finally
            {
                faceOnly = false;
                holdAnimation = previousHold;
                expression.SetPreview(null, previousNative);
                pawn.Drawer.renderer.SetAllGraphicsDirty();
            }
        }

        private static void CheckFaceDepth(PawnGraphicDrawRequest head, IEnumerable<PawnGraphicDrawRequest> requests,
            List<string> details, string label)
        {
            Vector3[] headVertices = head.mesh.vertices;
            int[] headTriangles = head.mesh.triangles;
            Matrix4x4 headInverse = head.preDrawnComputedMatrix.inverse;
            PawnGraphicDrawRequest[] crops = requests.Where(r => r.node is CroppedFaceNode && r.material != null).ToArray();
            Require(crops.Length >= 5, "depth check has actual visible facial draw requests: " + label);
            foreach (PawnGraphicDrawRequest request in crops)
            {
                Matrix4x4 relative = headInverse * request.preDrawnComputedMatrix;
                Vector3[] vertices = request.mesh.vertices.Select(relative.MultiplyPoint3x4).ToArray();
                int[] triangles = request.mesh.triangles;
                var samples = new List<Vector3>(vertices);
                for (int i = 0; i < triangles.Length; i += 3)
                    samples.Add((vertices[triangles[i]] + vertices[triangles[i + 1]] + vertices[triangles[i + 2]]) / 3f);
                float minimum = float.MaxValue, maximum = float.MinValue;
                foreach (Vector3 sample in samples)
                {
                    float margin = sample.y - SurfaceHeight(headVertices, headTriangles, sample.x, sample.z);
                    minimum = Mathf.Min(minimum, margin);
                    maximum = Mathf.Max(maximum, margin);
                }
                string texture = request.material.mainTexture?.name ?? "unknown";
                Require(minimum > 0 && maximum - minimum < 0.000001f,
                    "cropped surface follows the original head with positive clearance: " + label + " / " + texture);
                details.Add("depth texture=" + texture + " vertices=" + vertices.Length
                    + " minHeadClearance=" + minimum.ToString("F9") + " maxHeadClearance=" + maximum.ToString("F9"));
                if (texture == "TWLK_FA/Sclera/Unisex/normal_south")
                {
                    // This lower-left sclera sample is opaque in the PNG.
                    // Check mesh coverage too: a smaller quad can hide the sample
                    // even when the texture passes the alpha check.
                    Bounds bounds = head.mesh.bounds;
                    float x = bounds.min.x + bounds.size.x * (445.5f / 1024f);
                    float z = bounds.max.z - bounds.size.z * (485.5f / 1024f);
                    float headY = SurfaceHeight(headVertices, headTriangles, x, z);
                    float current = SurfaceHeight(vertices, triangles, x, z) - headY;
                    Mesh previous = MeshPool.GetMeshSetForSize(bounds.size.x / 4f, bounds.size.z / 8f).MeshAt(Rot4.South);
                    float old = SurfaceHeight(previous.vertices.Select(relative.MultiplyPoint3x4).ToArray(), previous.triangles, x, z) - headY;
                    Require(current > 0, "reported lower-left sclera pixel is in front of the head: " + label);
                    details.Add("reportedPixel=445,485 currentHeadClearance=" + current.ToString("F9")
                        + " previousUniformCropHeadClearance=" + old.ToString("F9"));
                }
            }
        }

        private static float SurfaceHeight(Vector3[] vertices, int[] triangles, float x, float z)
        {
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                float denominator = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(denominator) < 0.0000000001f) continue;
                float wa = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / denominator;
                float wb = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / denominator;
                float wc = 1f - wa - wb;
                if (wa >= -0.00001f && wb >= -0.00001f && wc >= -0.00001f) return wa * a.y + wb * b.y + wc * c.y;
            }
            throw new InvalidOperationException("Surface sample lies outside the head/crop mesh: " + x + "," + z);
        }

        private static void CheckSleepingInBed(Pawn pawn, Action<Pawn, string, Rot4, float, float, bool> capture)
        {
            IntVec3 position = pawn.Position;
            Rot4 rotation = pawn.Rotation;
            bool drafted = pawn.Drafted;
            float? rest = pawn.needs.rest?.CurLevel;
            var bed = (Building_Bed)ThingMaker.MakeThing(ThingDefOf.Bed, ThingDefOf.WoodLog);
            try
            {
                bed.SetFaction(Faction.OfPlayer);
                Require(GenPlace.TryPlaceThing(bed, position + new IntVec3(5, 0, 0), pawn.Map, ThingPlaceMode.Near), "isolated sleep-test bed placed");
                if (pawn.drafter != null) pawn.drafter.Drafted = false;
                // The preceding real-damage test can leave a brief hit stun.
                // Let the game finish it before starting the native sleep job.
                for (int tick = 0; tick < 180 && pawn.stances.FullBodyBusy; tick++) Find.TickManager.DoSingleTick();
                if (pawn.needs.rest != null) pawn.needs.rest.CurLevel = .1f;
                pawn.Position = bed.GetSleepingSlotPos(0);
                pawn.Notify_Teleported();
                Job job = JobMaker.MakeJob(JobDefOf.LayDown, bed);
                job.forceSleep = true;
                job.playerForced = true;
                pawn.jobs.StartJob(job, JobCondition.InterruptForced);
                var driver = pawn.jobs.curDriver as JobDriver_LayDown;
                Require(driver != null, "native LayDown job started");
                for (int i = 0; i < 180 && pawn.jobs.curDriver == driver && !driver.asleep; i++) Find.TickManager.DoSingleTick();
                Require(pawn.CurrentBed() == bed && pawn.GetPosture() == PawnPosture.LayingInBed && driver.asleep && !pawn.Awake(),
                    "native bed posture and asleep state established / bed=" + (pawn.CurrentBed() == bed)
                    + " posture=" + pawn.GetPosture() + " asleep=" + driver.asleep + " job=" + pawn.CurJobDef?.defName + " toil=" + driver.CurToilIndex);
                pawn.GetComp<ExpressionComp>().Refresh();
                Require(pawn.GetComp<ExpressionComp>().Current == FaceExpression.Sleeping, "real sleep has priority over mood and social expressions");
                holdAnimation = false;
                var controller = pawn.GetComp<FacialAnimationControllerComp>();
                int start = Find.TickManager.TicksGame + 2000;
                for (int tick = start; tick < start + 600; tick++)
                {
                    controller.UpdateStatus(tick);
                    controller.UpdateAnimation();
                }
                holdAnimation = true;
                string lid = pawn.GetComp<LidControllerComp>().GetGraphic(NLFacialAnimationLayerType.Basic, RotDrawMode.Fresh)?.path;
                Require(lid != null && lid.Contains("close"), "native LayDown animation selects closed lid");
                foreach (Rot4 direction in new[] { Rot4.South, Rot4.East, Rot4.West, Rot4.North })
                foreach (bool portrait in new[] { false, true })
                {
                    string name = "actual-bed-sleep-" + (portrait ? "portrait" : "map") + "-" + direction;
                    pawn.Rotation = direction;
                    pawn.Drawer.renderer.SetAllGraphicsDirty();
                    capture(pawn, name, direction, 3f, 0, portrait);
                    RequireFaceState(pawn, direction, "close", null, null, name);
                    if (direction == Rot4.South)
                        capture(pawn, "actual-bed-sleep-" + (portrait ? "portrait" : "map"), direction, 3f, 0, portrait);
                }
            }
            finally
            {
                holdAnimation = true;
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                pawn.Position = position;
                pawn.Rotation = rotation;
                pawn.Notify_Teleported();
                if (pawn.drafter != null) pawn.drafter.Drafted = drafted;
                if (rest.HasValue) pawn.needs.rest.CurLevel = rest.Value;
                if (!bed.Destroyed) bed.Destroy();
                pawn.Drawer.renderer.SetAllGraphicsDirty();
                pawn.GetComp<ExpressionComp>().Refresh();
            }
        }

        private static object GetSetting(object settings, MemberInfo member) => member is FieldInfo field ? field.GetValue(settings) : ((PropertyInfo)member).GetValue(settings);
        private static void SetSetting(object settings, MemberInfo member, object value)
        {
            if (member is FieldInfo field) field.SetValue(settings, value);
            else ((PropertyInfo)member).SetValue(settings, value);
        }

        private static List<PawnGraphicDrawRequest> Requests(Pawn pawn) => (List<PawnGraphicDrawRequest>)RequestsField.GetValue(pawn.Drawer.renderer.renderTree);

        private static void Frame(Pawn pawn, string lid, string brow, string mouth, Vector3 gaze, Vector3? mouthOffset = null)
        {
            var frame = new FaceAnimationDef.AnimationFrame
            {
                headShapeDef = DefDatabase<HeadShapeDef>.GetNamed("normal"),
                lidShapeDef = DefDatabase<LidShapeDef>.GetNamed(lid),
                eyeballShapeDef = DefDatabase<EyeballShapeDef>.GetNamed("normal"),
                browShapeDef = DefDatabase<BrowShapeDef>.GetNamed(brow),
                mouthShapeDef = DefDatabase<MouthShapeDef>.GetNamed(mouth),
                headOffset = Vector3.zero, lidOffset = Vector3.zero, browOffset = Vector3.zero,
                mouthOffset = mouthOffset ?? Vector3.zero, eyeballOffset = gaze, eyeballOffsetL = Vector3.zero, eyeballOffsetR = Vector3.zero
            };
            var mapper = new AnimationFrameMapper(pawn);
            for (int i = 0; i < 15; i++) mapper.ApplyFrame(frame, true);
        }

        private static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException("[TWLK/FA validation] FAIL: " + description);
            report.Add("PASS " + description);
            Log.Message("[TWLK/FA validation] PASS: " + description);
        }
    }
}
