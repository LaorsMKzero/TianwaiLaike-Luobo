using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TWLK
{
    // A research-gated, non-physical ammunition mode. Weapons choose which Defs they support.
    public class TWLK_AmmoDef : Def
    {
        public ResearchProjectDef unlockResearch;
        public bool reservedForFuture;
        public string iconPath;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors()) yield return e;
            if (!string.IsNullOrEmpty(iconPath) && !TWLK_ContentAssets.IsContentPath(iconPath))
                yield return "Ammo icon requires a relative content path.";
        }

        public bool IsUnlocked => !reservedForFuture && (unlockResearch == null || unlockResearch.IsFinished);

        public Texture2D Icon => !iconPath.NullOrEmpty()
            ? ContentFinder<Texture2D>.Get(iconPath, false) ?? TexCommand.DesirePower
            : TexCommand.DesirePower;
    }

    // Maps an ammunition type to its actual projectile for one caliber tier.
    public class TWLK_AmmoCaliberEntry
    {
        public TWLK_AmmoDef ammo;
        public ThingDef projectile;
    }

    public class TWLK_AmmoCaliberDef : Def
    {
        public List<TWLK_AmmoCaliberEntry> entries;
        // Reserved tiers remain addressable for future content and old saves;
        // active calibers must still provide valid projectile mappings.
        public bool reservedForFuture;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string e in base.ConfigErrors()) yield return e;
            if (entries == null || entries.Count == 0)
            {
                if (!reservedForFuture) yield return "Ammo caliber has no mappings.";
                yield break;
            }
            var seen = new HashSet<TWLK_AmmoDef>();
            foreach (var entry in entries)
            {
                if (entry?.ammo == null) yield return "Null ammo reference in caliber mapping.";
                else if (!seen.Add(entry.ammo)) yield return "Duplicate ammo mapping: " + entry.ammo.defName;
                if (!TWLK_AmmoValidation.IsProjectile(entry?.projectile)) yield return "Mapping requires a projectile ThingDef: " + entry?.ammo?.defName;
            }
        }

        public ThingDef ProjectileFor(TWLK_AmmoDef ammo)
        {
            // 索敌/tick 路径每次调用都到这里：entries 是 Def 数据、运行期不变，
            // 用 for 循环替代 Find 的闭包+委托分配。
            List<TWLK_AmmoCaliberEntry> list = entries;
            if (list == null || ammo == null)
            {
                return null;
            }

            ThingDef result = null;
            for (int i = 0; i < list.Count; i++)
            {
                TWLK_AmmoCaliberEntry entry = list[i];
                if (entry != null && entry.ammo == ammo)
                {
                    if (result != null || !TWLK_AmmoValidation.IsProjectile(entry.projectile)) return null;
                    result = entry.projectile;
                }
            }

            return result;
        }
    }

    // Shared contract for any Tiantu weapon that selects research-gated ammunition.
    // Implementing this gives the weapon the standard left-click cycle and right-click picker.
    public interface ITWLK_ReloadingAmmoWeapon
    {
        int AmmoCount { get; }
        int MagazineCapacity { get; }
        bool IsReloading { get; }
        TWLK_AmmoDef CurrentAmmo { get; }
        IEnumerable<TWLK_AmmoDef> AvailableAmmo { get; }
        bool TrySelectAmmo(TWLK_AmmoDef ammo);
        ThingDef ProjectileForAmmo(TWLK_AmmoDef ammo);
    }

    // Runtime hooks shared by every equipped modular weapon. New weapons implement
    // these contracts instead of adding another set of global Harmony patches.
    public interface ITWLK_EquippedWeaponTick
    {
        void NotifyEquippedTick(Pawn wearer);
    }

    public interface ITWLK_ModularWeaponStats
    {
        float RangeOffset { get; }
        // 有瞄准过程的档位可受瞄具和弹匣影响；压制档保持固定暖机。
        float WarmupFactor { get; }
        // 枪管、枪口和握把调整冷却；弹匣不改变射击间隔。
        float CooldownFactor { get; }
        // 兼容旧调用；距离精度优先走 ITWLK_DistanceAccuracy。
        float AccuracyFactor { get; }
    }

    // 按距离（格）返回命中倍率；近/中/远由实现方插值。
    public interface ITWLK_DistanceAccuracy
    {
        float AccuracyAtDistance(float cells);
    }

    public interface ITWLK_ArmorPenetrationModifier
    {
        float ArmorPenetrationFactor { get; }
    }

    public interface ITWLK_WeaponCooldownModifier
    {
        float CooldownFactorFor(Verb ownerVerb);
    }

    public interface ITWLK_ShotAmmoConsumer
    {
        bool HasAmmo { get; }
        void NotifySuccessfulShot();
    }

    public interface ITWLK_ProjectileProvider
    {
        ThingDef CurrentProjectile { get; }
    }

    public interface ITWLK_DynamicWeaponGraphic
    {
        Graphic DynamicGraphic { get; }
    }

    public interface ITWLK_FireModeWeapon
    {
        bool IsWeaponVerb(Verb verb);
        bool IsActiveVerb(Verb verb);
    }

    public interface ITWLK_TargetPriorityWeapon
    {
        bool PrioritizeThreat { get; }
        bool UsesTargetPriority(Verb currentVerb);
    }

    public interface ITWLK_ProjectileLaunchModifier
    {
        void AdjustLaunchOrigin(
            Projectile projectile,
            Thing launcher,
            ref Vector3 origin,
            LocalTargetInfo usedTarget,
            LocalTargetInfo intendedTarget);

        float ProjectileSpeedFactor { get; }
    }

    public interface ITWLK_WeaponPresentation
    {
        Vector3 EquipmentDrawOffset { get; }
        Vector3 AimPieOffset(Thing shooter);
        IEnumerable<Gizmo> EquippedGizmos { get; }
    }

    public static class TWLK_ModularWeaponGraphicContext
    {
        [ThreadStatic]
        public static bool DrawingEquipment;

        public static Vector2 GroundDrawSizeFor(ThingDef def)
        {
            float size;
            switch (def?.defName)
            {
                case "TWLK_Gun_BattleRifle":
                    size = 1.28f;
                    break;
                case "TWLK_Gun_A55_Subsonic":
                    size = 0.90f;
                    break;
                case "TWLK_Gun_AK55_Sniper":
                    size = 1.31f;
                    break;
                case "TWLK_Gun_9P47_CombatMG":
                    size = 1.29f;
                    break;
                default:
                    return def?.graphicData?.drawSize ?? Vector2.one;
            }

            return new Vector2(size, size);
        }
    }

    public static class TWLK_ModularWeaponUtility
    {
        private sealed class GraphicSupport { internal bool Enabled; }
        private static readonly ConditionalWeakTable<ThingDef, GraphicSupport> GraphicSupports = new ConditionalWeakTable<ThingDef, GraphicSupport>();
        public static bool SupportsDynamicGraphic(ThingDef def) => def != null && def.IsWeapon &&
            GraphicSupports.GetValue(def, d => new GraphicSupport { Enabled = TWLK_WeaponUiIcons.Supports(d) ||
                d.comps?.Any(p => p?.compClass != null && typeof(ITWLK_DynamicWeaponGraphic).IsAssignableFrom(p.compClass)) == true }).Enabled;
        // Rendering and verb queries ask for the same small set of interfaces many
        // times per frame. Keep the first component lookup with the weapon instance;
        // the component list is fixed when a ThingWithComps is created.
        private sealed class InterfaceCache
        {
            private List<ThingComp> components;
            private int componentCount = -1;
            private ITWLK_DistanceAccuracy distanceAccuracy;
            private ITWLK_DynamicWeaponGraphic dynamicGraphic;
            private ITWLK_EquippedWeaponTick equippedWeaponTick;
            private ITWLK_FireModeWeapon fireModeWeapon;
            private ITWLK_ModularWeaponStats modularWeaponStats;
            private ITWLK_ProjectileLaunchModifier projectileLaunchModifier;
            private ITWLK_WeaponCooldownModifier weaponCooldownModifier;
            private ITWLK_WeaponPresentation weaponPresentation;
            private ITWLK_TargetPriorityWeapon targetPriorityWeapon;
            private ITWLK_ArmorPenetrationModifier armorPenetrationModifier;
            private ITWLK_ProjectileProvider projectileProvider;
            private ITWLK_ShotAmmoConsumer shotAmmoConsumer;

            internal InterfaceCache(ThingWithComps weapon)
            {
                Refresh(weapon?.AllComps);
            }

            private void Refresh(List<ThingComp> current)
            {
                components = current;
                componentCount = current?.Count ?? -1;
                distanceAccuracy = null;
                dynamicGraphic = null;
                equippedWeaponTick = null;
                fireModeWeapon = null;
                modularWeaponStats = null;
                projectileLaunchModifier = null;
                weaponCooldownModifier = null;
                weaponPresentation = null;
                targetPriorityWeapon = null;
                armorPenetrationModifier = null;
                projectileProvider = null;
                shotAmmoConsumer = null;

                if (current == null)
                {
                    return;
                }

                for (int i = 0; i < current.Count; i++)
                {
                    ThingComp comp = current[i];
                    if (comp == null)
                    {
                        continue;
                    }

                    if (distanceAccuracy == null) distanceAccuracy = comp as ITWLK_DistanceAccuracy;
                    if (dynamicGraphic == null) dynamicGraphic = comp as ITWLK_DynamicWeaponGraphic;
                    if (equippedWeaponTick == null) equippedWeaponTick = comp as ITWLK_EquippedWeaponTick;
                    if (fireModeWeapon == null) fireModeWeapon = comp as ITWLK_FireModeWeapon;
                    if (modularWeaponStats == null) modularWeaponStats = comp as ITWLK_ModularWeaponStats;
                    if (projectileLaunchModifier == null) projectileLaunchModifier = comp as ITWLK_ProjectileLaunchModifier;
                    if (weaponCooldownModifier == null) weaponCooldownModifier = comp as ITWLK_WeaponCooldownModifier;
                    if (weaponPresentation == null) weaponPresentation = comp as ITWLK_WeaponPresentation;
                    if (targetPriorityWeapon == null) targetPriorityWeapon = comp as ITWLK_TargetPriorityWeapon;
                    if (armorPenetrationModifier == null) armorPenetrationModifier = comp as ITWLK_ArmorPenetrationModifier;
                    if (projectileProvider == null) projectileProvider = comp as ITWLK_ProjectileProvider;
                    if (shotAmmoConsumer == null) shotAmmoConsumer = comp as ITWLK_ShotAmmoConsumer;
                }
                TWLK_WeaponEffects.ReportOwnerConflicts(current);
            }

            internal T Get<T>(ThingWithComps weapon) where T : class
            {
                List<ThingComp> current = weapon?.AllComps;
                if (!ReferenceEquals(components, current) || componentCount != (current?.Count ?? -1))
                {
                    Refresh(current);
                }

                object result = null;
                if (typeof(T) == typeof(ITWLK_DistanceAccuracy)) result = distanceAccuracy;
                else if (typeof(T) == typeof(ITWLK_DynamicWeaponGraphic)) result = dynamicGraphic;
                else if (typeof(T) == typeof(ITWLK_EquippedWeaponTick)) result = equippedWeaponTick;
                else if (typeof(T) == typeof(ITWLK_FireModeWeapon)) result = fireModeWeapon;
                else if (typeof(T) == typeof(ITWLK_ModularWeaponStats)) result = modularWeaponStats;
                else if (typeof(T) == typeof(ITWLK_ProjectileLaunchModifier)) result = projectileLaunchModifier;
                else if (typeof(T) == typeof(ITWLK_WeaponCooldownModifier)) result = weaponCooldownModifier;
                else if (typeof(T) == typeof(ITWLK_WeaponPresentation)) result = weaponPresentation;
                else if (typeof(T) == typeof(ITWLK_TargetPriorityWeapon)) result = targetPriorityWeapon;
                else if (typeof(T) == typeof(ITWLK_ArmorPenetrationModifier)) result = armorPenetrationModifier;
                else if (typeof(T) == typeof(ITWLK_ProjectileProvider)) result = projectileProvider;
                else if (typeof(T) == typeof(ITWLK_ShotAmmoConsumer)) result = shotAmmoConsumer;

                if (result != null ||
                    typeof(T) == typeof(ITWLK_DistanceAccuracy) ||
                    typeof(T) == typeof(ITWLK_DynamicWeaponGraphic) ||
                    typeof(T) == typeof(ITWLK_EquippedWeaponTick) ||
                    typeof(T) == typeof(ITWLK_FireModeWeapon) ||
                    typeof(T) == typeof(ITWLK_ModularWeaponStats) ||
                    typeof(T) == typeof(ITWLK_ProjectileLaunchModifier) ||
                    typeof(T) == typeof(ITWLK_WeaponCooldownModifier) ||
                    typeof(T) == typeof(ITWLK_WeaponPresentation) ||
                    typeof(T) == typeof(ITWLK_TargetPriorityWeapon) ||
                    typeof(T) == typeof(ITWLK_ArmorPenetrationModifier) ||
                    typeof(T) == typeof(ITWLK_ProjectileProvider) ||
                    typeof(T) == typeof(ITWLK_ShotAmmoConsumer))
                {
                    return result as T;
                }

                // Preserve the old helper's behavior for a future interface added
                // outside this file, while still avoiding ThingWithComps.AllComps.
                if (components == null)
                {
                    return null;
                }

                for (int i = 0; i < components.Count; i++)
                {
                    if (components[i] is T fallback)
                    {
                        return fallback;
                    }
                }

                return null;
            }
        }

        private static readonly ConditionalWeakTable<ThingWithComps, InterfaceCache> InterfaceCaches =
            new ConditionalWeakTable<ThingWithComps, InterfaceCache>();

        private static InterfaceCache CreateInterfaceCache(ThingWithComps weapon)
        {
            return new InterfaceCache(weapon);
        }

        public static T InterfaceFor<T>(ThingWithComps weapon) where T : class
        {
            if (weapon == null)
            {
                return null;
            }

            return InterfaceCaches.GetValue(weapon, CreateInterfaceCache).Get<T>(weapon);
        }
    }

    public enum TWLK_CasingCaliber : byte
    {
        Small,
        Large
    }

    public static class TWLK_CasingUtility
    {
        private static ThingDef smallCasingDef;
        private static ThingDef largeCasingDef;
        // 2026-10-16: only actual stopped-mote positions create piles. Flight
        // retirement/destruction never invents a landing. Each mote contributes
        // once, independently of later shooter movement; piles batch per cell
        // and caliber, after 30 seconds on the ground. Overflow budgets cannot
        // bypass that residence, and newly ejected casings are never skipped.
        // OverflowCount 和 HardCount 分别控制弹壳溢出阈值和数量上限。
        internal const int OverflowCount = 192;
        internal const int HardCount = 384;
        // 单次抛壳最多顶掉几枚（积压大时一次多顶几枚，把数量拉回来）。
        private const int DisplaceBudgetPerThrow = 8;
        private const int DisplaceBudgetPerSweep = 24;
        // The 30-second timer starts when the casing stops moving.
        internal const int GroundResidenceTicks = 30 * 60;
        private static readonly Dictionary<MoteThrown, int> landedTicks =
            new Dictionary<MoteThrown, int>();
        private static int alive;
        private static readonly HashSet<MoteThrown> tracked = new HashSet<MoteThrown>();
        private static readonly HashSet<MoteThrown> retired = new HashSet<MoteThrown>();

        internal static void ClearSessionCaches()
        {
            landedTicks.Clear();
            live.Clear();
            fading.Clear();
            pendingDecals.Clear();
            tracked.Clear();
            retired.Clear();
            alive = 0;
            dbgSpawnAttempts = dbgThickened = dbgFreshSpawned = dbgDefNull = 0;
        }

        private static bool ValidMap(Map map) => map != null && Find.Maps.Contains(map);
        private static bool ValidMote(MoteThrown mote) =>
            mote != null && !mote.Destroyed && mote.Spawned && ValidMap(mote.Map);
        // Ejection order is only an overflow ordering, never a residence deadline.
        private static readonly Queue<(MoteThrown mote, TWLK_CasingCaliber caliber)>
            live = new Queue<(MoteThrown, TWLK_CasingCaliber)>();
        // 淡出到期的移除表。原版 EndOfLife 只认 def 里的 solidTime，不认 override
        // （2026-09-24 实测：Alpha 按时淡到 0，但弹壳不会自行销毁），所以淡出结束后
        // 必须由这里移除；否则会留一批透明弹壳继续占绘制与计数。到期时间随入队递增，
        // 只需从队首顺序处理。
        private static readonly Queue<(MoteThrown mote, int dueTick)> fading =
            new Queue<(MoteThrown, int)>();

        private static readonly ThingDef[] decalDefs = new ThingDef[2];
        internal static ThingDef SmallDef => smallCasingDef ?? (smallCasingDef =
            DefDatabase<ThingDef>.GetNamedSilentFail("TWLK_Mote_RifleCasing"));
        internal static ThingDef LargeDef => largeCasingDef ?? (largeCasingDef =
            DefDatabase<ThingDef>.GetNamedSilentFail("TWLK_Mote_30mmCasing"));

        private static TWLK_CasingCaliber CaliberOf(MoteThrown mote)
            => ReferenceEquals(mote.def, largeCasingDef) ? TWLK_CasingCaliber.Large : TWLK_CasingCaliber.Small;

        // Each caliber uses one persistent pile definition; thickness is a bounded 1-5 grade.
        private static ThingDef DecalDef(TWLK_CasingCaliber caliber)
        {
            int c = (int)caliber;
            return decalDefs[c] ?? (decalDefs[c] =
                DefDatabase<ThingDef>.GetNamedSilentFail(c == 0 ? "TWLK_Filth_RifleCasingPile" : "TWLK_Filth_30mmCasingPile"));
        }

        internal static bool IsCasing(Thing thing)
        {
            if (!(thing is Mote)) return false;
            ThingDef def = thing.def;
            return !ReferenceEquals(def, null) && (ReferenceEquals(def, smallCasingDef) || ReferenceEquals(def, largeCasingDef));
        }

        internal static void NotifyCasingDestroyed(Thing thing)
        {
            if (!(thing is MoteThrown mote) || !tracked.Contains(mote)) return;
            // External destruction/map removal must not fabricate an early pile.
            landedTicks.Remove(mote);
            tracked.Remove(mote);
            retired.Remove(mote);
            if (alive > 0) alive--;
        }

        // Destroy 不覆盖的移除路径（地图卸载等）会让计数只涨不跌。定期重算兜底。
        internal static void Recount()
        {
            int count = 0;
            var maps = Find.Maps;
            for (int i = 0; i < maps.Count; i++)
            {
                var things = maps[i]?.dynamicDrawManager?.DrawThings;
                if (things == null) continue;
                foreach (Thing thing in things)
                    if (IsCasing(thing)) count++;
            }
            alive = count;
            tracked.RemoveWhere(mote =>
            {
                if (ValidMote(mote)) return false;
                landedTicks.Remove(mote);
                return true;
            });
            retired.RemoveWhere(mote => !tracked.Contains(mote));
            // 计数重算时同步收紧队列，避免长期游戏里积累大量已销毁引用。
            while (live.Count > 0 && !ValidMote(live.Peek().mote)) live.Dequeue();
        }

        // GameComponent submits retired casings in one batch every 60 ticks.
        internal static void CasingTick()
        {
            var landed = new List<MoteThrown>();
            // Only mature stopped casings can create a persistent pile. This
            // active-mote pass runs once per second, never scans map cells.
            foreach (MoteThrown mote in tracked)
                if (!retired.Contains(mote) && CanDeposit(mote))
                {
                    EnqueueDecal(mote, CaliberOf(mote));
                    if (retired.Contains(mote)) landed.Add(mote);
                }
            ProcessDecalStages();
            // Destroy callbacks remove tracked/retired entries. Run them only
            // after enumeration and after committing their actual landing batch.
            // A full existing pile still accepts this handover without a new pile.
            foreach (MoteThrown mote in landed)
                if (ValidMote(mote)) mote.Destroy(DestroyMode.Vanish);
        }

        // Called after movement, so the first zero-speed interval is the start,
        // not the next one-second batch or the time of ejection.
        internal static void ObserveLanding(MoteThrown mote)
        {
            if (!tracked.Contains(mote) || !ValidMote(mote) ||
                mote.Velocity.sqrMagnitude != 0f || landedTicks.ContainsKey(mote)) return;
            landedTicks.Add(mote, Find.TickManager.TicksGame);
        }

        internal static bool IsTracked(Mote mote) =>
            mote is MoteThrown thrown && tracked.Contains(thrown);

        private static bool CanDeposit(MoteThrown mote) =>
            ValidMote(mote) && mote.Velocity.sqrMagnitude == 0f &&
            landedTicks.TryGetValue(mote, out int landedTick) &&
            (Find.TickManager?.TicksGame ?? 0) - landedTick >= GroundResidenceTicks;

        // Batch by actual resting cell and caliber; retain only bounded samples.
        private static readonly Dictionary<(Map map, IntVec3 cell, TWLK_CasingCaliber caliber), int>
            pendingDecals = new Dictionary<(Map, IntVec3, TWLK_CasingCaliber), int>();

        private static void EnqueueDecal(MoteThrown mote, TWLK_CasingCaliber caliber)
        {
            if (!CanDeposit(mote) || !retired.Add(mote))
            {
                return;
            }
            IntVec3 cell = mote.exactPosition.ToIntVec3();
            var key = (mote.Map, cell, caliber);
            pendingDecals.TryGetValue(key, out int samples);
            pendingDecals[key] = Mathf.Min(samples + 1,
                Filth_TWLK_CasingPile.MaxDepositSamples(caliber == TWLK_CasingCaliber.Large));
        }

        // Submit each cell once per batch; a full pile ignores additional deposits.
        internal static int dbgSpawnAttempts, dbgThickened, dbgFreshSpawned, dbgDefNull;
        private static void SpawnDecalFor(Map map, IntVec3 cell, TWLK_CasingCaliber caliber, int samples)
        {
            dbgSpawnAttempts++;
            ThingDef def = DecalDef(caliber);
            if (def == null || !ValidMap(map) || !cell.InBounds(map))
            {
                dbgDefNull++;
                return;
            }
            foreach (Thing t in cell.GetThingList(map))
            {
                if (t.def == def && t is Filth_TWLK_CasingPile filth && !t.Destroyed)
                {
                    filth.AddDeposit(samples);
                    dbgThickened++;
                    return;
                }
            }
            Filth_TWLK_CasingPile fresh = ThingMaker.MakeThing(def) as Filth_TWLK_CasingPile;
            if (fresh == null)
            {
                return;
            }
            GenSpawn.Spawn(fresh, cell, map);
            fresh.AddDeposit(samples);
            dbgFreshSpawned++;
        }

        // No mesh update is needed until a pile crosses a visual tier and finishes fading in.
        internal static void ProcessDecalStages()
        {
            foreach (var pending in pendingDecals)
                SpawnDecalFor(pending.Key.map, pending.Key.cell, pending.Key.caliber, pending.Value);
            pendingDecals.Clear();
        }

        // 超员顶替：把最早的地面弹壳顶掉（转贴图）。Throw 每抛一枚调用（预算 8），
        // GameComponent 每秒补扫一次（预算 24，消化停火后的残留超额）。
        internal static void FadeOldestIfOver()
        {
            DisplaceOverflow(DisplaceBudgetPerSweep);
        }

        private static void DisplaceOverflow(int budget)
        {
            PruneFading();
            for (int i = 0; i < budget; i++)
            {
                // 判定用"还没被顶掉的弹壳"（总数 − 正在淡出的）：正在淡出的那些已经
                // 在退场，不该再触发新的顶替——否则爆发火力时会把地面密度压得过低
                // （实测按总数判定时，连抛 400 枚后地面只剩 91 枚）。
                if (alive - fading.Count <= OverflowCount)
                {
                    return;
                }
                if (!DisplaceOldest())
                {
                    return;
                }
            }
        }

        // 顶掉队首（最早抛出）的一枚；队首落地未满30秒也不能顶替。
        private static bool DisplaceOldest()
        {
            while (live.Count > 0)
            {
                var head = live.Peek();
                if (ValidMote(head.mote))
                {
                    break;
                }
                live.Dequeue();
            }
            if (live.Count == 0)
            {
                return false;
            }
            MoteThrown oldest = live.Peek().mote;
            // 未落地满30秒的不顶。落地判据是速度而不是 airTimeLeft——抛壳的
            // airTimeLeft 恒为 999999（原版该字段只是"不进入滑行段"的默认值），
            // 弹壳实际靠 speedPerTime 减速到 0 后静止，所以速度归零即已落地。
            if (!CanDeposit(oldest))
            {
                return false;
            }
            live.Dequeue();
            // Overflow may retire only casings whose full ground residence elapsed.
            EnqueueDecal(oldest, CaliberOf(oldest));
            if (alive > HardCount)
            {
                // 极端积压：不再等 1 秒淡出，直接移除（贴图已在地面），抛壳不中断。
                oldest.Destroy(DestroyMode.Vanish);
                return true;
            }
            oldest.solidTimeOverride = oldest.AgeSecs;
            float fadeOut = oldest.def?.mote?.fadeOutTime ?? 1f;
            int due = (Find.TickManager?.TicksGame ?? 0) + Mathf.CeilToInt(fadeOut * 60f) + 2;
            fading.Enqueue((oldest, due));
            return true;
        }

        private static void PruneFading()
        {
            if (fading.Count == 0)
            {
                return;
            }
            int now = Find.TickManager?.TicksGame ?? 0;
            while (fading.Count > 0)
            {
                MoteThrown mote = fading.Peek().mote;
                if (!ValidMote(mote))
                {
                    fading.Dequeue();
                    continue;
                }
                if (now < fading.Peek().dueTick)
                {
                    return;
                }
                fading.Dequeue();
                mote.Destroy(DestroyMode.Vanish);
            }
        }

        public static void Throw(
            Thing caster,
            Vector3 targetCenter,
            Vector3 origin,
            TWLK_CasingCaliber caliber)
        {
            if (caster?.Map == null)
            {
                return;
            }

            ThingDef moteDef = CasingDef(caliber);
            MoteThrown mote = moteDef != null
                ? ThingMaker.MakeThing(moteDef) as MoteThrown
                : null;
            if (mote == null)
            {
                return;
            }

            Vector3 direction = targetCenter - origin;
            direction.y = 0f;
            float shotAngle = direction.sqrMagnitude > 0.0001f
                ? direction.AngleFlat()
                : 0f;
            float angleSpread = caliber == TWLK_CasingCaliber.Large ? 48f : 60f;
            float ejectBaseAngle = shotAngle + 90f;
            if (caster is Pawn pawn && TWLK_WeaponMuzzleGeometry.TryCasingEjectionDirection(
                pawn, pawn.equipment?.Primary, targetCenter, out Vector3 ejectionDirection))
            {
                ejectBaseAngle = ejectionDirection.AngleFlat();
            }
            float ejectAngle = ejectBaseAngle + Rand.Range(-angleSpread, angleSpread);
            float speed = caliber == TWLK_CasingCaliber.Large
                ? Rand.Range(3.2f, 6.2f)
                : Rand.Range(1.2f, 2.8f);

            mote.Scale = 1f;
            mote.rotationRate = 0f;
            mote.exactRotation = Rand.Range(0f, 360f);
            mote.exactPosition = origin;
            mote.SetVelocity(ejectAngle, speed);
            GenSpawn.Spawn(mote, caster.Position, caster.Map);
            tracked.Add(mote);
            alive++;
            // Keep the individual visible until the residence gate hands it over.
            // Mote.EndOfLife ignores this override; the targeted patch below also
            // suppresses that ejection-based expiry for our tracked instances.
            mote.solidTimeOverride = float.MaxValue;
            live.Enqueue((mote, caliber));
            DisplaceOverflow(DisplaceBudgetPerThrow);
        }

        private static ThingDef CasingDef(TWLK_CasingCaliber caliber)
        {
            return caliber == TWLK_CasingCaliber.Large ? LargeDef : SmallDef;
        }
    }

    [HarmonyPatch(typeof(MoteThrown), "TimeInterval")]
    public static class TWLK_Patch_Casing_Landing
    {
        public static void Postfix(MoteThrown __instance) => TWLK_CasingUtility.ObserveLanding(__instance);
    }

    [HarmonyPatch(typeof(Mote), "get_EndOfLife")]
    public static class TWLK_Patch_Casing_ResidenceLifetime
    {
        public static bool Prefix(Mote __instance, ref bool __result)
        {
            if (!TWLK_CasingUtility.IsTracked(__instance)) return true;
            __result = false;
            return false;
        }
    }

    // 弹壳寿命结束/被清理都走 Thing.Destroy；在这里递减存活计数。
    [HarmonyPatch(typeof(Thing), nameof(Thing.Destroy))]
    public static class TWLK_Patch_Casing_Destroy
    {
        public static void Prefix(Thing __instance)
        {
            if (TWLK_CasingUtility.IsCasing(__instance))
            {
                TWLK_CasingUtility.NotifyCasingDestroyed(__instance);
            }
        }
    }

    /// <summary>
    /// 项目自有方向性枪口火焰 Fleck，在枪口世界坐标生成并按瞄准方向旋转。
    /// 机炮额外：沿射击方向前喷的枪口烟（非篝火上飘）。
    /// </summary>
    public static class TWLK_MuzzleFx
    {
        private static FleckDef muzzleFlameDef;
        private static ThingDef smokeMoteDef;
        private static ThingDef smokeThickMoteDef;

        /// <summary>
        /// 使用项目自有枪口火焰贴图，不依赖原版 ShotFlash。
        /// </summary>
        public static void ThrowMuzzleFlame(
            Map map,
            Vector3 muzzle,
            Vector3 aimDir,
            float scale = 1f,
            float brightFlashScale = 9f)
        {
            if (map == null || scale <= 0.01f)
            {
                return;
            }

            aimDir.y = 0f;
            if (aimDir.sqrMagnitude < 0.0001f)
            {
                aimDir = Vector3.forward;
            }

            FleckDef def = MuzzleFlame();
            if (def == null)
            {
                return;
            }

            // The bright core belongs at the selected barrel's bore. The flame
            // graphic is center-pivoted, however: its bright emission ends at
            // row 209 (alpha > 128) on a 256px north-facing canvas. Move the
            // quad so this bright root (y=210 boundary) starts at the bore.
            // The faint glow extends to y=230; anchoring that glow instead
            // leaves a visible gap between the barrel and flame. Include scale and
            // graphic drawSize, as Graphic_Fleck.DrawFleck does.
            FleckMaker.Static(muzzle, map, FleckDefOf.ShotFlash, brightFlashScale);
            const float rearEdgeFromCenter = 210f / 256f - .5f;
            Vector3 flameCenter = muzzle + aimDir.normalized *
                (rearEdgeFromCenter * scale * def.graphicData.drawSize.y);
            FleckCreationData data = FleckMaker.GetDataStatic(
                flameCenter,
                map,
                def,
                scale);
            data.rotation = aimDir.AngleFlat();
            map.flecks.CreateFleck(data);
        }

        public static void MarkExplicitShotFlash()
        {
            if (TWLK_Patch_Autocannon_ShotContext.ActiveVerb != null)
            {
                TWLK_Patch_Autocannon_ShotContext.SuppressVanillaShotFlash = true;
            }
        }

        /// <summary>
        /// 枪口烟：从枪口沿射击方向前冲并侧向散开。
        /// </summary>
        public static void ThrowMuzzleSmoke(
            Map map,
            Vector3 muzzle,
            Vector3 aimDir,
            float intensity = 1f)
        {
            if (map == null || intensity <= 0f || !muzzle.ShouldSpawnMotesAt(map)
                || map.moteCounter.SaturatedLowPriority)
            {
                return;
            }

            var camera = Find.CameraDriver;
            if (camera == null || Find.CurrentMap != map
                || !camera.CurrentViewRect.ExpandedBy(2).Contains(muzzle.ToIntVec3()))
            {
                return;
            }

            aimDir.y = 0f;
            if (aimDir.sqrMagnitude < 0.0001f)
            {
                aimDir = Vector3.forward;
            }

            aimDir.Normalize();
            float baseAngle = aimDir.AngleFlat();
            // Keep the original ordinary-shot size and four-puff budget for every
            // positive request, including cannon and legacy extension callers.
            const float normalizedIntensity = 0.2f;
            const int puffs = 4;
            for (int i = 0; i < puffs && !map.moteCounter.SaturatedLowPriority; i++)
            {
                float angle = baseAngle + Rand.Range(-28f, 28f);
                float speed = Rand.Range(1.6f, 3.8f) *
                    Mathf.Lerp(0.8f, 1.6f, normalizedIntensity);
                float scale = Rand.Range(0.55f, 1.05f) *
                    Mathf.Lerp(0.85f, 1.9f, normalizedIntensity);
                ThrowDirectionalPuff(map, muzzle, angle, speed, scale, useThick: i % 3 == 0);
            }
        }

        public static void ThrowAutocannonShotFx(
            Map map, Vector3 muzzle, Vector3 aimDir, float muzzleFlashScale)
        {
            ThrowMuzzleFlame(
                map,
                muzzle,
                aimDir,
                Mathf.Max(0.8f, muzzleFlashScale / 9f),
                muzzleFlashScale);
            ThrowMuzzleSmoke(map, muzzle, aimDir, 2.4f);
        }

        private static void ThrowDirectionalPuff(
            Map map, Vector3 muzzle, float angleDeg, float speed, float scale, bool useThick)
        {
            ThingDef def = useThick ? SmokeThickMote() : SmokeMote();
            if (def == null)
            {
                return;
            }

            MoteThrown mote = ThingMaker.MakeThing(def) as MoteThrown;
            if (mote == null)
            {
                return;
            }

            float rad = angleDeg * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
            Vector3 start = muzzle + dir * Rand.Range(0.04f, 0.14f);
            start.y = AltitudeLayer.MoteOverhead.AltitudeFor();

            mote.Scale = scale;
            mote.exactRotation = Rand.Range(0f, 360f);
            mote.rotationRate = Rand.Range(-40f, 40f);
            mote.exactPosition = start;
            mote.SetVelocity(angleDeg, speed);
            GenSpawn.Spawn(mote, start.ToIntVec3(), map);
        }

        private static ThingDef SmokeMote()
        {
            return smokeMoteDef ?? (smokeMoteDef =
                DefDatabase<ThingDef>.GetNamedSilentFail("TWLK_Mote_MuzzleSmoke"));
        }

        private static FleckDef MuzzleFlame()
        {
            return muzzleFlameDef ?? (muzzleFlameDef =
                DefDatabase<FleckDef>.GetNamedSilentFail("TWLK_MuzzleFlame"));
        }

        private static ThingDef SmokeThickMote()
        {
            return smokeThickMoteDef ?? (smokeThickMoteDef =
                DefDatabase<ThingDef>.GetNamedSilentFail("TWLK_Mote_MuzzleSmokeThick"));
        }
    }

    [HarmonyPatch(typeof(Pawn), "Tick")]
    public static class TWLK_Patch_ModularWeapon_PawnTick
    {
        private static readonly AccessTools.FieldRef<JobDriver, List<Toil>>
            DriverToils = AccessTools.FieldRefAccess<JobDriver, List<Toil>>("toils");
        private static readonly AccessTools.FieldRef<JobDriver, int>
            DriverToilIndex = AccessTools.FieldRefAccess<JobDriver, int>("curToilIndex");

        public static void Postfix(Pawn __instance)
        {
            if (__instance == null || __instance.Dead || !__instance.Spawned)
            {
                return;
            }

            ThingWithComps primary = __instance.equipment?.Primary;
            ITWLK_EquippedWeaponTick weaponTick =
                TWLK_ModularWeaponUtility.InterfaceFor<ITWLK_EquippedWeaponTick>(primary);
            weaponTick?.NotifyEquippedTick(__instance);

            TickAttackStaticEveryGameTick(__instance, weaponTick);
        }

        private static void TickAttackStaticEveryGameTick(
            Pawn pawn,
            ITWLK_EquippedWeaponTick weaponTick)
        {
            // 本 postfix 挂在 Pawn.Tick 上，全图每个小人每 tick 都会走到这里。
            // 先判武器与 Job（两个廉价判断），再取 Toil——取 Toil 要读两次反射字段，
            // 对绝大多数没拿模块化武器的小人纯属浪费。
            if (weaponTick == null ||
                pawn.jobs?.curJob?.def != JobDefOf.AttackStatic)
            {
                return;
            }

            Toil toil = GetCurrentToil(pawn.jobs?.curDriver);
            if (toil?.tickIntervalAction == null)
            {
                return;
            }

            // AttackStatic retries its next shot through tickIntervalAction. RimWorld
            // lowers that interval when the pawn is outside the camera, so single-shot
            // bursts otherwise wait much longer before starting the next warmup.
            toil.tickIntervalAction(1);
        }

        private static Toil GetCurrentToil(JobDriver driver)
        {
            if (driver == null)
            {
                return null;
            }

            List<Toil> toils = DriverToils(driver);
            int index = DriverToilIndex(driver);
            return toils != null && index >= 0 && index < toils.Count
                ? toils[index]
                : null;
        }
    }

    /// <summary>
    /// Character Editor / inventory swaps during hunting leave Stance_Busy pointing at the old
    /// weapon Verb. That path can native-crash. Hard-cancel busy stance on equipment changes.
    /// </summary>
    public static class TWLK_WeaponSwapSafety
    {
        public static void CancelStaleCombatStance(Pawn pawn, ThingWithComps changedEquipment, bool removing)
        {
            if (pawn == null || pawn.Dead)
            {
                return;
            }

            try
            {
                // Equipment notifications also include third-party offhand changes.
                // Only clean up a stale TWLK verb actually used by the stance/job.
                Verb stanceVerb = (pawn.stances?.curStance as Stance_Busy)?.verb;
                if (!IsAffectedWeaponVerb(stanceVerb, pawn, changedEquipment, removing) &&
                    !IsAffectedWeaponVerb(pawn.jobs?.curJob?.verbToUse, pawn, changedEquipment, removing))
                    return;

                // 卸装/换装 Job 勿打断，否则 DropEquipment 会二次 TryDrop 红字。
                JobDef curDef = pawn.jobs?.curJob?.def;
                if (curDef == JobDefOf.DropEquipment || curDef == JobDefOf.Equip)
                {
                    return;
                }

                // 先结束战斗 Job，再清 Busy：CancelBusyStanceHard 会 Notify_StanceChanged →
                // Wait_Combat.CheckForAutoAttack，换装中途可能刷 “no available melee attack”。
                pawn.pather?.StopDead();
                if (curDef == JobDefOf.Hunt ||
                    curDef == JobDefOf.AttackStatic ||
                    curDef == JobDefOf.AttackMelee ||
                    curDef == JobDefOf.Wait_Combat)
                {
                    pawn.jobs.EndCurrentJob(JobCondition.InterruptForced, false);
                }

                pawn.stances?.CancelBusyStanceHard();
            }
            catch
            {
                // Never let safety cleanup itself crash the game.
            }
        }

        internal static bool IsAffectedWeaponVerb(Verb verb, Pawn pawn, ThingWithComps changedEquipment, bool removing)
        {
            if (!IsTwlkWeaponVerb(verb)) return false;
            ThingWithComps source = verb.EquipmentSource;
            return source != null && (source.Destroyed || source != pawn?.equipment?.Primary ||
                (removing && source == changedEquipment));
        }

        // 换枪安全网只作用于本 mod 的武器 verb：“非主手即无效”是本 mod 换枪
        // 语义的一部分，对原版与第三方副武器（双持类 mod）是行为破坏。
        public static bool IsTwlkWeaponVerb(Verb verb)
        {
            return verb is Verb_TWLK_Autocannon ||
                verb is Verb_TWLK_AmmoConsumingSingleShot;
        }

        public static bool IsVerbEquipmentValid(Verb verb)
        {
            if (verb == null)
            {
                return false;
            }

            // 身体近战 Verb 无 EquipmentSource，不可判无效。
            ThingWithComps equipment = verb.EquipmentSource;
            if (equipment == null)
            {
                return true;
            }

            if (equipment.Destroyed)
            {
                return false;
            }

            Thing caster = verb.caster;
            if (caster == null || caster.Destroyed)
            {
                return false;
            }

            Pawn pawn = caster as Pawn;
            if (pawn?.equipment?.Primary != null && pawn.equipment.Primary != equipment)
            {
                // Verb belongs to a weapon that is no longer equipped.
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch(typeof(Pawn_EquipmentTracker), nameof(Pawn_EquipmentTracker.Notify_EquipmentAdded))]
    public static class TWLK_Patch_WeaponSwap_EquipmentAdded
    {
        public static void Postfix(Pawn_EquipmentTracker __instance, ThingWithComps eq)
        {
            TWLK_WeaponSwapSafety.CancelStaleCombatStance(__instance?.pawn, eq, false);
            TWLK_WeaponPrewarm.NotifyWeaponAdded(eq);
        }
    }

    [HarmonyPatch(typeof(Pawn_EquipmentTracker), nameof(Pawn_EquipmentTracker.Notify_EquipmentRemoved))]
    public static class TWLK_Patch_WeaponSwap_EquipmentRemoved
    {
        public static void Prefix(Pawn_EquipmentTracker __instance, ThingWithComps eq)
        {
            TWLK_WeaponSwapSafety.CancelStaleCombatStance(__instance?.pawn, eq, true);
        }
    }

    [HarmonyPatch(typeof(Verb), nameof(Verb.TryStartCastOn),
        typeof(LocalTargetInfo), typeof(bool), typeof(bool), typeof(bool), typeof(bool))]
    public static class TWLK_Patch_WeaponSwap_TryStartCastOn_A
    {
        public static bool Prefix(Verb __instance)
        {
            // 非本 mod 的 verb 直接放行原版行为（含双持类 mod 的副手武器）。
            if (!TWLK_WeaponSwapSafety.IsTwlkWeaponVerb(__instance))
            {
                return true;
            }

            return TWLK_WeaponSwapSafety.IsVerbEquipmentValid(__instance);
        }
    }

    [HarmonyPatch(typeof(Verb), nameof(Verb.TryStartCastOn),
        typeof(LocalTargetInfo), typeof(LocalTargetInfo), typeof(bool), typeof(bool),
        typeof(bool), typeof(bool))]
    public static class TWLK_Patch_WeaponSwap_TryStartCastOn_B
    {
        public static bool Prefix(Verb __instance)
        {
            if (!TWLK_WeaponSwapSafety.IsTwlkWeaponVerb(__instance))
            {
                return true;
            }

            return TWLK_WeaponSwapSafety.IsVerbEquipmentValid(__instance);
        }
    }

    // 注意：不要用 Available 表达空弹。这里只拦截“武器已卸下/已销毁”的陈旧 Verb。
    [HarmonyPatch(typeof(Verb), nameof(Verb.Available))]
    public static class TWLK_Patch_WeaponSwap_VerbAvailable
    {
        public static void Postfix(Verb __instance, ref bool __result)
        {
            if (!__result)
            {
                return;
            }

            if (!TWLK_WeaponSwapSafety.IsTwlkWeaponVerb(__instance))
            {
                return;
            }

            if (!TWLK_WeaponSwapSafety.IsVerbEquipmentValid(__instance))
            {
                __result = false;
            }
        }
    }

    [HarmonyPatch(typeof(Verb), "get_EffectiveRange")]
    public static class TWLK_Patch_ModularWeapon_Range
    {
        public static void Postfix(Verb __instance, ref float __result)
        {
            ITWLK_ModularWeaponStats stats = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_ModularWeaponStats>(__instance?.EquipmentSource);
            if (stats != null)
            {
                __result = Mathf.Max(1f, __result + stats.RangeOffset);
            }
            __result = Mathf.Max(1f, __result + TWLK_WeaponEffects.Evaluate(__instance?.EquipmentSource, __instance).RangeOffset);
        }
    }

    [HarmonyPatch(typeof(Verb), "get_WarmupTime")]
    public static class TWLK_Patch_ModularWeapon_Warmup
    {
        public static void Postfix(Verb __instance, ref float __result)
        {
            // 有瞄准过程的档位（两类全自动连发档、半自动、机炮点射）都吃瞄具／镭射暖机倍率；
            // 两类压制档没有瞄准过程，暖机恒为基值；弹匣也不得改弹幕节奏。
            if (__instance is Verb_TWLK_SuppressiveSingleShot ||
                __instance is Verb_TWLK_AutocannonSuppressive)
            {
                return;
            }

            ITWLK_ModularWeaponStats stats = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_ModularWeaponStats>(__instance?.EquipmentSource);
            if (stats != null)
            {
                __result *= stats.WarmupFactor;
            }
            var rifle = __instance?.EquipmentSource?.TryGetComp<Comp_TWLK_SingleShotFireModes>();
            if (rifle == null || rifle.AttachmentCadenceEnabled)
                __result *= TWLK_WeaponEffects.Evaluate(__instance?.EquipmentSource, __instance).Warmup;
        }
    }

    [HarmonyPatch(typeof(VerbProperties), nameof(VerbProperties.AdjustedCooldown),
        typeof(Verb), typeof(Pawn))]
    public static class TWLK_Patch_ModularWeapon_Cooldown
    {
        public static void Postfix(Verb ownerVerb, ref float __result)
        {
            ITWLK_ModularWeaponStats stats = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_ModularWeaponStats>(ownerVerb?.EquipmentSource);
            if (stats != null)
            {
                __result *= stats.CooldownFactor;
            }

            ITWLK_WeaponCooldownModifier modifier = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_WeaponCooldownModifier>(ownerVerb?.EquipmentSource);
            if (modifier != null)
            {
                __result *= modifier.CooldownFactorFor(ownerVerb);
            }
            var rifle = ownerVerb?.EquipmentSource?.TryGetComp<Comp_TWLK_SingleShotFireModes>();
            if (rifle == null || rifle.AttachmentCadenceEnabled)
                __result *= TWLK_WeaponEffects.Evaluate(ownerVerb?.EquipmentSource, ownerVerb).Cooldown;
        }
    }

    [HarmonyPatch(typeof(ShotReport), nameof(ShotReport.HitReportFor))]
    public static class TWLK_Patch_ModularWeapon_Accuracy
    {
        private static readonly AccessTools.StructFieldRef<ShotReport, float>
            FactorFromShooterAndDist = AccessTools.StructFieldRefAccess<ShotReport, float>(
                "factorFromShooterAndDist");
        private static readonly AccessTools.StructFieldRef<ShotReport, float>
            DistanceField = AccessTools.StructFieldRefAccess<ShotReport, float>("distance");

        public static void Postfix(Verb verb, ref ShotReport __result)
        {
            ThingWithComps equipment = verb?.EquipmentSource;
            if (equipment == null)
            {
                return;
            }

            float mult = 1f;
            ITWLK_DistanceAccuracy distAcc = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_DistanceAccuracy>(equipment);
            if (distAcc != null)
            {
                float cells = DistanceField(ref __result);
                mult = distAcc.AccuracyAtDistance(cells);
            }
            else
            {
                ITWLK_ModularWeaponStats stats = TWLK_ModularWeaponUtility
                    .InterfaceFor<ITWLK_ModularWeaponStats>(equipment);
                if (stats != null)
                {
                    mult = stats.AccuracyFactor;
                }
            }

            mult *= TWLK_WeaponEffects.Evaluate(equipment, verb).Accuracy;
            if (Mathf.Approximately(mult, 1f))
            {
                return;
            }

            ref float factor = ref FactorFromShooterAndDist(ref __result);
            factor = Mathf.Clamp01(factor * mult);
        }
    }

    [HarmonyPatch(typeof(Projectile), "get_ArmorPenetration")]
    public static class TWLK_Patch_ModularWeapon_ArmorPenetration
    {
        public static void Postfix(Projectile __instance, Thing ___equipment, ref float __result)
        {
            var shot = TWLK_ProjectileShotState.Get(__instance, ___equipment);
            if (shot != null) __result *= shot.ArmorFactor;
        }
    }

    [HarmonyPatch(typeof(Thing), "get_Graphic")]
    public static class TWLK_Patch_ModularWeapon_Graphic
    {
        public static void Postfix(Thing __instance, ref Graphic __result)
        {
            // 全图 Thing.Graphic 极热；非武器立刻退出，避免弹壳/投射物/杂物每帧扫 Comps。
            if (__instance == null || !__instance.def.IsWeapon)
            {
                return;
            }

            // The patch is global, but only TWLK weapons can have a dynamic
            // graphic. Skip vanilla and third-party weapons before touching comps.
            if (!TWLK_ModularWeaponUtility.SupportsDynamicGraphic(__instance.def))
            {
                return;
            }

            ThingWithComps weapon = __instance as ThingWithComps;
            if (weapon == null)
            {
                return;
            }

            ITWLK_DynamicWeaponGraphic graphics = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_DynamicWeaponGraphic>(weapon);
            Graphic dynamicGraphic = graphics?.DynamicGraphic;
            if (dynamicGraphic != null)
            {
                __result = dynamicGraphic;
            }
        }
    }

    [HarmonyPatch(typeof(CompEquippable), nameof(CompEquippable.GetVerbsCommands))]
    public static class TWLK_Patch_ModularWeapon_GetVerbsCommands
    {
        public static void Postfix(CompEquippable __instance, ref IEnumerable<Command> __result)
        {
            if (__instance?.parent == null || __result == null)
            {
                return;
            }

            ITWLK_FireModeWeapon fireMode = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_FireModeWeapon>(__instance.parent);
            if (fireMode == null)
            {
                return;
            }

            // The vanilla iterator constructs commands while enumerating. Filter
            // in one pass; probing it first would construct discarded commands.
            __result = FilterCommands(__result, fireMode);
        }

        private static IEnumerable<Command> FilterCommands(IEnumerable<Command> commands, ITWLK_FireModeWeapon fireMode)
        {
            foreach (Command command in commands)
            {
                if (command is Command_VerbTarget target && target.verb != null &&
                    fireMode.IsWeaponVerb(target.verb) && !fireMode.IsActiveVerb(target.verb)) continue;
                yield return command;
            }
        }
    }

    [HarmonyPatch(typeof(CompEquippable), "get_PrimaryVerb")]
    public static class TWLK_Patch_ModularWeapon_PrimaryVerb
    {
        public static void Postfix(CompEquippable __instance, ref Verb __result)
        {
            if (__instance?.parent == null || __instance.AllVerbs == null)
            {
                return;
            }

            ITWLK_FireModeWeapon fireMode = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_FireModeWeapon>(__instance.parent);
            if (fireMode == null)
            {
                return;
            }

            Verb active = null;
            for (int i = 0; i < __instance.AllVerbs.Count; i++)
            {
                Verb verb = __instance.AllVerbs[i];
                if (verb != null && fireMode.IsActiveVerb(verb))
                {
                    active = verb;
                    break;
                }
            }

            if (active != null)
            {
                __result = active;
            }
        }
    }

    [HarmonyPatch(typeof(Projectile), nameof(Projectile.Launch),
        typeof(Thing), typeof(Vector3), typeof(LocalTargetInfo), typeof(LocalTargetInfo),
        typeof(ProjectileHitFlags), typeof(bool), typeof(Thing), typeof(ThingDef))]
    public static class TWLK_Patch_ModularWeapon_ProjectileLaunch
    {
        public static void Prefix(
            Projectile __instance,
            Thing launcher,
            ref Vector3 origin,
            LocalTargetInfo usedTarget,
            LocalTargetInfo intendedTarget,
            Thing equipment)
        {
            ITWLK_ProjectileLaunchModifier modifier = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_ProjectileLaunchModifier>(equipment as ThingWithComps);
            modifier?.AdjustLaunchOrigin(
                __instance, launcher, ref origin, usedTarget, intendedTarget);
        }

        public static void Postfix(
            Projectile __instance,
            Thing equipment,
            ref int ___ticksToImpact,
            ref int ___lifetime)
        {
            TWLK_ProjectileShotState.Capture(__instance, equipment);
            ITWLK_ProjectileLaunchModifier modifier = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_ProjectileLaunchModifier>(equipment as ThingWithComps);
            var shot = TWLK_ProjectileShotState.Get(__instance, equipment);
            float factor = (modifier?.ProjectileSpeedFactor ?? 1f) * (shot?.EffectSpeedFactor ?? 1f);
            if (factor > 0f && !float.IsNaN(factor) && !float.IsInfinity(factor) && factor != 1f)
            {
                ___ticksToImpact = Mathf.Max(1, Mathf.CeilToInt(___ticksToImpact / factor));
            }

            // 镜头不跟射手时，1 Tick 弹几乎不可见；主弹至少飞 2 Tick，破片保持瞬达。
            string defName = __instance?.def?.defName;
            bool twlk = !string.IsNullOrEmpty(defName) &&
                defName.StartsWith("TWLK_", System.StringComparison.Ordinal);
            if (!(__instance is Projectile_TWLK_HEVTFragment) && twlk &&
                ___ticksToImpact < 2)
            {
                ___ticksToImpact = 2;
            }
            if (modifier != null || twlk || shot != null)
            {
                ___lifetime = ___ticksToImpact;
                TWLK_ProjectileShotState.SetFlightTicks(__instance, ___ticksToImpact);
            }
        }
    }

    [HarmonyPatch(typeof(VerbProperties), nameof(VerbProperties.GetHitChanceFactor))]
    public static class TWLK_Patch_ModularWeapon_FireModeAccuracy
    {
        public static void Postfix(
            VerbProperties __instance, Thing equipment, float dist, ref float __result)
        {
            // 只对半自动／点射、两类压制档乘倍率；两类全自动连发档都是原版式
            // 瞄准后连发，不吃命中惩罚（2026-09-26 机炮与模块化枪统一）。
            if (__instance == null ||
                (__instance.verbClass != typeof(Verb_TWLK_SemiAutomaticSingleShot) &&
                 __instance.verbClass != typeof(Verb_TWLK_SuppressiveSingleShot) &&
                 __instance.verbClass != typeof(Verb_TWLK_AutocannonSuppressive) &&
                 (__instance.verbClass != typeof(Verb_TWLK_Autocannon) ||
                  __instance.warmupTime < 1f)))
            {
                return;
            }

            float factor;
            if (__instance.verbClass == typeof(Verb_TWLK_AutocannonSuppressive))
            {
                // 机炮压制档：霰弹同样由弹丸散布决定命中，不乘倍率。
                Comp_TWLK_Autocannon cannon = equipment?.TryGetComp<Comp_TWLK_Autocannon>();
                if (cannon?.CurrentAmmo?.defName == "TWLK_Ammo_Shot")
                {
                    return;
                }

                factor = TWLK_Suppression.AccuracyFactorAtDistance(dist);
            }
            else if (__instance.verbClass == typeof(Verb_TWLK_Autocannon))
            {
                // 走到这里的机炮 verb 只可能是点射档：全自动连发档（暖机 <1s）在上面
                // 已由条件排除，压制档是独立类型。
                Comp_TWLK_Autocannon cannon = equipment?.TryGetComp<Comp_TWLK_Autocannon>();
                if (cannon?.CurrentAmmo?.defName == "TWLK_Ammo_Shot")
                {
                    // 霰弹的命中率由每枚弹丸的圆锥散布决定，不能再乘单发精度倍率，
                    // 否则会把整组弹丸一起压到几乎无法命中。
                    return;
                }

                factor = Verb_TWLK_Autocannon.PrecisionAccuracyFactor;
            }
            else if (__instance.verbClass == typeof(Verb_TWLK_SemiAutomaticSingleShot))
            {
                CompProperties_TWLK_SingleShotFireModes props =
                    (equipment as ThingWithComps)?
                        .def?.GetCompProperties<CompProperties_TWLK_SingleShotFireModes>();
                Comp_TWLK_SingleShotFireModes comp =
                    (equipment as ThingWithComps)?.GetComp<Comp_TWLK_SingleShotFireModes>();
                factor = comp != null
                    ? comp.SemiAutomaticAccuracyFactor
                    : props != null
                        ? Comp_TWLK_SingleShotFireModes.ResolvedSemiAutomaticAccuracy(props)
                        : Verb_TWLK_SemiAutomaticSingleShot.DefaultAccuracyFactor;
            }
            else if (__instance.verbClass == typeof(Verb_TWLK_SuppressiveSingleShot))
            {
                CompProperties_TWLK_SingleShotFireModes props =
                    (equipment as ThingWithComps)?
                        .def?.GetCompProperties<CompProperties_TWLK_SingleShotFireModes>();
                Comp_TWLK_SingleShotFireModes comp =
                    (equipment as ThingWithComps)?.GetComp<Comp_TWLK_SingleShotFireModes>();
                factor = comp != null
                    ? comp.SuppressiveAccuracyFactorAtDistance(dist)
                    : props != null
                        ? Comp_TWLK_SingleShotFireModes.ResolvedSuppressiveAccuracy(props, dist)
                        : TWLK_Suppression.AccuracyFactorAtDistance(dist);
            }
            else
            {
                return;
            }

            __result = Mathf.Clamp01(__result * factor);
        }
    }

    [HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAiming))]
    public static class TWLK_Patch_ModularWeapon_EquipmentDraw
    {
        public static void Prefix(Thing eq, ref Vector3 drawLoc, float aimAngle, out bool __state)
        {
            __state = TWLK_ModularWeaponGraphicContext.DrawingEquipment;

            ThingWithComps weapon = eq as ThingWithComps;
            ThingDef def = weapon?.def;
            if (weapon == null ||
                (def?.GetCompProperties<CompProperties_TWLK_SingleShotFireModes>() == null &&
                 def?.GetCompProperties<CompProperties_TWLK_Autocannon>() == null))
            {
                return;
            }

            TWLK_ModularWeaponGraphicContext.DrawingEquipment = true;

            // 只改平面 XZ；Y 由原版按朝向分层（南=枪在发上，北=枪在身后）。
            ITWLK_WeaponPresentation presentation = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_WeaponPresentation>(weapon);
            if (presentation == null)
            {
                return;
            }

            Vector3 off = presentation.EquipmentDrawOffset;
            off += TWLK_EquipmentGrip.Correction(eq, aimAngle);
            drawLoc.x += off.x;
            drawLoc.z += off.z;
        }

        public static Exception Finalizer(Exception __exception, bool __state)
        {
            TWLK_ModularWeaponGraphicContext.DrawingEquipment = __state;
            return __exception;
        }
    }

    public static class TWLK_ModularWeaponAimPieContext
    {
        [ThreadStatic]
        public static bool ApplyOffset;

        [ThreadStatic]
        public static Vector3 Offset;

        public static void Clear()
        {
            ApplyOffset = false;
            Offset = Vector3.zero;
        }
    }

    [HarmonyPatch(typeof(GenDraw), nameof(GenDraw.DrawAimPie))]
    public static class TWLK_Patch_ModularWeapon_AimPie
    {
        public static void Prefix(Thing shooter)
        {
            ThingWithComps primary = (shooter as Pawn)?.equipment?.Primary;
            ITWLK_WeaponPresentation presentation = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_WeaponPresentation>(primary);
            if (presentation == null)
            {
                TWLK_ModularWeaponAimPieContext.Clear();
                return;
            }

            TWLK_ModularWeaponAimPieContext.Offset = presentation.AimPieOffset(shooter);
            TWLK_ModularWeaponAimPieContext.ApplyOffset = true;
        }

        public static void Postfix()
        {
            TWLK_ModularWeaponAimPieContext.Clear();
        }

        public static Exception Finalizer(Exception __exception)
        {
            TWLK_ModularWeaponAimPieContext.Clear();
            return __exception;
        }
    }

    [HarmonyPatch(typeof(GenDraw), nameof(GenDraw.DrawAimPieRaw))]
    public static class TWLK_Patch_ModularWeapon_AimPieRaw
    {
        public static void Prefix(ref Vector3 center)
        {
            if (TWLK_ModularWeaponAimPieContext.ApplyOffset)
            {
                center += TWLK_ModularWeaponAimPieContext.Offset;
            }
        }
    }

    [HarmonyPatch(typeof(CompEquippable), nameof(CompEquippable.CompGetEquippedGizmosExtra))]
    public static class TWLK_Patch_ModularWeapon_EquippedGizmos
    {
        public static IEnumerable<Gizmo> Postfix(
            IEnumerable<Gizmo> __result,
            CompEquippable __instance)
        {
            foreach (Gizmo gizmo in __result)
            {
                yield return gizmo;
            }

            ITWLK_WeaponPresentation presentation = TWLK_ModularWeaponUtility
                .InterfaceFor<ITWLK_WeaponPresentation>(__instance?.parent);
            if (presentation?.EquippedGizmos != null)
            {
                foreach (Gizmo gizmo in presentation.EquippedGizmos)
                    yield return gizmo;
            }
            var starter = __instance?.parent?.TryGetComp<Comp_TWLK_StarterWeapon>();
            if (starter != null)
                foreach (Gizmo gizmo in starter.EquippedGizmos)
                    yield return gizmo;
        }
    }

    // 复用型命令按钮：gizmo 实例在选中期间每帧重用（避免重建+字符串分配），
    // 禁用状态需要整体覆写。原版 Command.Disable 会把原因逐次叠加，不适合复用；
    // disabled 在 1.6 为 protected，这里用子类暴露整体赋值。
    public class TWLK_DisablableCommand : Command_Action
    {
        public void SetDisabledState(bool isDisabled, string reason)
        {
            disabled = isDisabled;
            disabledReason = reason;
        }
    }

    // 射击模式按钮：左键循环（原行为），右键像弹药选择一样弹出菜单直接选档。
    // 菜单项由各武器类型提供（步枪与机炮的档位枚举不同），本类只负责挂接。
    public class Command_TWLK_FireModeSelect : TWLK_DisablableCommand
    {
        private readonly System.Func<IEnumerable<FloatMenuOption>> options;

        public Command_TWLK_FireModeSelect(System.Func<IEnumerable<FloatMenuOption>> options)
        {
            this.options = options;
        }

        public override IEnumerable<FloatMenuOption> RightClickFloatMenuOptions
        {
            get
            {
                if (Disabled || options == null)
                {
                    yield break;
                }

                foreach (FloatMenuOption option in options())
                {
                    yield return option;
                }
            }
        }
    }

    public class Command_TWLK_AmmoSelect : Command_Action
    {
        private readonly ITWLK_ReloadingAmmoWeapon weapon;
        private readonly Thing parent;
        private readonly string weaponLabel;

        public Command_TWLK_AmmoSelect(
            ITWLK_ReloadingAmmoWeapon weapon,
            Thing parent,
            string weaponLabel)
        {
            this.weapon = weapon;
            this.parent = parent;
            this.weaponLabel = weaponLabel;
            RefreshAmmoState();
        }

        // 组件在选中期间复用本实例（gizmo 每帧重取），弹药/弹匣状态变化时
        // 调用本方法刷新可变字段；构造与刷新共用同一段逻辑，避免两处漂移。
        public void RefreshAmmoState()
        {
            defaultLabel = TWLK_Translation.Format(
                "TWLK_Command_AmmoLabel", weapon.AmmoCount, weapon.MagazineCapacity);
            TWLK_AmmoDef currentAmmo = weapon.CurrentAmmo;
            ThingDef currentProjectile = currentAmmo == null
                ? null
                : weapon.ProjectileForAmmo(currentAmmo);
            string currentAmmoName = currentAmmo == null
                ? TWLK_Translation.Get("TWLK_Ammo_None")
                : TWLK_Translation.DefLabel(
                    currentAmmo.defName,
                    currentAmmo.LabelCap);
            defaultDesc = TWLK_Translation.Format(
                "TWLK_Command_AmmoDesc", currentAmmoName);
            if (currentAmmo != null)
            {
                // 当前弹药按钮的悬停提示也显示完整数据，不必先右键打开选择菜单。
                defaultDesc += "\n\n" +
                    BuildAmmoTooltip(parent, currentAmmo, currentProjectile);
            }
            icon = weapon.CurrentAmmo?.Icon ?? TexCommand.DesirePower;
            action = CycleAmmo;
        }

        public void SetDisabledState(bool isDisabled, string reason)
        {
            disabled = isDisabled;
            disabledReason = reason;
        }

        public override IEnumerable<FloatMenuOption> RightClickFloatMenuOptions
        {
            get
            {
                if (Disabled)
                {
                    yield break;
                }

                List<TWLK_AmmoDef> options = weapon.AvailableAmmo?.ToList();
                if (options == null || options.Count == 0)
                {
                    yield return new FloatMenuOption(
                        TWLK_Translation.Get("TWLK_Ammo_NoAvailableType"), null);
                    yield break;
                }

                foreach (TWLK_AmmoDef ammo in options)
                {
                    TWLK_AmmoDef choice = ammo;
                    string label = TWLK_Translation.DefLabel(
                        choice.defName, choice.LabelCap);
                    if (choice == weapon.CurrentAmmo)
                    {
                        label += TWLK_Translation.Get("TWLK_Ammo_CurrentSuffix");
                    }

                    ThingDef proj = weapon.ProjectileForAmmo(choice);
                    label += GetAmmoStatSuffix(this.parent, proj);
                    // 使用原版带 Texture2D 的构造函数，让弹种图标显示在名称左侧。
                    FloatMenuOption opt = new FloatMenuOption(
                        label,
                        () => SelectAmmo(choice),
                        choice.Icon,
                        Color.white);
                    // 悬停显示完整弹道数据。
                    string ammoTooltip = BuildAmmoTooltip(this.parent, choice, proj);
                    opt.tooltip = new TipSignal(ammoTooltip);
                    opt.mouseoverGuiAction = rect =>
                        TooltipHandler.TipRegion(rect, ammoTooltip);
                    yield return opt;
                }
            }
        }

        private void CycleAmmo()
        {
            List<TWLK_AmmoDef> options = weapon.AvailableAmmo?.ToList();
            if (options == null || options.Count == 0)
            {
                return;
            }

            int index = options.IndexOf(weapon.CurrentAmmo);
            SelectAmmo(options[(index + 1 + options.Count) % options.Count]);
        }

        // 悬停详情：逐项列出该弹种的完整弹道数据。
        // 显示弹药基础定义值；空武器参数保留原生默认值回退，排除品质等武器修正。
        private static string BuildAmmoTooltip(
            Thing parent,
            TWLK_AmmoDef ammo,
            ThingDef projectile)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append(TWLK_Translation.DefLabel(ammo.defName, ammo.LabelCap));

            string desc = TWLK_Translation.DefDescription(ammo.defName, ammo.description);
            if (!desc.NullOrEmpty())
            {
                sb.AppendLine();
                sb.Append(desc);
            }

            if (projectile?.projectile == null)
            {
                return sb.ToString();
            }

            ProjectileProperties pp = projectile.projectile;
            sb.AppendLine();
            sb.AppendLine();
            sb.AppendLine(TWLK_Translation.Format(
                "TWLK_AmmoTip_Damage", pp.GetDamageAmount((Thing)null, null)));
            sb.AppendLine(TWLK_Translation.Format(
                "TWLK_AmmoTip_Penetration",
                pp.GetArmorPenetration((Thing)null, null).ToStringPercent("F0")));
            sb.AppendLine(TWLK_Translation.Format(
                "TWLK_AmmoTip_StoppingPower", pp.stoppingPower.ToString("0.##")));
            sb.Append(TWLK_Translation.Format(
                "TWLK_AmmoTip_Speed", pp.speed.ToString("0.##")));

            if (pp.damageDef != null)
            {
                sb.AppendLine();
                sb.Append(TWLK_Translation.Format(
                    "TWLK_AmmoTip_DamageType",
                    TWLK_Translation.DefLabel(pp.damageDef.defName, pp.damageDef.LabelCap)));
            }

            TWLK_AmmoDetails.Append(sb, projectile);
            return sb.ToString();
        }

        private static string GetAmmoStatSuffix(Thing parent, ThingDef projectile)
        {
            if (projectile?.projectile == null)
            {
                return string.Empty;
            }

            // 签名经反射确认：GetDamageAmount(Thing, StringBuilder) 与
            // GetArmorPenetration(Thing, StringBuilder) 均为公开方法；
            // armorPenetrationBase 字段是私有的，不能直接读。
            // 菜单只比较弹药基础值；实际发射仍由原生弹丸按 equipment 计算修正。
            ProjectileProperties pp = projectile.projectile;
            int damage = pp.GetDamageAmount((Thing)null, null);
            float penetration = pp.GetArmorPenetration((Thing)null, null);
            return TWLK_Translation.Format(
                "TWLK_Ammo_StatSuffix",
                damage,
                penetration.ToStringPercent("F0"));
        }

        private void SelectAmmo(TWLK_AmmoDef ammo)        {
            if (ammo != null && weapon.TrySelectAmmo(ammo))
            {
                Messages.Message(
                    TWLK_Translation.Format(
                        "TWLK_Message_AmmoChanged",
                        weaponLabel,
                        TWLK_Translation.DefLabel(ammo.defName, ammo.LabelCap)),
                    parent,
                    MessageTypeDefOf.TaskCompletion,
                    historical: false);
            }
        }
    }

    // Metadata for future weapons before their dedicated combat component is implemented.
    public class CompProperties_TWLK_AmmoCompatibility : CompProperties
    {
        public List<TWLK_AmmoDef> compatibleAmmoDefs;
        public TWLK_AmmoCaliberDef ammoCaliber;

        public CompProperties_TWLK_AmmoCompatibility()
        {
            compClass = typeof(Comp_TWLK_AmmoCompatibility);
        }
    }

    public class Comp_TWLK_AmmoCompatibility : ThingComp
    {
        public CompProperties_TWLK_AmmoCompatibility Props =>
            (CompProperties_TWLK_AmmoCompatibility)props;
    }
}
