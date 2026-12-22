using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace TWLK
{
    public class Projectile_TWLK_HEVT : Projectile_Explosive
    {
        private const float ArmingDistance = 4f;
        private const float InterceptRadius = 5f;
        // 高速对穿时每 Tick 多采样，降低漏检。
        private const int SubSamples = 3;

        private Vector3 launchPosition;
        private Vector3 lastExactPos;
        private bool armed;
        private bool hasLastPos;
        private bool damageCaptured;
        private int capturedDamage;
        private float capturedArmorPenetration;

        public override int DamageAmount => damageCaptured ? capturedDamage : base.DamageAmount;
        public override float ArmorPenetration => damageCaptured ? capturedArmorPenetration : base.ArmorPenetration;

        private void CaptureDamage()
        {
            capturedDamage = base.DamageAmount;
            capturedArmorPenetration = base.ArmorPenetration;
            damageCaptured = true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref launchPosition, "twlkHevtLaunchPos");
            Scribe_Values.Look(ref lastExactPos, "twlkHevtLastPos");
            Scribe_Values.Look(ref armed, "twlkHevtArmed");
            Scribe_Values.Look(ref hasLastPos, "twlkHevtHasLast");
            Scribe_Values.Look(ref damageCaptured, "TWLK_hevtDamageCaptured", false);
            Scribe_Values.Look(ref capturedDamage, "TWLK_hevtDamage", 0);
            Scribe_Values.Look(ref capturedArmorPenetration, "TWLK_hevtAP", 0f);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && !damageCaptured) CaptureDamage();
        }

        protected override void Tick()
        {
            base.Tick();
            if (Destroyed || Map == null)
            {
                return;
            }

            Vector3 now = ExactPosition;
            now.y = 0f;
            if (!armed)
            {
                Vector3 delta = now - launchPosition;
                delta.y = 0f;
                if (delta.sqrMagnitude < ArmingDistance * ArmingDistance)
                {
                    lastExactPos = now;
                    hasLastPos = true;
                    return;
                }

                armed = true;
            }

            // 单次遍历同时评估全部段采样点（尾部点扫与 t=1.0 采样是同点同
            // 半径的重复查询，已并入）。
            Projectile threat = FindThreatAlongSegment(hasLastPos ? lastExactPos : now, now);
            if (threat != null)
            {
                InterceptThreat(threat);
                return;
            }

            lastExactPos = now;
            hasLastPos = true;
        }

        // 一次遍历同时评估全部段采样点：类型/友伤/重弹判定每枚弹只做一次，
        // 替代原来"每个采样点各自全表扫一遍"的 SubSamples 次遍历。取舍语义
        // 与逐采样扫描一致：按采样顺序取第一个有威胁的采样点、采样点内取最近。
        private Projectile FindThreatAlongSegment(Vector3 from, Vector3 to)
        {
            from.y = 0f;
            to.y = 0f;
            float step = 1f / SubSamples;
            Vector3 sample1 = Vector3.Lerp(from, to, step);
            Vector3 sample2 = Vector3.Lerp(from, to, 2f * step);
            Vector3 sample3 = to;
            float radiusSq = InterceptRadius * InterceptRadius;
            Projectile best1 = null, best2 = null, best3 = null;
            float dist1 = float.MaxValue, dist2 = float.MaxValue, dist3 = float.MaxValue;

            List<Thing> projectiles = Map.listerThings.ThingsInGroup(
                ThingRequestGroup.Projectile);
            for (int i = 0; i < projectiles.Count; i++)
            {
                Thing thing = projectiles[i];
                // 类型早退：空爆破片/友方 HEVT 不进入重弹判定。
                if (thing is Projectile_TWLK_HEVTFragment ||
                    thing is Projectile_TWLK_HEVT)
                {
                    continue;
                }

                Projectile other = thing as Projectile;
                if (other == null || other == this || other.Destroyed)
                {
                    continue;
                }

                if (!TWLK_AntiAirUtility.IsHostileProjectileTo(other, Launcher))
                {
                    continue;
                }

                if (!TWLK_AntiAirUtility.IsHeavyProjectile(other))
                {
                    continue;
                }

                Vector3 otherPos = other.ExactPosition;
                otherPos.y = 0f;

                Vector3 delta = otherPos - sample1;
                delta.y = 0f;
                float sqr = delta.sqrMagnitude;
                if (sqr <= radiusSq && sqr < dist1)
                {
                    dist1 = sqr;
                    best1 = other;
                }

                delta = otherPos - sample2;
                delta.y = 0f;
                sqr = delta.sqrMagnitude;
                if (sqr <= radiusSq && sqr < dist2)
                {
                    dist2 = sqr;
                    best2 = other;
                }

                delta = otherPos - sample3;
                delta.y = 0f;
                sqr = delta.sqrMagnitude;
                if (sqr <= radiusSq && sqr < dist3)
                {
                    dist3 = sqr;
                    best3 = other;
                }
            }

            if (best1 != null) return best1;
            if (best2 != null) return best2;
            return best3;
        }

        private void InterceptThreat(Projectile threat)
        {
            if (threat != null && !threat.Destroyed)
            {
                threat.Destroy(DestroyMode.Vanish);
            }

            // 拦截：只出破片，主弹不对地造成爆炸伤害（避免直接轰进火炮阵地）。
            DetonateAirburstFragmentsOnly();
        }

        public override void Launch(
            Thing launcher,
            Vector3 origin,
            LocalTargetInfo usedTarget,
            LocalTargetInfo intendedTarget,
            ProjectileHitFlags hitFlags,
            bool preventFriendlyFire = false,
            Thing equipment = null,
            ThingDef targetCoverDef = null)
        {
            launchPosition = origin;
            base.Launch(launcher, origin, usedTarget, intendedTarget, hitFlags,
                preventFriendlyFire, equipment, targetCoverDef);
            CaptureDamage();
        }

        // 对地命中：主弹爆炸 + 破片。
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Map map = Map;
            Vector3 exact = ExactPosition;
            IntVec3 cell = exact.ToIntVec3();
            if (map != null)
            {
                if (!cell.InBounds(map))
                {
                    cell = Position;
                    exact = cell.ToVector3Shifted();
                }

                SpawnFragments(map, cell, exact, Launcher);
            }

            TWLK_DirectImpact.Apply(this, hitThing, blockedByShield);
            base.Impact(hitThing, blockedByShield);
        }

        /// <summary>
        /// 空中拦截起爆：完整爆炸视听 + 破片；主弹伤害为 0，不轰地面目标。
        /// 未拦截落地仍走 Impact → 正常爆炸伤害。
        /// </summary>
        private void DetonateAirburstFragmentsOnly()
        {
            Map map = Map;
            if (map == null)
            {
                Destroy(DestroyMode.Vanish);
                return;
            }

            // 飞行中 Position 常是预定落点，近炸必须以 ExactPosition 为准。
            Vector3 exact = ExactPosition;
            IntVec3 cell = exact.ToIntVec3();
            if (!cell.InBounds(map))
            {
                cell = Position;
                exact = cell.ToVector3Shifted();
            }

            Thing launcher = Launcher;
            SpawnFragments(map, cell, exact, launcher);

            // 用原版爆炸流程出特效/音效/烟雾，但 damAmount=0 不对地造成主弹伤害。
            float radius = def.projectile.explosionRadius > 0.01f
                ? def.projectile.explosionRadius
                : 2.2f;
            GenExplosion.DoExplosion(
                cell,
                map,
                radius,
                def.projectile.damageDef ?? DamageDefOf.Bomb,
                launcher,
                damAmount: 0,
                armorPenetration: 0f,
                explosionSound: def.projectile.soundExplode);

            if (!Destroyed)
            {
                Destroy(DestroyMode.Vanish);
            }
        }

        private static ThingDef cachedFragmentDef;

        private void SpawnFragments(Map map, IntVec3 cell, Vector3 exact, Thing launcher)
        {
            if (cachedFragmentDef == null)
            {
                cachedFragmentDef = DefDatabase<ThingDef>.GetNamedSilentFail(
                    "TWLK_Bullet_30mm_HEVTFragment");
            }

            ThingDef fragmentDef = cachedFragmentDef;
            if (fragmentDef == null)
            {
                return;
            }

            // 从空爆中心发散；短程破片，略降数量减轻密集齐射时的投射物列表压力。
            const int fragCount = 20;
            const float twoPi = Mathf.PI * 2f;
            Vector3 origin = exact;
            origin.y = AltitudeLayer.Projectile.AltitudeFor();
            Thing launchThing = launcher ?? this;

            // 生成期间禁止机炮枪口偏移改写 origin。
            bool prevSuppress = TWLK_Patch_Autocannon_ProjectileLaunch.SuppressMuzzleOffset;
            TWLK_Patch_Autocannon_ProjectileLaunch.SuppressMuzzleOffset = true;
            try
            {
                for (int i = 0; i < fragCount; i++)
                {
                    float angleRad = twoPi * (i / (float)fragCount) + Rand.Range(-0.04f, 0.04f);
                    float dist = Rand.Range(1.2f, 3.2f);
                    float ox = Mathf.Sin(angleRad) * dist;
                    float oz = Mathf.Cos(angleRad) * dist;
                    IntVec3 fragTarget = new IntVec3(
                        Mathf.RoundToInt(exact.x + ox),
                        0,
                        Mathf.RoundToInt(exact.z + oz));
                    if (!fragTarget.InBounds(map) || fragTarget == cell)
                    {
                        int rx = Rand.RangeInclusive(-2, 2);
                        int rz = Rand.RangeInclusive(-2, 2);
                        if (rx == 0 && rz == 0)
                        {
                            rx = 1;
                        }

                        fragTarget = cell + new IntVec3(rx, 0, rz);
                        if (!fragTarget.InBounds(map) || fragTarget == cell)
                        {
                            continue;
                        }
                    }

                    Projectile fragment = ThingMaker.MakeThing(fragmentDef) as Projectile;
                    if (fragment == null)
                    {
                        continue;
                    }

                    // 优先锁格内可受伤目标，避免打空地无伤害。
                    LocalTargetInfo aim = PickFragmentTarget(map, fragTarget);
                    GenSpawn.Spawn(fragment, cell, map);
                    fragment.Launch(
                        launchThing,
                        origin,
                        aim,
                        aim,
                        ProjectileHitFlags.All,
                        preventFriendlyFire: false,
                        equipment: null,
                        targetCoverDef: null);
                }
            }
            finally
            {
                TWLK_Patch_Autocannon_ProjectileLaunch.SuppressMuzzleOffset = prevSuppress;
            }
        }

        private static LocalTargetInfo PickFragmentTarget(Map map, IntVec3 cell)
        {
            List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
            Thing best = null;
            for (int i = 0; i < things.Count; i++)
            {
                Thing t = things[i];
                if (t == null || t.Destroyed || !t.def.destroyable)
                {
                    continue;
                }

                if (t is Pawn || t.def.category == ThingCategory.Building)
                {
                    if (best == null || t is Pawn)
                    {
                        best = t;
                        if (t is Pawn)
                        {
                            break;
                        }
                    }
                }
            }

            return best != null ? new LocalTargetInfo(best) : new LocalTargetInfo(cell);
        }
    }

    /// <summary>
    /// HEVT 破片：从爆心短程飞出；落地时若预定目标未命中，补打落点格内单位。
    /// </summary>
    public class Projectile_TWLK_HEVTFragment : Bullet
    {
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            if (hitThing == null && Map != null)
            {
                IntVec3 cell = Position;
                if (cell.InBounds(Map))
                {
                    List<Thing> things = Map.thingGrid.ThingsListAtFast(cell);
                    for (int i = 0; i < things.Count; i++)
                    {
                        Thing t = things[i];
                        if (t == null || t.Destroyed || t == this)
                        {
                            continue;
                        }

                        if (t is Pawn || t.def.category == ThingCategory.Building)
                        {
                            hitThing = t;
                            if (t is Pawn)
                            {
                                break;
                            }
                        }
                    }
                }
            }

            base.Impact(hitThing, blockedByShield);
        }
    }

    public static class TWLK_AntiAirUtility
    {
        private static readonly Dictionary<ThingDef, bool> HeavyByDef =
            new Dictionary<ThingDef, bool>();

        public static bool IsHostileProjectileTo(Projectile projectile, Thing defender)
        {
            Thing launcher = projectile?.Launcher;
            if (projectile == null || projectile.Destroyed || launcher == null || defender == null)
            {
                return false;
            }

            // Keep same-faction protection, but two factionless Things are not
            // automatically allies. Native hostility also handles hostile pawns
            // without a faction; different allied/neutral factions stay safe.
            if (launcher.Faction != null && launcher.Faction == defender.Faction)
            {
                return false;
            }

            return launcher.HostileTo(defender);
        }

        public static bool IsHeavyProjectile(Projectile projectile)
        {
            if (projectile == null || projectile.Destroyed)
            {
                return false;
            }

            // 自用破片/HEVT 主弹不参与“敌方重弹”判定，避免扫到空爆云。
            if (projectile is Projectile_TWLK_HEVTFragment ||
                projectile is Projectile_TWLK_HEVT)
            {
                return false;
            }

            ThingDef def = projectile.def;
            if (def?.projectile == null)
            {
                return false;
            }

            if (HeavyByDef.TryGetValue(def, out bool cached))
            {
                return cached;
            }

            bool heavy = ClassifyHeavyDef(def);
            HeavyByDef[def] = heavy;
            return heavy;
        }

        private static bool ClassifyHeavyDef(ThingDef def)
        {
            string defName = def.defName ?? string.Empty;
            if (defName.IndexOf("Fragment", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                defName.IndexOf("Shard", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                defName.IndexOf("Pellet", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }

            if (defName.IndexOf("Mortar", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                defName.IndexOf("Shell", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                defName.IndexOf("Rocket", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                defName.IndexOf("Grenade", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                defName.IndexOf("30mm", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                defName.IndexOf("Missile", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                defName.IndexOf("Cannon", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            // 只读 Def 字段，绝不调用 GetDamageAmount / DamageAmount（会刷红字）。
            int baseDamage = DamageAmountBaseField(def.projectile);
            if (baseDamage < 0)
            {
                DamageDef dmg = def.projectile.damageDef;
                baseDamage = dmg != null ? dmg.defaultDamage : -1;
            }

            return baseDamage >= 35;
        }

        private static readonly AccessTools.FieldRef<ProjectileProperties, int>
            DamageAmountBaseRef =
                AccessTools.FieldRefAccess<ProjectileProperties, int>("damageAmountBase");

        private static int DamageAmountBaseField(ProjectileProperties props)
        {
            if (props == null || DamageAmountBaseRef == null)
            {
                return -1;
            }

            try
            {
                return DamageAmountBaseRef(props);
            }
            catch
            {
                return -1;
            }
        }
    }

    // 1.6 中 CheckForFreeIntercept* 非虚方法；HEVT 飞行途中禁止撞墙/山。
    [HarmonyPatch(typeof(Projectile), "CheckForFreeInterceptBetween")]
    public static class TWLK_Patch_HEVT_NoTerrainInterceptBetween
    {
        public static bool Prefix(Projectile __instance, ref bool __result)
        {
            if (__instance is Projectile_TWLK_HEVT)
            {
                __result = false;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(Projectile), "CheckForFreeIntercept")]
    public static class TWLK_Patch_HEVT_NoTerrainIntercept
    {
        public static bool Prefix(Projectile __instance, ref bool __result)
        {
            if (__instance is Projectile_TWLK_HEVT)
            {
                __result = false;
                return false;
            }

            return true;
        }
    }
}
