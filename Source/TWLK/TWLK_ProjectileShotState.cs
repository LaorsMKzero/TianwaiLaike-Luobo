using System.Runtime.CompilerServices;
using HarmonyLib;
using Verse;

namespace TWLK
{
    // Weak keys let destroyed projectiles go away without a global cleanup sweep.
    // Save values rather than weapon references: swapping/destroying/reconfiguring
    // the weapon must not change a projectile already in flight.
    internal static class TWLK_ProjectileShotState
    {
        internal sealed class Shot
        {
            internal float ArmorFactor = 1f;
            internal float DamageFactor = 1f, EffectSpeedFactor = 1f;
            internal bool Suppressive;
            internal bool SuppressionApplied;
            internal int FlightTicks;
        }

        private static readonly ConditionalWeakTable<Projectile, Shot> Shots =
            new ConditionalWeakTable<Projectile, Shot>();

        internal static void Capture(Projectile projectile, Thing equipment)
        {
            Shots.Remove(projectile);
            ThingWithComps weapon = equipment as ThingWithComps;
            var armor = TWLK_ModularWeaponUtility.InterfaceFor<ITWLK_ArmorPenetrationModifier>(weapon);
            var rifle = weapon?.GetComp<Comp_TWLK_SingleShotFireModes>();
            var cannon = weapon?.GetComp<Comp_TWLK_Autocannon>();
            Verb firingVerb = TWLK_Patch_Autocannon_ShotContext.ActiveVerb;
            var effects = TWLK_WeaponEffects.Evaluate(weapon, firingVerb);
            if (armor == null && rifle == null && cannon == null && effects.ArmorPenetration == 1f && effects.Damage == 1f && effects.ProjectileSpeed == 1f) return;

            // A burst keeps firing through its original Verb after the gizmo changes
            // the selected mode. The shot context identifies the Verb that actually
            // launched this projectile; the component is only a fallback for old
            // saves and launches outside a normal burst.
            bool suppressive = firingVerb != null &&
                ReferenceEquals(firingVerb.EquipmentSource, weapon)
                    ? firingVerb is Verb_TWLK_SuppressiveSingleShot ||
                        firingVerb is Verb_TWLK_AutocannonSuppressive
                    : rifle != null
                        ? rifle.CurrentFireMode == TWLK_SingleShotFireMode.Suppressive
                        : cannon != null && cannon.fireMode == TWLK_AutocannonFireMode.Suppressive;

            Shots.Add(projectile, new Shot
            {
                ArmorFactor = (armor?.ArmorPenetrationFactor ?? 1f) * effects.ArmorPenetration,
                DamageFactor = effects.Damage, EffectSpeedFactor = effects.ProjectileSpeed,
                Suppressive = !(projectile is Projectile_TWLK_HEVTFragment) &&
                    cannon?.CurrentAmmo?.defName != "TWLK_Ammo_Shot" && suppressive
            });
        }

        internal static bool TryGet(Projectile projectile, out Shot shot)
        { shot = null; return projectile != null && Shots.TryGetValue(projectile, out shot); }

        internal static Shot Get(Projectile projectile, Thing equipment)
        {
            if (!Shots.TryGetValue(projectile, out Shot shot))
            {
                // Legacy saves have no launch snapshot. Recover once from the
                // projectile's saved weapon, never the shooter's current primary.
                Capture(projectile, equipment);
                Shots.TryGetValue(projectile, out shot);
            }
            return shot;
        }

        internal static void SetFlightTicks(Projectile projectile, int ticks)
        {
            Shot shot = Shots.GetValue(projectile, _ => new Shot());
            shot.FlightTicks = ticks;
        }

        internal static bool TryFlightTicks(Projectile projectile, out int ticks)
        {
            ticks = Shots.TryGetValue(projectile, out Shot shot) ? shot.FlightTicks : 0;
            return ticks > 0;
        }

        internal static void ExposeData(Projectile projectile, Thing equipment)
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                Get(projectile, equipment);
                return;
            }
            if (Scribe.mode != LoadSaveMode.Saving && Scribe.mode != LoadSaveMode.LoadingVars) return;

            Shot shot = Scribe.mode == LoadSaveMode.Saving ? Get(projectile, equipment) : null;
            bool captured = shot != null;
            float armorFactor = shot?.ArmorFactor ?? 1f;
            float damageFactor = shot?.DamageFactor ?? 1f, speedFactor = shot?.EffectSpeedFactor ?? 1f;
            bool suppressive = shot?.Suppressive ?? false;
            bool suppressionApplied = shot?.SuppressionApplied ?? false;
            int flightTicks = shot?.FlightTicks ?? 0;
            Scribe_Values.Look(ref captured, "TWLK_shotCaptured", false);
            Scribe_Values.Look(ref armorFactor, "TWLK_shotArmorFactor", 1f);
            Scribe_Values.Look(ref damageFactor, "TWLK_shotDamageFactor", 1f);
            Scribe_Values.Look(ref speedFactor, "TWLK_shotEffectSpeedFactor", 1f);
            Scribe_Values.Look(ref suppressive, "TWLK_shotSuppressive", false);
            Scribe_Values.Look(ref suppressionApplied, "TWLK_shotSuppressionApplied", false);
            Scribe_Values.Look(ref flightTicks, "TWLK_shotFlightTicks", 0);
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                Shots.Remove(projectile);
                if (captured)
                    Shots.Add(projectile, new Shot { ArmorFactor = armorFactor, DamageFactor = damageFactor, EffectSpeedFactor = speedFactor, Suppressive = suppressive,
                        SuppressionApplied = suppressionApplied, FlightTicks = flightTicks });
            }
        }
    }

    [HarmonyPatch(typeof(Projectile), "get_StartingTicksToImpact")]
    public static class TWLK_Patch_ProjectileFlightTicks
    {
        public static bool Prefix(Projectile __instance, ref float __result)
        {
            if (!TWLK_ProjectileShotState.TryFlightTicks(__instance, out int ticks)) return true;
            __result = ticks;
            return false;
        }
    }

    [HarmonyPatch(typeof(Projectile), nameof(Projectile.ExposeData))]
    public static class TWLK_Patch_ProjectileShotState_ExposeData
    {
        public static void Postfix(Projectile __instance, Thing ___equipment) =>
            TWLK_ProjectileShotState.ExposeData(__instance, ___equipment);
    }
}
