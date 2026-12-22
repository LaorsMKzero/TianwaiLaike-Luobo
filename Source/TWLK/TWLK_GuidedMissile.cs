using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Only the guided ammo ThingDef opts into this class. Damage, armor, shields,
    // shot snapshots and FieldHEAT rear detonation remain the existing pipeline.
    public class Projectile_TWLK_GuidedMissile : Projectile_TWLK_Penetrating
    {
        // Steering must run every game tick even offscreen: vanilla Thing batches
        // TickInterval up to 15 ticks by camera distance, which delays target loss.
        protected override int MaxTickIntervalRate => 1;
        private Thing guidanceTarget;
        private bool guidanceInitialized, guidanceLost;
        private float remainingDistance, flightSpeed;
        private Vector3 aimOffset, lastHeading;

        // The parent owns its interpolation/contact state. Updating that state
        // avoids a second competing position/damage implementation. Native origin
        // is NEVER rebased: near-shooter interception exemptions stay launch based.
        private static readonly AccessTools.FieldRef<Projectile_TWLK_Penetrating, Vector3> SegmentStart =
            AccessTools.FieldRefAccess<Projectile_TWLK_Penetrating, Vector3>("segmentStart");
        private static readonly AccessTools.FieldRef<Projectile_TWLK_Penetrating, Vector3> Direction =
            AccessTools.FieldRefAccess<Projectile_TWLK_Penetrating, Vector3>("direction");
        private static readonly AccessTools.FieldRef<Projectile_TWLK_Penetrating, Vector3> ContactOrigin =
            AccessTools.FieldRefAccess<Projectile_TWLK_Penetrating, Vector3>("launchOrigin");
        private static readonly AccessTools.FieldRef<Projectile_TWLK_Penetrating, int> SegmentTicks =
            AccessTools.FieldRefAccess<Projectile_TWLK_Penetrating, int>("segmentTicks");
        private static readonly AccessTools.FieldRef<Projectile_TWLK_Penetrating, float> CapturedRange =
            AccessTools.FieldRefAccess<Projectile_TWLK_Penetrating, float>("capturedRange");
        private static readonly AccessTools.FieldRef<Projectile_TWLK_Penetrating, float> CapturedSpeed =
            AccessTools.FieldRefAccess<Projectile_TWLK_Penetrating, float>("capturedSpeed");

        public override void Launch(Thing launcher, Vector3 origin, LocalTargetInfo usedTarget,
            LocalTargetInfo intendedTarget, ProjectileHitFlags hitFlags, bool preventFriendlyFire = false,
            Thing equipment = null, ThingDef targetCoverDef = null)
        {
            base.Launch(launcher, origin, usedTarget, intendedTarget, hitFlags,
                preventFriendlyFire, equipment, targetCoverDef);
            guidanceTarget = intendedTarget.Thing;
            remainingDistance = Mathf.Max(0f, CapturedRange(this));
            flightSpeed = CapturedSpeed(this);
            lastHeading = (destination - origin).Yto0().normalized;
            // Preserve the native launch miss/cover offset instead of converting
            // every failed accuracy roll to an unavoidable intended-target hit.
            // Cell misses can still steer with this unchanged offset; explicit other-Thing hits remain ballistic.
            aimOffset = guidanceTarget != null
                ? destination.Yto0() - guidanceTarget.TrueCenter().Yto0() : Vector3.zero;
            guidanceLost = guidanceTarget == null || (usedTarget.HasThing && !ReferenceEquals(usedTarget.Thing, guidanceTarget));
            // An explicit cover/intercept Thing keeps the original native destination/usedTarget.
            guidanceInitialized = !guidanceLost;
        }

        protected override void TickInterval(int delta)
        {
            if (!guidanceInitialized) { base.TickInterval(delta); return; }
            // Each native collision sweep sees only one straight segment, even
            // when 1.7 batches an offscreen interval. No teleport through corners.
            for (int i = 0; i < delta && !Destroyed && Spawned; i++)
            {
                Vector3 before = ExactPosition.Yto0();
                if (remainingDistance <= 0.0001f || !Finite(flightSpeed) || flightSpeed <= 0f)
                { Destroy(); return; }
                if (!guidanceLost && (guidanceTarget == null || guidanceTarget.Destroyed ||
                    !guidanceTarget.Spawned || guidanceTarget.Map != Map ||
                    (guidanceTarget is Pawn pawn && pawn.Dead))) guidanceLost = true;
                if (!guidanceLost)
                {
                    Vector3 aim = guidanceTarget.TrueCenter().Yto0() + aimOffset;
                    Vector3 deltaAim = aim - before;
                    float distance = deltaAim.MagnitudeHorizontal();
                    if (distance > 0.0001f)
                    {
                        lastHeading = deltaAim.normalized;
                        SetSegment(before, Mathf.Min(distance, remainingDistance),
                            distance <= remainingDistance);
                    }
                    else SetSegment(before, 0f, true);
                }
                else
                {
                    // Keep the last heading; never reacquire another pawn and
                    // never extend the finite launch-time path-length budget.
                    SetSegment(before, remainingDistance, false);
                }
                // Clip before spending a final partial tick, not after collision.
                if ((destination - before).MagnitudeHorizontal() > remainingDistance)
                    SetSegment(before, remainingDistance, false);
                base.TickInterval(1);
                if (!Destroyed) remainingDistance = Mathf.Max(0f,
                    remainingDistance - (ExactPosition.Yto0() - before).MagnitudeHorizontal());
            }
        }

        private void SetSegment(Vector3 start, float length, bool reachesOriginalTarget)
        {
            destination = start + lastHeading * length;
            SegmentStart(this) = start;
            ContactOrigin(this) = start;
            Direction(this) = lastHeading;
            CapturedRange(this) = remainingDistance;
            ticksToImpact = SegmentTicks(this) = Mathf.Max(1, Mathf.CeilToInt(length / flightSpeed));
            // Parent continuation, if configured, uses the same captured speed.
            // FieldHEAT rearExplosion normally terminates at the first impact.
            CapturedSpeed(this) = flightSpeed;
            lifetime = ticksToImpact;
            usedTarget = reachesOriginalTarget && !guidanceLost
                ? new LocalTargetInfo(guidanceTarget) : new LocalTargetInfo(destination.ToIntVec3());
            TWLK_ProjectileShotState.SetFlightTicks(this, ticksToImpact);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref guidanceTarget, "TWLK_guidanceOriginalTarget");
            Scribe_Values.Look(ref guidanceInitialized, "TWLK_guidanceInitialized", false);
            Scribe_Values.Look(ref guidanceLost, "TWLK_guidanceLost", false);
            Scribe_Values.Look(ref remainingDistance, "TWLK_guidanceRemainingDistance", 0f);
            Scribe_Values.Look(ref flightSpeed, "TWLK_guidanceSpeed", 0f);
            Scribe_Values.Look(ref aimOffset, "TWLK_guidanceAimOffset");
            Scribe_Values.Look(ref lastHeading, "TWLK_guidanceHeading");
            // An older save without guidance state keeps its saved native flight;
            // it is never granted a new target/range/snapshot on load.
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
