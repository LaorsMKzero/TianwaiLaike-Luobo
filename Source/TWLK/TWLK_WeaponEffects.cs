using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace TWLK
{
    public readonly struct TWLK_WeaponEffect
    {
        public readonly float RangeOffset, Warmup, Cooldown, Accuracy, ArmorPenetration, ProjectileSpeed, Damage;
        public static TWLK_WeaponEffect Identity => new TWLK_WeaponEffect(rangeOffset: 0);
        // Struct default(T) is deliberately invalid; use Identity or this constructor.
        public TWLK_WeaponEffect(float rangeOffset = 0, float warmup = 1, float cooldown = 1,
            float accuracy = 1, float armorPenetration = 1, float projectileSpeed = 1, float damage = 1)
        {
            RangeOffset = rangeOffset; Warmup = warmup; Cooldown = cooldown; Accuracy = accuracy;
            ArmorPenetration = armorPenetration; ProjectileSpeed = projectileSpeed; Damage = damage;
        }
        internal bool Valid => !float.IsNaN(RangeOffset) && !float.IsInfinity(RangeOffset) &&
            Positive(Warmup) && Positive(Cooldown) && Positive(Accuracy) && Positive(ArmorPenetration) && Positive(ProjectileSpeed) && Positive(Damage);
        private static bool Positive(float f) => f > 0 && !float.IsNaN(f) && !float.IsInfinity(f);
        internal TWLK_WeaponEffect Combine(TWLK_WeaponEffect x) => new TWLK_WeaponEffect(RangeOffset + x.RangeOffset,
            Warmup * x.Warmup, Cooldown * x.Cooldown, Accuracy * x.Accuracy, ArmorPenetration * x.ArmorPenetration,
            ProjectileSpeed * x.ProjectileSpeed, Damage * x.Damage);
    }

    /// <summary>Composable modifiers; keep original owner interfaces on the weapon's one controlling comp.</summary>
    public interface ITWLK_WeaponEffectProvider
    {
        string EffectId { get; }
        int Priority { get; }
        TWLK_WeaponEffect EffectsFor(Verb verb);
    }

    public interface ITWLK_WeaponPreviewEffects
    {
        TWLK_WeaponEffect EffectsForPreview(Verb verb, TWLK_ModificationRequest draft);
    }

    public readonly struct TWLK_ShotSnapshot
    {
        public readonly float ArmorPenetrationFactor, DamageFactor, EffectSpeedFactor;
        public readonly int FlightTicks;
        public readonly bool Suppressive;
        internal TWLK_ShotSnapshot(TWLK_ProjectileShotState.Shot shot)
        { ArmorPenetrationFactor = shot.ArmorFactor; DamageFactor = shot.DamageFactor;
            EffectSpeedFactor = shot.EffectSpeedFactor; FlightTicks = shot.FlightTicks; Suppressive = shot.Suppressive; }
    }

    public static class TWLK_WeaponEffects
    {
        private sealed class Index
        {
            internal List<ThingComp> Comps;
            internal int Count;
            internal ITWLK_WeaponEffectProvider[] Providers;
        }
        private static readonly ConditionalWeakTable<ThingWithComps, Index> Indexes = new ConditionalWeakTable<ThingWithComps, Index>();
        private static readonly Type[] OwnerInterfaces = { typeof(ITWLK_ReloadingAmmoWeapon), typeof(ITWLK_ShotAmmoConsumer),
            typeof(ITWLK_ProjectileProvider), typeof(ITWLK_DynamicWeaponGraphic), typeof(ITWLK_FireModeWeapon),
            typeof(ITWLK_ModularWeaponStats), typeof(ITWLK_DistanceAccuracy), typeof(ITWLK_ArmorPenetrationModifier),
            typeof(ITWLK_WeaponCooldownModifier), typeof(ITWLK_ProjectileLaunchModifier), typeof(ITWLK_WeaponPresentation),
            typeof(ITWLK_TargetPriorityWeapon), typeof(ITWLK_EquippedWeaponTick) };

        public static IReadOnlyList<string> ValidateProviders(ThingWithComps weapon)
        {
            var errors = new List<string>();var comps = weapon?.AllComps;
            if (comps == null) return errors.AsReadOnly();
            foreach (var contract in OwnerInterfaces)
            {
                var owners = comps.Where(c => contract.IsInstanceOfType(c)).ToArray();
                if (owners.Length > 1) errors.Add(contract.Name + " has multiple owners: " + string.Join(", ", owners.Select(c => c.GetType().FullName)) + "; first component retains ownership. Additional modifiers must use ITWLK_WeaponEffectProvider.");
            }
            foreach (var group in comps.OfType<ITWLK_WeaponEffectProvider>().GroupBy(p => p.EffectId, StringComparer.Ordinal))
                if (string.IsNullOrEmpty(group.Key) || group.Count() > 1) errors.Add("Effect ID is empty or duplicated: " + group.Key + "; all conflicting effects are skipped.");
            return errors.AsReadOnly();
        }

        internal static void ReportOwnerConflicts(List<ThingComp> comps)
        {
            var weapon = comps?.FirstOrDefault()?.parent;
            foreach (var error in ValidateProviders(weapon))
                Log.WarningOnce("[TWLK] Weapon provider conflict " + weapon?.def?.modContentPack?.PackageId + "/" + weapon?.def?.defName + ": " + error,
                    Gen.HashCombineInt(9175031, (weapon?.def?.defName + error).GetHashCode()));
        }

        private static Index For(ThingWithComps weapon)
        {
            var index = Indexes.GetValue(weapon, _ => new Index { Count = -1 });var comps = weapon.AllComps;
            if (ReferenceEquals(index.Comps, comps) && index.Count == (comps?.Count ?? 0)) return index;
            index.Comps = comps;index.Count = comps?.Count ?? 0;
            ReportOwnerConflicts(comps);
            index.Providers = (comps ?? new List<ThingComp>()).OfType<ITWLK_WeaponEffectProvider>()
                .GroupBy(p => p.EffectId, StringComparer.Ordinal).Where(g => !string.IsNullOrEmpty(g.Key) && g.Count() == 1)
                .Select(g => g.Single()).OrderBy(p => p.Priority).ThenBy(p => p.EffectId, StringComparer.Ordinal).ToArray();
            return index;
        }

        public static TWLK_WeaponEffect Evaluate(ThingWithComps weapon, Verb verb = null)
            => EvaluateCore(weapon, verb, null);

        public static TWLK_WeaponEffect EvaluatePreview(ThingWithComps weapon, TWLK_ModificationRequest draft, Verb verb = null)
            => EvaluateCore(weapon, verb, draft);

        private static TWLK_WeaponEffect EvaluateCore(ThingWithComps weapon, Verb verb, TWLK_ModificationRequest draft)
        {
            var combined = new TWLK_WeaponEffect(rangeOffset: 0);
            if (weapon == null) return combined;
            foreach (var provider in For(weapon).Providers)
                try
                {
                    var effect = draft != null && provider is ITWLK_WeaponPreviewEffects preview
                        ? preview.EffectsForPreview(verb, draft.Clone()) : provider.EffectsFor(verb);
                    var next = combined.Combine(effect);
                    if (!effect.Valid || !next.Valid) throw new ArgumentException("Nonfinite or nonpositive weapon effect");
                    combined = next;
                }
                catch (Exception e)
                {
                    Log.WarningOnce("[TWLK] Effect rejected " + weapon.def?.modContentPack?.PackageId + "/" + weapon.def?.defName + "/" + provider.EffectId + ": " + e.Message,
                        Gen.HashCombineInt(9175032, (weapon.def?.defName + provider.EffectId).GetHashCode()));
                }
            return combined;
        }

        public static bool TryGetShotSnapshot(Projectile projectile, out TWLK_ShotSnapshot snapshot)
        {
            snapshot = default;
            if (!TWLK_ProjectileShotState.TryGet(projectile, out var shot)) return false;
            snapshot = new TWLK_ShotSnapshot(shot);return true;
        }
    }

    [HarmonyPatch(typeof(Projectile), "get_DamageAmount")]
    public static class TWLK_Patch_ProjectileEffectDamage
    {
        public static void Postfix(Projectile __instance, Thing ___equipment, ref int __result)
        {
            var shot = TWLK_ProjectileShotState.Get(__instance, ___equipment);
            if (shot != null && shot.DamageFactor != 1) __result = Math.Max(0, Mathf.RoundToInt(Mathf.Min(int.MaxValue, __result * shot.DamageFactor)));
        }
    }
}
