using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using FacialAnimation;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace TWLK.FA
{
    public static class Bridge
    {
        private static readonly FieldInfo CompsByType = AccessTools.Field(typeof(ThingWithComps), "compsByType");
        private static readonly Type DrawCompType = AccessTools.TypeByName("FacialAnimation.DrawFaceGraphicsComp");
        private static readonly PropertyInfo FaceTypeNameProperty =
            AccessTools.Property(typeof(IFacialAnimationController), "FaceTypeDefName");
        private static readonly MethodInfo SetDirtyInterfaceMethod =
            AccessTools.Method(typeof(IFacialAnimationController), "SetDirty");
        private static readonly MethodInfo SetGeneChangedInterfaceMethod =
            AccessTools.Method(typeof(IFacialAnimationController), "SetGeneChanged");
        private static readonly Dictionary<Type, string> FaceTypes = new Dictionary<Type, string>
        {
            { typeof(HeadControllerComp), "TWLK_TiantuFAHead" },
            { typeof(EyeballControllerComp), "TWLK_TiantuFAEye" },
            { typeof(LidControllerComp), "TWLK_TiantuFALid" },
            { typeof(BrowControllerComp), "TWLK_TiantuFABrow" },
            { typeof(MouthControllerComp), "TWLK_TiantuFAMouth" },
            { typeof(LidOptionControllerComp), "TWLK_TiantuFALidOption" },
            { typeof(SkinControllerComp), "TWLK_TiantuFASkin" },
            { typeof(EmotionControllerComp), "TWLK_TiantuFAEmotion" }
        };
        private static List<CompProperties> requiredComps;

        public static bool Initialize(Harmony harmony)
        {
            if (DrawCompType == null) return false;
            ValidateDisplayTypes();
            MethodInfo renderNodes = TWLK_PatchSafety.ExactMethod(DrawCompType, "CompRenderNodes", typeof(List<PawnRenderNode>), Type.EmptyTypes);
            MethodInfo checkDrawing = TWLK_PatchSafety.ExactMethod(DrawCompType, "CheckEnableDrawing", typeof(bool), new[] { typeof(Pawn) });
            if (renderNodes == null || checkDrawing == null || CompsByType == null || CompsByType.IsStatic || CompsByType.FieldType.IsValueType)
                throw new MissingMemberException("FA drawing signatures or ThingWithComps component cache changed.");
            ThingDef race = DefDatabase<ThingDef>.GetNamed("TWLK_Tiantu");
            FaceAdjustmentDef adjustment = DefDatabase<FaceAdjustmentDef>.GetNamed("TWLK_TiantuFaceAdjustment");
            if (!race.race.body.AllParts.Any(part => part.untranslatedCustomLabel == adjustment.LeftEyeLabel)
                || !race.race.body.AllParts.Any(part => part.untranslatedCustomLabel == adjustment.RightEyeLabel))
                throw new InvalidOperationException("Tiantu optical sensor labels do not match FA.");
            foreach (var entry in FaceTypes)
            {
                Type baseType = entry.Key;
                while (baseType != null && (!baseType.IsGenericType || baseType.GetGenericTypeDefinition() != typeof(ControllerBaseComp<,>))) baseType = baseType.BaseType;
                if (baseType == null || GenDefDatabase.GetDef(baseType.GetGenericArguments()[0], entry.Value, false) == null)
                    throw new InvalidOperationException("Missing Tiantu face definition " + entry.Value);
            }
            List<CompProperties> originalComps = race.comps;
            try
            {
            Artwork.Load(harmony);
            requiredComps = new List<CompProperties> { new CompProperties { compClass = DrawCompType } };
            requiredComps.AddRange(FaceTypes.Keys.Select(type => new CompProperties { compClass = type }));
            requiredComps.Add(new CompProperties { compClass = typeof(ExpressionComp) });
            requiredComps.Add(new CompProperties { compClass = typeof(FacialAnimationControllerComp) });
            race.comps = new List<CompProperties>(race.comps);
            race.comps.RemoveAll(properties => IsManaged(properties?.compClass));
            race.comps.AddRange(requiredComps);
            harmony.Patch(renderNodes, postfix: new HarmonyMethod(typeof(Bridge), nameof(AdaptNodes)));
            harmony.Patch(checkDrawing, postfix: new HarmonyMethod(typeof(Bridge), nameof(CheckDrawing)));
            MethodInfo gameFinalizeInit = AccessTools.Method(typeof(Game), nameof(Game.FinalizeInit));
            if (gameFinalizeInit != null)
                harmony.Patch(gameFinalizeInit, postfix: new HarmonyMethod(typeof(Bridge), nameof(OnGameFinalizeInit)));
            Expressions.Install(harmony);
            return true;
            }
            catch
            {
                race.comps = originalComps;
                throw; // Main bridge rolls back only this adapter's owner.
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ValidateDisplayTypes()
        {
            // FA may change this interface without changing its assembly version.
            // Resolve every concrete proxy before changing the race or installing
            // global render hooks, so initialization can retain the original head.
            Type[] displayTypes = { typeof(OrdinaryFaceDisplay), typeof(EyeDisplay), typeof(ScleraDisplay), typeof(LidDisplay),
                typeof(BrowDisplay), typeof(MouthDisplay), typeof(StaticDisplay),
                typeof(AccentDisplay), typeof(VaporDisplay) };
            foreach (Type type in displayTypes)
                type.GetInterfaceMap(typeof(IFacialAnimationController));
        }

        // Artwork.Prepare creates the skin-tinted mouth textures and their
        // mipmaps lazily from the first adapted render tree.  A loaded map can
        // therefore pay that cost on the first visible movement of each Tiantu
        // pawn.  Run it in the load tail while the loading screen still owns
        // the frame, after Game.FinalizeInit has restored all pawn comps.
        private static void OnGameFinalizeInit(Game __instance)
        {
            if (__instance == null) return;
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                if (!UnityData.IsInMainThread || !Artwork.Ready) return;
                Map map = __instance.CurrentMap;
                if (map == null) return;
                var stopwatch = System.Diagnostics.Stopwatch.StartNew();
                int prepared = 0;
                foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
                {
                    if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) continue;
                    if (TWLK_TiantuOrdinaryFaceUtility.SupportsLayeredFace(pawn))
                    {
                        try
                        {
                            EnsureComponents(pawn);
                            TWLK_TiantuOrdinaryFaceUtility.EnsureAppearance(pawn);
                            if (TWLK_TiantuOrdinaryFaceUtility.LayersReady(TWLK_TiantuOrdinaryFaceUtility.Face(pawn)))
                                OrdinaryFaceAdapter.Prepare(pawn);
                            pawn.Drawer?.renderer?.EnsureGraphicsInitialized();
                        }
                        catch (Exception exception)
                        {
                            Log.Warning("[TWLK/FA] Ordinary face load preparation failed " + pawn.ThingID + ": " + exception.Message);
                        }
                        continue;
                    }
                    try
                    {
                        EnsureComponents(pawn);
                        Artwork.Prepare(pawn);
                        // Prepare the FA palette alone does not build the
                        // pawn render tree.  If this remains lazy, the first
                        // movement after loading initializes every Tiantu
                        // renderer in one frame.
                        pawn.Drawer?.renderer?.EnsureGraphicsInitialized();
                        prepared++;
                    }
                    catch (Exception exception)
                    {
                        Log.Warning("[TWLK/FA] 载入阶段预热面部调色板失败 " + pawn.ThingID + ": " + exception.Message);
                    }
                }
                Log.Message("[TWLK/FA] load face palette prewarm pawns=" + prepared
                    + " elapsedMs=" + stopwatch.Elapsed.TotalMilliseconds.ToString("F1"));
            });
        }

        private static bool IsManaged(Type type) => type != null && (FaceTypes.ContainsKey(type) || type == DrawCompType
            || type == typeof(FacialAnimationControllerComp) || type == typeof(ExpressionComp));

        public static void EnsureComponents(Pawn pawn)
        {
            if (!Artwork.Ready || !TWLK_TiantuUtility.IsTiantuPawn(pawn) || pawn.AllComps == null) return;
            bool changed = false;
            var seen = new HashSet<Type>();
            for (int i = pawn.AllComps.Count - 1; i >= 0; i--)
            {
                Type type = pawn.AllComps[i]?.GetType();
                if (!IsManaged(type) || seen.Add(type)) continue;
                pawn.AllComps.RemoveAt(i);
                changed = true;
            }
            foreach (CompProperties properties in requiredComps)
            {
                ThingComp comp = pawn.AllComps.FirstOrDefault(value => value.GetType() == properties.compClass);
                if (comp == null)
                {
                    comp = (ThingComp)Activator.CreateInstance(properties.compClass);
                    comp.parent = pawn;
                    comp.Initialize(properties);
                    pawn.AllComps.Add(comp);
                    changed = true;
                }
                if (comp is IFacialAnimationController controller && FaceTypes.TryGetValue(comp.GetType(), out string name) && FaceTypeName(controller) != name)
                {
                    SetFaceTypeName(controller, name);
                    SetDirty(controller);
                }
            }
            if (changed) CompsByType.SetValue(pawn, null);
            pawn.GetComp<ExpressionComp>()?.Refresh();
        }

        internal static string FaceTypeName(IFacialAnimationController controller)
        {
            if (controller == null) return null;
            if (FaceTypeNameProperty != null)
            {
                return FaceTypeNameProperty.GetValue(controller, null) as string;
            }

            PropertyInfo faceType = AccessTools.Property(controller.GetType(), "FaceType");
            return (faceType?.GetValue(controller, null) as Def)?.defName;
        }

        internal static void SetFaceTypeName(IFacialAnimationController controller, string name)
        {
            if (controller == null || string.IsNullOrEmpty(name)) return;
            if (FaceTypeNameProperty != null && FaceTypeNameProperty.CanWrite)
            {
                FaceTypeNameProperty.SetValue(controller, name, null);
                return;
            }

            PropertyInfo faceType = AccessTools.Property(controller.GetType(), "FaceType");
            Type faceTypeDef = faceType?.PropertyType;
            if (faceType == null || !faceType.CanWrite || faceTypeDef == null) return;
            object def = GenDefDatabase.GetDef(faceTypeDef, name, false);
            if (def != null) faceType.SetValue(controller, def, null);
        }

        internal static void SetDirty(IFacialAnimationController controller)
        {
            MethodInfo method = SetDirtyInterfaceMethod ?? AccessTools.Method(controller?.GetType(), "SetDirty");
            method?.Invoke(controller, null);
        }

        internal static void SetGeneChanged(IFacialAnimationController controller)
        {
            MethodInfo method = SetGeneChangedInterfaceMethod ?? AccessTools.Method(controller?.GetType(), "SetGeneChanged");
            method?.Invoke(controller, null);
        }

        private static void CheckDrawing(Pawn __0, ref bool __result)
        {
            if (TWLK_TiantuUtility.IsTiantuPawn(__0)) __result &= Artwork.Ready;
            if (TWLK_TiantuOrdinaryFaceUtility.SupportsLayeredFace(__0))
                __result &= TWLK_TiantuOrdinaryFaceUtility.LayersReady(TWLK_TiantuOrdinaryFaceUtility.Face(__0));
        }

        private static void AdaptNodes(ThingComp __instance, ref List<PawnRenderNode> __result)
        {
            Pawn pawn = __instance?.parent as Pawn;
            if (!Artwork.Ready || !TWLK_TiantuUtility.IsTiantuPawn(pawn) || __result == null) return;
            if (TWLK_TiantuOrdinaryFaceUtility.SupportsLayeredFace(pawn))
            {
                TWLK_TiantuOrdinaryFaceUtility.EnsureAppearance(pawn);
                if (!TWLK_TiantuOrdinaryFaceUtility.LayersReady(TWLK_TiantuOrdinaryFaceUtility.Face(pawn)))
                {
                    // No native FA graphic may replace an incomplete ordinary
                    // profile. CheckDrawing leaves the complete authored head
                    // visible; clearing nodes also protects direct tree rebuilds.
                    __result.Clear();
                    return;
                }
                OrdinaryFaceAdapter.Adapt(pawn, __result);
                return;
            }
            AdaptTiantuNodes(pawn, __result);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AdaptTiantuNodes(Pawn pawn, List<PawnRenderNode> nodes)
        {
            Artwork.Prepare(pawn);
            // Construct owned meshes while resolving nodes, before parallel drawing.
            GraphicMeshSet faceMeshes = FaceMeshes.For(GraphicHelper.GetHeadMeshSet(pawn));
            EyeballControllerComp eyes = pawn.GetComp<EyeballControllerComp>();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (!(nodes[i] is NLFacialAnimationPartNode part)) continue;
                if (part.controller is HeadControllerComp) continue;
                IFacialAnimationController display;
                if (part.controller is EyeballControllerComp && part.layerType == NLFacialAnimationLayerType.Basic)
                    display = new EyeDisplay(eyes, pawn);
                else if (part.controller is LidControllerComp && part.layerType == NLFacialAnimationLayerType.Bottom)
                    display = new ScleraDisplay(eyes, pawn);
                else if (part.controller is LidControllerComp && part.layerType == NLFacialAnimationLayerType.Basic)
                    display = new LidDisplay(part.controller, pawn);
                else if (part.controller is BrowControllerComp)
                    display = new BrowDisplay(part.controller, pawn);
                else if (part.controller is MouthControllerComp)
                    display = new MouthDisplay(part.controller, pawn);
                else if (part.controller is SkinControllerComp && part.layerType == NLFacialAnimationLayerType.Basic)
                    display = new AccentDisplay(part.controller, pawn);
                else if (part.controller is EmotionControllerComp && part.layerType == NLFacialAnimationLayerType.Basic)
                    display = new VaporDisplay(part.controller, pawn);
                // Opening changes the lip shape at the author's mouth center;
                // translating the side mouth can move its edge off the jaw.
                else display = new StaticDisplay(part.controller, pawn);
                nodes[i] = new CroppedFaceNode(pawn, part.Props, pawn.Drawer.renderer.renderTree, faceMeshes)
                {
                    controller = display, layerType = part.layerType, rotDrawMode = part.rotDrawMode, overrideHeadRot = part.overrideHeadRot
                };
            }
        }
    }

    internal abstract class Display : IFacialAnimationController
    {
        protected readonly IFacialAnimationController Inner;
        protected readonly Pawn Pawn;
        private readonly ExpressionComp expression;
        protected Display(IFacialAnimationController inner, Pawn pawn) { Inner = inner; Pawn = pawn; expression = pawn.GetComp<ExpressionComp>(); }
        protected bool Native => expression?.NativePreview == true;
        protected FaceExpression Expression => Native ? FaceExpression.Neutral : expression?.Current ?? FaceExpression.Neutral;
        protected int Age => expression?.VisualAge ?? 0;
        protected bool Closed => Pawn.Dead || (!Native && Expressions.Closed(Expression));
        public string FaceTypeDefName { get => Bridge.FaceTypeName(Inner); set => Bridge.SetFaceTypeName(Inner, value); }
        public virtual Graphic GetGraphic(NLFacialAnimationLayerType layer, RotDrawMode mode)
        {
            Graphic graphic = Artwork.WithSkin(Pawn, Artwork.ResolveOwned(Inner.GetGraphic(layer, mode)));
            // None 层（吐雾/可选眼睑）是全透明贴图：返回 null 让渲染树跳过这一层，
            // 省一次 draw call。视觉上与画一个透明 quad 等价（FA 节点本就处理 null，
            // EyeDisplay 闭眼路径同理）。
            return graphic?.path != null && graphic.path.StartsWith(Artwork.Prefix + "None", StringComparison.Ordinal) ? null : graphic;
        }
        public virtual Vector3 GetOffset(NLFacialAnimationLayerType layer, bool portrait, Rot4 facing)
            => new Vector3(0f, 0f, GraphicHelper.GetHeadMeshSet(Pawn).y * (32f / 1024f));
        public void InitializeIfNeed() => Inner.InitializeIfNeed();
        public void ReloadIfNeed() => Inner.ReloadIfNeed();
        public void SetDirty() => Bridge.SetDirty(Inner);
        public void SetGeneChanged() => Bridge.SetGeneChanged(Inner);
    }

    internal sealed class EyeDisplay : Display
    {
        private readonly EyeballControllerComp eyes;
        private readonly Pawn pawn;
        internal EyeDisplay(EyeballControllerComp eyes, Pawn pawn) : base(eyes, pawn) { this.eyes = eyes; this.pawn = pawn; }
        public override Graphic GetGraphic(NLFacialAnimationLayerType layer, RotDrawMode mode)
        {
            if (Closed || Inner.GetGraphic(layer, mode) == null) return null;
            Vector2 size = GraphicHelper.GetHeadMeshSet(pawn);
            Vector3 offset = eyes.GetOffset();
            int x = Mathf.Clamp(Mathf.RoundToInt(offset.x * 1024f / size.x), -2, 2) + 2;
            int y = Mathf.Clamp(Mathf.RoundToInt(-offset.z * 1024f / size.y), -2, 2) + 2;
            if (Expression == FaceExpression.Embarrassed) { x = Math.Max(0, x - 1); y = Math.Min(4, y + 1); }
            if (Expression == FaceExpression.Silent || Expression == FaceExpression.Sad) y = Math.Min(4, y + 1);
            return Expression == FaceExpression.Love ? Artwork.LoveGazes[x, y]
                : Expressions.Half(Expression) ? Artwork.HalfGazes[x, y] : Expressions.Soft(Expression) ? Artwork.SoftGazes[x, y] : Artwork.Gazes[x, y];
        }
        public override Vector3 GetOffset(NLFacialAnimationLayerType layer, bool portrait, Rot4 facing)
            => new Vector3(0f, 0f, GraphicHelper.GetHeadMeshSet(pawn).y * (32f / 1024f));
    }

    internal sealed class ScleraDisplay : Display
    {
        private readonly Pawn pawn;
        internal ScleraDisplay(EyeballControllerComp eyes, Pawn pawn) : base(eyes, pawn) { this.pawn = pawn; }
        public override Graphic GetGraphic(NLFacialAnimationLayerType layer, RotDrawMode mode)
            => Closed || Inner.GetGraphic(NLFacialAnimationLayerType.Basic, mode) == null ? null
                : Expressions.Half(Expression) ? Artwork.HalfSclera : Expressions.Soft(Expression) ? Artwork.SoftSclera : Artwork.Sclera;
    }

    internal sealed class LidDisplay : Display
    {
        private readonly Pawn pawn;
        internal LidDisplay(IFacialAnimationController inner, Pawn pawn) : base(inner, pawn) { this.pawn = pawn; }
        public override Graphic GetGraphic(NLFacialAnimationLayerType layer, RotDrawMode mode)
        {
            Graphic native = base.GetGraphic(layer, mode);
            if (Closed) return Artwork.ClosedLid;
            if (Expressions.Half(Expression) && native?.path?.Contains("/normal") == true) return Artwork.HalfLid;
            if (Expressions.Soft(Expression) && native?.path?.Contains("/normal") == true) return Artwork.SoftLid;
            return native;
        }
    }

    internal sealed class BrowDisplay : Display
    {
        internal BrowDisplay(IFacialAnimationController inner, Pawn pawn) : base(inner, pawn) { }
        public override Graphic GetGraphic(NLFacialAnimationLayerType layer, RotDrawMode mode)
        {
            Graphic native = base.GetGraphic(layer, mode);
            Graphic selected = Native || native == null || layer != NLFacialAnimationLayerType.Basic ? native
                : Artwork.TryNamed("Brow", Expressions.Brow(Expression), out Graphic brow) ? brow : native;
            return Artwork.WithHair(Pawn, selected);
        }
        public override Vector3 GetOffset(NLFacialAnimationLayerType layer, bool portrait, Rot4 facing)
        {
            if (!Native) return base.GetOffset(layer, portrait, facing);
            Vector3 offset = Inner.GetOffset(layer, portrait, facing);
            return base.GetOffset(layer, portrait, facing) + new Vector3(Mathf.Clamp(offset.x, -0.003f, 0.003f), offset.y, Mathf.Clamp(offset.z, -0.003f, 0.003f));
        }
    }

    internal sealed class MouthDisplay : Display
    {
        internal MouthDisplay(IFacialAnimationController inner, Pawn pawn) : base(inner, pawn) { }
        public override Graphic GetGraphic(NLFacialAnimationLayerType layer, RotDrawMode mode)
        {
            Graphic native = base.GetGraphic(layer, mode);
            string state = Expressions.Mouth(Expression, Age);
            return Native || state == null || native == null || layer != NLFacialAnimationLayerType.Basic ? native
                : Artwork.TryNamed("Mouth", state, out Graphic mouth) ? Artwork.WithSkin(Pawn, mouth) : native;
        }
    }

    internal sealed class StaticDisplay : Display
    {
        internal StaticDisplay(IFacialAnimationController inner, Pawn pawn) : base(inner, pawn) { }
    }

    internal sealed class AccentDisplay : Display
    {
        internal AccentDisplay(IFacialAnimationController inner, Pawn pawn) : base(inner, pawn) { }
        public override Graphic GetGraphic(NLFacialAnimationLayerType layer, RotDrawMode mode)
            => Native ? base.GetGraphic(layer, mode)
            : Artwork.TryNamed("Accent", Expressions.Accent(Expression), out Graphic accent) ? accent : base.GetGraphic(layer, mode);
    }

    internal sealed class VaporDisplay : Display
    {
        internal VaporDisplay(IFacialAnimationController inner, Pawn pawn) : base(inner, pawn) { }
        public override Graphic GetGraphic(NLFacialAnimationLayerType layer, RotDrawMode mode)
        {
            int frame = Native ? -1 : Expressions.VaporFrame(Expression, Age);
            string vaporName = frame >= 0 ? Artwork.VaporName(frame) : null;
            return vaporName != null && Artwork.TryNamed("Vapor", vaporName, out Graphic vapor)
                ? vapor : base.GetGraphic(layer, mode);
        }
    }

    internal sealed class CroppedFaceNode : NLFacialAnimationPartNode
    {
        private readonly GraphicMeshSet faceMeshes;
        internal CroppedFaceNode(Pawn pawn, PawnRenderNodeProperties props, PawnRenderTree tree, GraphicMeshSet faceMeshes)
            : base(pawn, props, tree) { this.faceMeshes = faceMeshes; }
        // The native base constructor calls this before our field is assigned.
        // AdaptNodes already populated the cache, so that call is read-only.
        public override GraphicMeshSet MeshSetFor(Pawn pawn)
            => faceMeshes ?? FaceMeshes.For(GraphicHelper.GetHeadMeshSet(pawn));
    }
}
