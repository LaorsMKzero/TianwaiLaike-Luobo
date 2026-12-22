using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // RunAndGun scans Goto targets only every ten ticks. Our suppressive verbs
    // intentionally use one-shot bursts: continue their existing cooldown /
    // warmup chain rather than returning to that scan after every bullet.
    // The suppression-effects setting controls impact debuffs, not this mode.
    [HarmonyPatch]
    public static class TWLK_RunAndGunSuppressiveCompat
    {
        private static MethodInfo expireTarget;
        private static Type compType;
        private static Func<ThingComp, bool> enabled;
        private static Func<int, LocalTargetInfo, Verb, Stance> warmup;

        [HarmonyPrepare]
        public static bool Prepare()
        {
            if (!ModsConfig.IsActive("MemeGoddess.RunAndGun")) return false;
            expireTarget = Bind();
            return expireTarget != null;
        }

        public static IEnumerable<MethodBase> TargetMethods()
        {
            if (expireTarget != null) yield return expireTarget;
        }

        private static MethodInfo Bind()
        {
            try
            {
                Type cooldownType = AccessTools.TypeByName("RunAndGun.Stance_RunAndGun_Cooldown");
                Type warmupType = AccessTools.TypeByName("RunAndGun.Stance_RunAndGun");
                compType = AccessTools.TypeByName("RunAndGun.CompRunAndGun");
                MethodInfo flag = compType == null ? null : AccessTools.PropertyGetter(compType, "isEnabled");
                ConstructorInfo constructor = warmupType == null ? null : AccessTools.Constructor(
                    warmupType, new[] { typeof(int), typeof(LocalTargetInfo), typeof(Verb) });
                MethodInfo expire = cooldownType == null ? null : AccessTools.DeclaredMethod(cooldownType, "Expire");
                if (compType == null || flag?.ReturnType != typeof(bool) || constructor == null || expire == null ||
                    !typeof(Stance_Cooldown).IsAssignableFrom(cooldownType) ||
                    !typeof(Stance_Warmup).IsAssignableFrom(warmupType))
                {
                    Log.WarningOnce("[TWLK] RunAndGun optional suppressive adapter: expected Continued stance API unavailable; original behavior retained.", 168031601);
                    return null;
                }
                var comp = Expression.Parameter(typeof(ThingComp), "comp");
                enabled = Expression.Lambda<Func<ThingComp, bool>>(
                    Expression.Call(Expression.Convert(comp, compType), flag), comp).Compile();
                var ticks = Expression.Parameter(typeof(int), "ticks");
                var target = Expression.Parameter(typeof(LocalTargetInfo), "target");
                var verb = Expression.Parameter(typeof(Verb), "verb");
                warmup = Expression.Lambda<Func<int, LocalTargetInfo, Verb, Stance>>(
                    Expression.Convert(Expression.New(constructor, ticks, target, verb), typeof(Stance)),
                    ticks, target, verb).Compile();
                return expire;
            }
            catch (Exception ex)
            {
                Log.WarningOnce("[TWLK] RunAndGun optional suppressive adapter unavailable; original behavior retained. " + ex.GetType().Name, 168031602);
                return null;
            }
        }

        public static bool Prefix(Stance_Cooldown __instance)
        {
            Verb verb = __instance?.verb;
            if (!(verb is Verb_TWLK_SuppressiveSingleShot) && !(verb is Verb_TWLK_AutocannonSuppressive)) return true;
            try
            {
                Pawn pawn = verb.CasterPawn;
                if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed || pawn.IsBurning() ||
                    pawn.pather?.Moving != true || pawn.CurJobDef != JobDefOf.Goto ||
                    (!pawn.Drafted && pawn.IsColonist) || pawn.drafter?.FireAtWill == false ||
                    pawn.stances?.curStance != __instance || pawn.stances.stunner?.Stunned == true ||
                    verb.state != VerbState.Idle || verb.Bursting ||
                    !TWLK_WeaponSwapSafety.IsVerbEquipmentValid(verb) || warmup == null || !Enabled(pawn)) return true;

                ThingWithComps equipment = verb.EquipmentSource;
                ITWLK_FireModeWeapon mode = TWLK_ModularWeaponUtility.InterfaceFor<ITWLK_FireModeWeapon>(equipment);
                if (mode == null || !mode.IsActiveVerb(verb) || !verb.Available()) return true;
                var rifle = equipment.TryGetComp<Comp_TWLK_SingleShotFireModes>();
                var cannon = equipment.TryGetComp<Comp_TWLK_Autocannon>();
                if (rifle != null ? rifle.IsReloading || rifle.AmmoCount <= 0 : cannon == null || !cannon.HasAmmoForNextShot()) return true;

                LocalTargetInfo target = __instance.focusTarg;
                if (!verb.CurrentTarget.IsValid || verb.CurrentTarget != target ||
                    !target.IsValid || !target.HasThing || target.Thing.Destroyed || !target.Thing.Spawned ||
                    target.Thing.Map != pawn.Map || !pawn.HostileTo(target.Thing) ||
                    (target.Thing is Pawn victim && (victim.Dead || victim.Downed)) || !verb.CanHitTarget(target)) return true;

                int ticks = Mathf.Max(1, (verb.WarmupTime * pawn.GetStatValue(StatDefOf.AimingDelayFactor)).SecondsToTicks());
                pawn.stances.SetStance(warmup(ticks, target, verb));
                return false;
            }
            catch (Exception ex)
            {
                // A changed optional API must not interrupt the original stance expiry.
                Log.WarningOnce("[TWLK] RunAndGun suppressive continuation failed; original behavior retained. " + ex.GetType().Name, 168031603);
                return true;
            }
        }

        private static bool Enabled(Pawn pawn)
        {
            if (compType == null || enabled == null) return false;
            var comps = pawn.AllComps;
            for (int i = 0; i < comps.Count; i++)
                if (compType.IsInstanceOfType(comps[i]) && enabled(comps[i])) return true;
            return false;
        }
    }
}
