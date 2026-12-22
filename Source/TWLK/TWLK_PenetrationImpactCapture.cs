using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // Observes one real impact. It never invokes armor or damage a second time.
    internal static class TWLK_PenetrationImpactCapture
    {
        [ThreadStatic] private static Frame active;

        internal sealed class Frame : IDisposable
        {
            internal readonly Projectile Projectile;
            internal readonly Thing Target;
            internal readonly DamageDef OriginalDamageDef;
            internal readonly Frame Previous;
            internal int BaseImpactDepth;
            internal int DamageDepth;
            internal bool RootDamageActive;
            internal bool RootDamageClaimed;
            internal bool Disposed;
            internal bool ArmorObserved;
            internal bool ArmorFullyPenetrated;
            internal bool DamageResultObserved;
            internal float DamageDealt;

            internal Frame(Projectile projectile, Thing target, Frame previous)
            {
                Projectile = projectile;
                Target = target;
                OriginalDamageDef = projectile == null ? null : projectile.DamageDef;
                Previous = previous;
            }

            internal bool Eligible
            {
                get
                {
                    return DamageResultObserved && DamageDealt > 0f &&
                        (!(Target is Pawn) || (ArmorObserved && ArmorFullyPenetrated));
                }
            }

            public void Dispose()
            {
                if (Disposed) return;
                Disposed = true;
                // Normal using scopes are LIFO. Skipping a disposed parent also
                // makes exceptional/out-of-order cleanup unable to revive it.
                if (ReferenceEquals(active, this))
                {
                    active = Previous;
                    while (active != null && active.Disposed) active = active.Previous;
                }
            }
        }

        internal static Frame Begin(Projectile projectile, Thing target)
        {
            Frame frame = new Frame(projectile, target, active);
            active = frame;
            return frame;
        }

        internal static bool ShouldDeferDestroy(Projectile projectile)
        {
            Frame frame = active;
            return frame != null && !frame.Disposed &&
                ReferenceEquals(frame.Projectile, projectile) && frame.BaseImpactDepth > 0;
        }

        internal struct DamageCall
        {
            internal Frame Frame;
            internal bool Root;
        }

        [HarmonyPatch(typeof(Projectile), "Impact", new Type[] { typeof(Thing), typeof(bool) })]
        private static class BaseImpactScope
        {
            private static void Prefix(Projectile __instance, out Frame __state)
            {
                Frame frame = active;
                __state = frame != null && !frame.Disposed &&
                    ReferenceEquals(frame.Projectile, __instance) ? frame : null;
                if (__state != null) __state.BaseImpactDepth++;
            }

            private static Exception Finalizer(Exception __exception, Frame __state)
            {
                if (__state != null) __state.BaseImpactDepth--;
                return __exception;
            }
        }

        [HarmonyPatch(typeof(Thing), "TakeDamage", new Type[] { typeof(DamageInfo) })]
        private static class DamageScope
        {
            private static void Prefix(Thing __instance, DamageInfo __0, out DamageCall __state)
            {
                Frame frame = active;
                __state = default(DamageCall);
                if (frame == null || frame.Disposed) return;
                __state.Frame = frame;
                __state.Root = frame.DamageDepth == 0 && !frame.RootDamageClaimed &&
                    ReferenceEquals(frame.Target, __instance) &&
                    ReferenceEquals(__0.Def, frame.OriginalDamageDef);
                frame.DamageDepth++;
                if (__state.Root)
                {
                    frame.RootDamageClaimed = true;
                    frame.RootDamageActive = true;
                }
            }

            private static void Postfix(DamageWorker.DamageResult __result, DamageCall __state)
            {
                if (!__state.Root || __state.Frame == null || __result == null) return;
                __state.Frame.DamageResultObserved = true;
                __state.Frame.DamageDealt = __result.totalDamageDealt;
            }

            private static Exception Finalizer(Exception __exception, DamageCall __state)
            {
                if (__state.Frame != null)
                {
                    if (__state.Root)
                    {
                        __state.Frame.RootDamageActive = false;
                        if (__exception != null)
                        {
                            __state.Frame.DamageResultObserved = false;
                            __state.Frame.DamageDealt = 0f;
                        }
                    }
                    __state.Frame.DamageDepth--;
                }
                return __exception;
            }
        }

        internal struct ArmorCall
        {
            internal Frame Frame;
            internal float Amount;
        }

        [HarmonyPatch(typeof(ArmorUtility), "GetPostArmorDamage")]
        private static class ArmorObservation
        {
            private static void Prefix(Pawn __0, float __1, DamageDef __4, out ArmorCall __state)
            {
                __state = default(ArmorCall);
                Frame frame = active;
                if (frame == null || frame.Disposed || frame.ArmorObserved ||
                    !frame.RootDamageActive || frame.DamageDepth != 1 ||
                    !ReferenceEquals(frame.Target, __0) || __1 <= 0f ||
                    !ReferenceEquals(__4, frame.OriginalDamageDef) ||
                    __4 == null || __4.armorCategory != DamageArmorCategoryDefOf.Sharp) return;
                // Claim the first effective armor evaluation, not propagated
                // body-part injuries or later extra damage from the same hit.
                frame.ArmorObserved = true;
                __state.Frame = frame;
                __state.Amount = __1;
            }

            private static void Postfix(float __result, DamageDef __4, ArmorCall __state)
            {
                if (__state.Frame == null) return;
                __state.Frame.ArmorFullyPenetrated = __result == __state.Amount &&
                    __result > 0f && __4 != null &&
                    __4.armorCategory == DamageArmorCategoryDefOf.Sharp;
            }
        }
    }
}
