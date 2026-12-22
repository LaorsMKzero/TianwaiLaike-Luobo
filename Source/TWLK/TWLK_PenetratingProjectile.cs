using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // One projectile, one launch snapshot. Continuations use native segment
    // collision tests; no map scan, cloned projectile or second ammo consumption.
    public class Projectile_TWLK_Penetrating : Bullet
    {
        private bool initialized, rearExplosion;
        private float initialChance, chanceLoss, capturedRange, capturedAP, capturedSpeed;
        private int capturedDamage, successfulPenetrations, segmentTicks;
        private float remainingDamage, damageRetainFactor = 1f, armorRetainFactor = 1f;
        private int retentionVersion;
        private const int CurrentRetentionVersion = 1;
        private Vector3 launchOrigin, direction, segmentStart;
        private List<int> hitIds = new List<int>();
        private const int MaxPenetrations = 8;

        public override int DamageAmount => initialized ? capturedDamage : base.DamageAmount;
        public override float ArmorPenetration => initialized ? capturedAP : base.ArmorPenetration;
        public override Vector3 ExactPosition => !initialized ? base.ExactPosition :
            Vector3.Lerp(segmentStart, destination, Mathf.Clamp01(1f - (float)ticksToImpact / Mathf.Max(1, segmentTicks))).Yto0()
                + Vector3.up * def.Altitude;
        public override Quaternion ExactRotation => initialized && direction.sqrMagnitude > 0f
            ? Quaternion.LookRotation(direction) : base.ExactRotation;

        public override void Launch(Thing launcher, Vector3 origin, LocalTargetInfo usedTarget,
            LocalTargetInfo intendedTarget, ProjectileHitFlags hitFlags, bool preventFriendlyFire = false,
            Thing equipment = null, ThingDef targetCoverDef = null)
        {
            base.Launch(launcher, origin, usedTarget, intendedTarget, hitFlags, preventFriendlyFire, equipment, targetCoverDef);
            InitializeSnapshot();
        }

        private void InitializeSnapshot()
        {
            var settings = def.GetModExtension<TWLK_PenetrationSettings>();
            initialChance = Mathf.Clamp01(settings?.chance ?? 0f);
            chanceLoss = Mathf.Max(0f, settings?.chanceLoss ?? 0f);
            rearExplosion = settings?.rearExplosion ?? false;
            capturedDamage = base.DamageAmount;
            capturedAP = base.ArmorPenetration;
            InitializeRetention(settings);
            launchOrigin = origin.Yto0();
            direction = (destination - origin).Yto0().normalized;
            segmentStart = origin.Yto0();
            segmentTicks = Mathf.Max(1, ticksToImpact);
            float distance = (destination - origin).MagnitudeHorizontal();
            capturedSpeed = distance / segmentTicks;
            Verb verb = TWLK_Patch_Autocannon_ShotContext.ActiveVerb;
            if (verb == null || !ReferenceEquals(verb.EquipmentSource, equipment))
                verb = equipment?.TryGetComp<CompEquippable>()?.PrimaryVerb;
            // Native Launch also permits unowned equipment (scripted shots).
            // Its Verb has no caster, so AdjustedRange cannot safely run yet.
            capturedRange = verb?.Caster != null ? verb.EffectiveRange : verb?.verbProps?.range ?? distance;
            if (!Finite(capturedRange) || capturedRange <= 0f) capturedRange = distance;
            initialized = true;
        }

        private void InitializeRetention(TWLK_PenetrationSettings settings)
        {
            // These values already include native quality and the launch-shot
            // effects. Never rebuild them from a Def or multiply those effects
            // again when a projectile continues or is loaded.
            remainingDamage = Mathf.Max(0f, capturedDamage);
            damageRetainFactor = TWLK_PenetrationSettings.BoundedRetain(settings?.damageRetain ?? 1f);
            armorRetainFactor = TWLK_PenetrationSettings.BoundedRetain(settings?.armorPenetrationRetain ?? 1f);
            retentionVersion = CurrentRetentionVersion;
        }

        private bool RetainAfterPenetration()
        {
            remainingDamage *= damageRetainFactor;
            // Keep the fraction across impacts; round only the damage exposed
            // to the next hit. Avoid RoundToInt overflowing at the float form
            // of Int32.MaxValue, and never create a minimum one-damage shot.
            // An identity rate preserves even integer snapshots beyond float's
            // exact integer range; unconfigured extension ammunition is unchanged.
            if (damageRetainFactor != 1f)
                capturedDamage = !Finite(remainingDamage) || remainingDamage <= 0f ? 0
                    : remainingDamage >= int.MaxValue ? int.MaxValue
                    : Mathf.Max(0, Mathf.RoundToInt(remainingDamage));
            capturedAP *= armorRetainFactor;
            return capturedDamage > 0;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref initialized, "TWLK_penInitialized", false);
            Scribe_Values.Look(ref rearExplosion, "TWLK_penRearExplosion", false);
            Scribe_Values.Look(ref initialChance, "TWLK_penInitialChance", 0f);
            Scribe_Values.Look(ref chanceLoss, "TWLK_penChanceLoss", 0f);
            Scribe_Values.Look(ref capturedRange, "TWLK_penRange", 0f);
            Scribe_Values.Look(ref capturedAP, "TWLK_penAP", 0f);
            Scribe_Values.Look(ref capturedSpeed, "TWLK_penSpeed", 0f);
            Scribe_Values.Look(ref capturedDamage, "TWLK_penDamage", 0);
            Scribe_Values.Look(ref remainingDamage, "TWLK_penRemainingDamage", 0f);
            Scribe_Values.Look(ref damageRetainFactor, "TWLK_penDamageRetain", 1f);
            Scribe_Values.Look(ref armorRetainFactor, "TWLK_penArmorRetain", 1f);
            Scribe_Values.Look(ref retentionVersion, "TWLK_penRetentionVersion", 0);
            Scribe_Values.Look(ref successfulPenetrations, "TWLK_penCount", 0);
            Scribe_Values.Look(ref segmentTicks, "TWLK_penSegmentTicks", 0);
            Scribe_Values.Look(ref launchOrigin, "TWLK_penLaunchOrigin");
            Scribe_Values.Look(ref direction, "TWLK_penDirection");
            Scribe_Values.Look(ref segmentStart, "TWLK_penSegmentStart");
            Scribe_Collections.Look(ref hitIds, "TWLK_penHitIds", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (hitIds == null) hitIds = new List<int>();
                // Old in-flight saves have no continuation state: retain their
                // remaining native flight, but never grant a new full-range shot.
                if (!initialized)
                {
                    Vector3 current = base.ExactPosition.Yto0();
                    InitializeSnapshot();
                    segmentStart = current;
                    capturedSpeed = (destination - current).MagnitudeHorizontal() / segmentTicks;
                    capturedRange = (destination - launchOrigin).MagnitudeHorizontal();
                }
                if (retentionVersion < CurrentRetentionVersion)
                {
                    // Legacy shots retain their saved damage/AP at this point;
                    // do not retroactively charge their previous penetrations.
                    // Only future successful continuations use today's Def.
                    InitializeRetention(def.GetModExtension<TWLK_PenetrationSettings>());
                }
                else
                {
                    damageRetainFactor = TWLK_PenetrationSettings.BoundedRetain(damageRetainFactor);
                    armorRetainFactor = TWLK_PenetrationSettings.BoundedRetain(armorRetainFactor);
                    if (!Finite(remainingDamage) || remainingDamage < 0f)
                        remainingDamage = Mathf.Max(0f, capturedDamage);
                }
            }
        }

        internal bool AlreadyHit(Thing thing) => thing != null && hitIds != null && hitIds.Contains(thing.thingIDNumber);
        internal bool HasRearExplosion => rearExplosion;

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            // Defer only the native Projectile.Impact destruction; external
            // shields and other destruction still remove this projectile.
            if (!TWLK_PenetrationImpactCapture.ShouldDeferDestroy(this)) base.Destroy(mode);
        }

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Map map = Map;
            if (map == null || Destroyed) return;
            if (!initialized) InitializeSnapshot();
            if (AlreadyHit(hitThing)) { Destroy(); return; }
            Vector3 contact = ContactPoint(hitThing);
            IntVec3 impactCell = hitThing?.Spawned == true ? hitThing.Position : contact.ToIntVec3();
            if (!impactCell.InBounds(map)) impactCell = Position;
            // Native large/offscreen tick intervals may already be past the
            // intercepted Thing. Place the next segment at the actual contact.
            segmentStart = contact;
            ticksToImpact = segmentTicks = Mathf.Max(1, segmentTicks);
            Position = impactCell;
            if (def.GetModExtension<TWLK_DirectImpactSettings>() != null &&
                (rearExplosion || def.GetModExtension<TWLK_PenetrationSettings>()?.contactExplosionBehind == true))
            {
                var suppression = new TWLK_Patch_Suppressive_Impact.ImpactState(this, hitThing, origin);
                try
                {
                    // Prediction is read-only and precedes damage/destruction. The
                    // contact hit and the one blast never exclude each other.
                    bool passed = rearExplosion && !blockedByShield && TWLK_APHEFuseUtility.CanPenetrate(this, hitThing);
                    TWLK_DirectImpact.Apply(this, hitThing, blockedByShield);
                    TWLK_APHEBurstUtility.Detonate(this, hitThing, passed, blockedByShield,
                        false, direction, map, impactCell);
                    TWLK_Patch_Suppressive_Impact.Postfix(this, suppression, equipment, launcher, blockedByShield);
                }
                finally { if (!Destroyed) Destroy(); }
                return;
            }
            // HEAT detonates at contact independently of armor penetration. The
            // current Def also corrects shells already in flight in older saves.
            if (def.GetModExtension<TWLK_PenetrationSettings>()?.contactExplosionBehind == true)
            {
                try { TWLK_HEATImpactUtility.Detonate(this, hitThing, blockedByShield, direction, map, impactCell); }
                finally { if (!Destroyed) Destroy(); }
                return;
            }
            if (rearExplosion)
            {
                // APHE/ATGM carry one blast damage budget. The fuse only chooses
                // its position; no full Bullet hit and no ignored direct victim.
                var suppression = new TWLK_Patch_Suppressive_Impact.ImpactState(this, hitThing, origin);
                try
                {
                    bool passed = !blockedByShield && TWLK_APHEFuseUtility.CanPenetrate(this, hitThing);
                    TWLK_APHEBurstUtility.Detonate(this, hitThing, passed, blockedByShield,
                        false, direction, map, impactCell);
                    // This branch skips Projectile.Impact, where the existing
                    // suppression hook normally runs. Preserve that one-shot
                    // launch snapshot without adding a Bullet damage call.
                    TWLK_Patch_Suppressive_Impact.Postfix(this, suppression, equipment, launcher, blockedByShield);
                }
                finally { if (!Destroyed) Destroy(); }
                return;
            }
            TWLK_PenetrationImpactCapture.Frame result;
            try
            {
                using (result = TWLK_PenetrationImpactCapture.Begin(this, hitThing))
                    base.Impact(blockedByShield ? null : hitThing, blockedByShield);
            }
            catch
            {
                Destroy();
                throw;
            }

            if (Destroyed) return;

            if (blockedByShield || hitThing == null || !result.Eligible || successfulPenetrations >= MaxPenetrations ||
                !Rand.Chance(Mathf.Clamp01(initialChance - chanceLoss * successfulPenetrations)))
            { Destroy(); return; }

            successfulPenetrations++;
            hitIds.Add(hitThing.thingIDNumber);
            Pawn pawn = hitThing as Pawn;
            if (pawn?.Corpse != null) hitIds.Add(pawn.Corpse.thingIDNumber);
            // The current target has already received the pre-loss snapshot.
            // HEAT contact bursts and APHE rear bursts returned above, so their
            // direct victims and explosion retain their existing equal values.
            if (!RetainAfterPenetration()) { Destroy(); return; }
            if (!ContinueFrom(contact, map)) Destroy();
        }

        private Vector3 ContactPoint(Thing hitThing)
        {
            Vector3 current = ExactPosition.Yto0();
            if (hitThing == null || !hitThing.Spawned || direction.sqrMagnitude < 0.5f) return current;
            float start = Vector3.Dot(segmentStart - launchOrigin, direction);
            float end = Vector3.Dot(destination - launchOrigin, direction);
            float target = Vector3.Dot(hitThing.TrueCenter().Yto0() - launchOrigin, direction);
            return launchOrigin + direction * Mathf.Clamp(target, start, Mathf.Max(start, end));
        }

        private bool ContinueFrom(Vector3 contact, Map map)
        {
            if (direction.sqrMagnitude < 0.5f || !Finite(capturedSpeed) || capturedSpeed <= 0f) return false;
            float limit = capturedRange;
            // Clip the ray inside the map; native out-of-bounds destruction must
            // not skip the last in-map stretch during a large tick interval.
            if (direction.x > 0.00001f) limit = Mathf.Min(limit, (map.Size.x - 0.01f - launchOrigin.x) / direction.x);
            if (direction.x < -0.00001f) limit = Mathf.Min(limit, (0.01f - launchOrigin.x) / direction.x);
            if (direction.z > 0.00001f) limit = Mathf.Min(limit, (map.Size.z - 0.01f - launchOrigin.z) / direction.z);
            if (direction.z < -0.00001f) limit = Mathf.Min(limit, (0.01f - launchOrigin.z) / direction.z);
            float progress = Vector3.Dot(contact - launchOrigin, direction) + 0.02f;
            if (limit - progress <= 0.02f) return false;
            segmentStart = launchOrigin + direction * progress;
            // Keep native origin at the original launch. Resetting it would
            // grant a fresh near-shooter interception exemption after each hit.
            destination = launchOrigin + direction * limit;
            usedTarget = new LocalTargetInfo(destination.ToIntVec3());
            ticksToImpact = segmentTicks = Mathf.Max(1, Mathf.CeilToInt((limit - progress) / capturedSpeed));
            lifetime = ticksToImpact;
            landed = false;
            TWLK_ProjectileShotState.SetFlightTicks(this, segmentTicks);
            Position = segmentStart.ToIntVec3();
            return true;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    [HarmonyPatch(typeof(Projectile), "CanHit")]
    internal static class TWLK_PenetrationAlreadyHitFilter
    {
        private static bool Prefix(Projectile __instance, Thing __0, ref bool __result)
        {
            var penetrating = __instance as Projectile_TWLK_Penetrating;
            if (penetrating == null || !penetrating.AlreadyHit(__0)) return true;
            __result = false;
            return false;
        }
    }
}
