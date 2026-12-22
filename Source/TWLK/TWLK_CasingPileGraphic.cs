using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    public class Filth_TWLK_CasingPile : Filth
    {
        private const int CurrentGradeVersion = 2;
        private static readonly int[] LegacyRifleThresholds = { 1, 16, 48, 96, 160 };
        private static readonly int[] LegacyCannonThresholds = { 1, 8, 24, 48, 80 };
        // Match the baked density of grades 2-5. Grade 1 represents a few casings.
        private static readonly int[] RifleThresholds = { 1, 32, 64, 112, 176 };
        private static readonly int[] CannonThresholds = { 1, 16, 32, 56, 88 };
        private static readonly string[] GradeLabelKeys =
        {
            "TWLK_CasingPile_Grade1", "TWLK_CasingPile_Grade2", "TWLK_CasingPile_Grade3",
            "TWLK_CasingPile_Grade4", "TWLK_CasingPile_Grade5"
        };
        private static readonly ThingDef[] FadeDefs = new ThingDef[2];
        private int casingGradeVersion = CurrentGradeVersion;
        private int casingGradeProgress;
        // Six game hours per grade; legacy piles start their clock on load.
        public const int DecayTicksPerGrade = 15000;
        private int nextCasingDecayTick = -1;
        private Mote_TWLK_CasingTierFade transition;
        internal bool suppressMeshUpdate;

        public Filth_TWLK_CasingPile()
        {
            thickness = 0;
        }

        public bool Large => def.defName == "TWLK_Filth_30mmCasingPile";
        public int DesiredTier => TierFor(thickness, Large);
        public override string Label => GradeLabel;
        public override string LabelNoCount => GradeLabel;
        private string GradeLabel => GradeLabelKeys[Mathf.Clamp(thickness, 1, 5) - 1]
            .Translate(def.label).ToString();
        public int DisplayTier { get; private set; }
        public int VisualRevision { get; private set; }
        public bool FadeActive => transition != null && !transition.Destroyed;
        public int Variant => AppearanceSeed(thingIDNumber) & 3;
        public float VisualRotation => ((AppearanceSeed(thingIDNumber) >> 8) & 3) * 90f;

        internal static int AppearanceSeed(int id)
        {
            uint value = (uint)id * 2654435761u;
            value ^= value >> 16;
            value *= 0x7feb352du;
            value ^= value >> 15;
            return (int)(value & 0x7fffffff);
        }

        public static int TierFor(int grade, bool large) => Mathf.Clamp(grade, 0, 5);

        private static int LegacyGradeFor(int count, bool large)
        {
            int[] thresholds = large ? LegacyCannonThresholds : LegacyRifleThresholds;
            int tier = 0;
            while (tier < thresholds.Length && count >= thresholds[tier]) tier++;
            return tier;
        }

        public override void ThickenFilth() => AddDeposit();

        internal static int MaxDepositSamples(bool large) =>
            (large ? CannonThresholds : RifleThresholds)[4];

        private int SamplesForNextGrade => thickness >= 5 ? 0 :
            (Large ? CannonThresholds : RifleThresholds)[thickness] -
            (thickness > 0 ? (Large ? CannonThresholds : RifleThresholds)[thickness - 1] : 0);

        public void AddDeposit() => AddDeposit(1);

        public void AddDeposit(int samples)
        {
            if (Destroyed || samples <= 0) return;
            RefreshDecayClock();
            if (thickness >= 5) return;
            samples = Mathf.Min(samples, MaxDepositSamples(Large));
            bool previous = suppressMeshUpdate;
            suppressMeshUpdate = true;
            try
            {
                // Keep only bounded progress within a grade, never an unbounded total.
                while (samples > 0 && thickness < 5)
                {
                    int used = Mathf.Min(samples, SamplesForNextGrade - casingGradeProgress);
                    samples -= used;
                    casingGradeProgress += used;
                    if (casingGradeProgress < SamplesForNextGrade) break;
                    casingGradeProgress = 0;
                    base.ThickenFilth();
                }
            }
            finally
            {
                suppressMeshUpdate = previous;
            }
            StartTransition();
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            DisplayTier = DesiredTier;
            base.SpawnSetup(map, respawningAfterLoad);
            if (nextCasingDecayTick < 0)
                nextCasingDecayTick = (Find.TickManager?.TicksGame ?? 0) + DecayTicksPerGrade;
            map.GetComponent<TWLK_CasingDecayMapComponent>().Schedule(this, nextCasingDecayTick);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref casingGradeVersion, "casingGradeVersion", 0);
            Scribe_Values.Look(ref casingGradeProgress, "casingGradeProgress", 0);
            Scribe_Values.Look(ref nextCasingDecayTick, "TWLK_nextCasingDecayTick", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                // Version 1 already stores grades; only unversioned saves contain real counts.
                thickness = casingGradeVersion < 1
                    ? LegacyGradeFor(thickness, Large) : Mathf.Clamp(thickness, 0, 5);
                casingGradeProgress = casingGradeVersion < 2 || thickness >= 5
                    ? 0 : Mathf.Clamp(casingGradeProgress, 0, SamplesForNextGrade - 1);
                casingGradeVersion = CurrentGradeVersion;
                DisplayTier = DesiredTier;
            }
        }

        private void StartTransition()
        {
            int target = DesiredTier;
            if (!Spawned || Destroyed || target <= DisplayTier || FadeActive) return;
            int caliber = Large ? 1 : 0;
            ThingDef fadeDef = FadeDefs[caliber] ?? (FadeDefs[caliber] =
                DefDatabase<ThingDef>.GetNamedSilentFail(Large
                    ? "TWLK_Mote_30mmCasingTierFade" : "TWLK_Mote_RifleCasingTierFade"));
            if (fadeDef == null)
            {
                SetDisplayTier(target);
                return;
            }
            var fade = (Mote_TWLK_CasingTierFade)ThingMaker.MakeThing(fadeDef);
            fade.Owner = this;
            fade.FromTier = DisplayTier;
            fade.ToTier = target;
            fade.exactPosition = Position.ToVector3Shifted();
            fade.exactRotation = VisualRotation;
            fade.Scale = 1f;
            fade.yOffset = 0.0003f;
            transition = fade;
            GenSpawn.Spawn(fade, Position, Map);
        }

        internal void CompleteTransition(Mote_TWLK_CasingTierFade fade)
        {
            if (transition != fade) return;
            transition = null;
            if (!Destroyed && Spawned) SetDisplayTier(Mathf.Min(fade.ToTier, DesiredTier));
        }

        internal void ContinueTransition()
        {
            if (!Destroyed && Spawned) StartTransition();
        }

        private void CancelTransition()
        {
            var fade = transition;
            transition = null;
            if (fade != null)
            {
                fade.Owner = null;
                if (!fade.Destroyed && fade.Spawned) fade.Destroy(DestroyMode.Vanish);
            }
        }

        internal void NotifyCleaned()
        {
            casingGradeProgress = 0;
            if (Destroyed || !Spawned) return;
            int target = DesiredTier;
            if (FadeActive && transition.ToTier > target) CancelTransition();
            if (target < DisplayTier) SetDisplayTier(target);
            StartTransition();
        }

        private void RefreshDecayClock()
        {
            nextCasingDecayTick = (Find.TickManager?.TicksGame ?? 0) + DecayTicksPerGrade;
            if (Spawned) Map.GetComponent<TWLK_CasingDecayMapComponent>().Schedule(this, nextCasingDecayTick);
        }

        internal void DecayUntil(int now)
        {
            if (!Spawned || Destroyed) return;
            // At most five native cleaning steps, even after a long unloaded gap.
            for (int steps = 0; steps < 5 && !Destroyed && Spawned && now >= nextCasingDecayTick; steps++)
            {
                nextCasingDecayTick += DecayTicksPerGrade;
                if (thickness <= 0) Destroy(DestroyMode.Vanish);
                else ThinFilth();
            }
            if (!Destroyed && Spawned)
                Map.GetComponent<TWLK_CasingDecayMapComponent>().Schedule(this, nextCasingDecayTick);
        }

        private void SetDisplayTier(int tier)
        {
            if (DisplayTier == tier) return;
            DisplayTier = tier;
            VisualRevision++;
            if (Spawned && !Destroyed) Map.mapDrawer.MapMeshDirty(Position, MapMeshFlagDefOf.Things);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            Map?.GetComponent<TWLK_CasingDecayMapComponent>().Unschedule(this);
            CancelTransition();
            base.DeSpawn(mode);
        }

        public override void Notify_MyMapRemoved()
        {
            Map?.GetComponent<TWLK_CasingDecayMapComponent>().Unschedule(this);
            CancelTransition();
            base.Notify_MyMapRemoved();
        }
    }

    [HarmonyPatch(typeof(Filth), "UpdateMesh")]
    public static class TWLK_Patch_CasingPile_UpdateMesh
    {
        public static bool Prefix(Filth __instance) =>
            !(__instance is Filth_TWLK_CasingPile pile) || !pile.suppressMeshUpdate;
    }

    [HarmonyPatch(typeof(Filth), nameof(Filth.ThinFilth))]
    public static class TWLK_Patch_CasingPile_ThinFilth
    {
        public static void Prefix(Filth __instance, out bool __state)
        {
            __state = false;
            if (__instance is Filth_TWLK_CasingPile pile)
            {
                __state = pile.suppressMeshUpdate;
                pile.suppressMeshUpdate = true;
            }
        }

        public static void Postfix(Filth __instance, bool __state)
        {
            if (__instance is Filth_TWLK_CasingPile pile)
            {
                pile.suppressMeshUpdate = __state;
                pile.NotifyCleaned();
            }
        }

        public static void Finalizer(Filth __instance, bool __state)
        {
            if (__instance is Filth_TWLK_CasingPile pile) pile.suppressMeshUpdate = __state;
        }
    }

    public class Mote_TWLK_CasingTierFade : Mote
    {
        public Filth_TWLK_CasingPile Owner;
        public int FromTier;
        public int ToTier;

        protected override void TimeInterval(float deltaTime)
        {
            if (Owner == null || Owner.Destroyed || !Owner.Spawned || Owner.Map != Map)
            {
                Destroy(DestroyMode.Vanish);
                return;
            }
            if (AgeSecs >= def.mote.fadeInTime)
            {
                var owner = Owner;
                owner.CompleteTransition(this);
                Owner = null;
                Destroy(DestroyMode.Vanish);
                owner.ContinueTransition();
                return;
            }
            base.TimeInterval(deltaTime);
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            var owner = Owner;
            Owner = null;
            base.DeSpawn(mode);
            if (owner != null && !owner.Destroyed && owner.Spawned)
            {
                owner.CompleteTransition(this);
                owner.ContinueTransition();
            }
        }

        public override void Notify_MyMapRemoved()
        {
            Owner = null;
            base.Notify_MyMapRemoved();
        }
    }

    [StaticConstructorOnStartup]
    public class Graphic_TWLK_CasingPile : Graphic_Single
    {
        private static readonly Graphic_Single[,,,] Graphics = new Graphic_Single[2, 2, 5, 4];
        private static readonly Color32[] WhiteColors =
        {
            new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255),
            new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255)
        };

        internal static Graphic_Single TierGraphic(bool large, bool delta, int tier, int variant)
        {
            int caliber = large ? 1 : 0;
            int kind = delta ? 1 : 0;
            var graphic = Graphics[caliber, kind, tier - 1, variant];
            if (graphic == null)
            {
                string path = "Things/Filth/TWLK_CasingTiers/" + (large ? "30mm/" : "Rifle/")
                    + (delta ? "Delta" : "Tier") + tier + (char)('A' + variant);
                graphic = (Graphic_Single)GraphicDatabase.Get<Graphic_Single>(path, ShaderDatabase.Transparent,
                    Vector2.one, Color.white);
                Graphics[caliber, kind, tier - 1, variant] = graphic;
            }
            return graphic;
        }

        public override void Print(SectionLayer layer, Thing thing, float extraRotation)
        {
            if (!(thing is Filth filth)) return;
            bool large = thing.def.defName == "TWLK_Filth_30mmCasingPile";
            int seed = Filth_TWLK_CasingPile.AppearanceSeed(thing.thingIDNumber);
            int tier = thing is Filth_TWLK_CasingPile pile ? pile.DisplayTier
                : Filth_TWLK_CasingPile.TierFor(filth.thickness, large);
            if (tier <= 0) return;
            Material material = TierGraphic(large, false, tier, seed & 3).MatSingle;
            TryGetTextureAtlasReplacementInfo(material, thing.def.category.ToAtlasGroup(),
                false, true, out material, out Vector2[] uvs, out Color32 vertexColor);
            Color32[] colors = vertexColor.r == 255 && vertexColor.g == 255 &&
                vertexColor.b == 255 && vertexColor.a == 255 ? WhiteColors
                : new[] { vertexColor, vertexColor, vertexColor, vertexColor };
            Vector3 center = thing.Position.ToVector3Shifted();
            center.y = thing.def.altitudeLayer.AltitudeFor();
            Printer_Plane.PrintPlane(layer, center, Vector2.one, material,
                ((seed >> 8) & 3) * 90f + extraRotation, false, uvs, colors);
        }
    }

    public class Graphic_TWLK_CasingTierFade : Graphic_Mote
    {
        public override void DrawWorker(Vector3 loc, Rot4 rot, ThingDef thingDef, Thing thing,
            float extraRotation)
        {
            if (!(thing is Mote_TWLK_CasingTierFade fade) || fade.Owner == null) return;
            for (int tier = fade.FromTier + 1; tier <= fade.ToTier; tier++)
            {
                Material material = Graphic_TWLK_CasingPile.TierGraphic(fade.Owner.Large,
                    true, tier, fade.Owner.Variant).MatSingle;
                DrawMote(data, material, Color.white, loc, rot, thingDef, thing, 0);
            }
        }
    }
}
