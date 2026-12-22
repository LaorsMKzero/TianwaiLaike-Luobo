using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // ProjectileProperties continues to describe the one native area explosion.
    // Contact damage is a separate kinetic hit, with its own damage/AP budget.
    public sealed class TWLK_DirectImpactSettings : DefModExtension
    {
        public int damage;
        public float armorPenetration;
        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (damage <= 0 || float.IsNaN(armorPenetration) || float.IsInfinity(armorPenetration) || armorPenetration < 0f)
                yield return "Direct impact requires positive damage and finite nonnegative penetration.";
        }
    }

    internal static class TWLK_DirectImpact
    {
        private static readonly AccessTools.FieldRef<Projectile, QualityCategory> Quality =
            AccessTools.FieldRefAccess<Projectile, QualityCategory>("equipmentQuality");

        internal static float ArmorPenetration(Projectile shell)
        {
            var contact = shell.def.GetModExtension<TWLK_DirectImpactSettings>();
            if (contact == null) return shell.ArmorPenetration;
            float basis = shell.def.projectile.GetArmorPenetration((Thing)null, null);
            return contact.armorPenetration * (basis > 0f ? shell.ArmorPenetration / basis : 1f);
        }

        internal static void Apply(Projectile shell, Thing target, bool blockedByShield)
        {
            var contact = shell.def.GetModExtension<TWLK_DirectImpactSettings>();
            if (contact == null || blockedByShield || target == null || target.Destroyed) return;
            float basis = shell.def.projectile.GetDamageAmount((Thing)null, null);
            float amount = contact.damage * (basis > 0f ? shell.DamageAmount / basis : 1f);
            if (!(amount > 0f)) return;
            var entry = new BattleLogEntry_RangedImpact(shell.Launcher, target,
                shell.intendedTarget.Thing, shell.EquipmentDef, shell.def, null);
            Find.BattleLog.Add(entry);
            var info = new DamageInfo(DamageDefOf.Bullet, amount, ArmorPenetration(shell),
                shell.ExactRotation.eulerAngles.y, shell.Launcher, null, shell.EquipmentDef,
                DamageInfo.SourceCategory.ThingOrUnknown, shell.intendedTarget.Thing,
                !(shell.Launcher is Pawn pawn) || !pawn.Drafted);
            info.SetWeaponQuality(Quality(shell));
            target.TakeDamage(info).AssociateWithLog(entry);
            if (shell is Bullet bullet) (target as Pawn)?.stances?.stagger.Notify_BulletImpact(bullet);
        }
    }

    public class Projectile_TWLK_ImpactExplosive : Projectile_Explosive
    {
        private bool captured;
        private int capturedDamage;
        private float capturedArmorPenetration;

        public override int DamageAmount => captured ? capturedDamage : base.DamageAmount;
        public override float ArmorPenetration => captured ? capturedArmorPenetration : base.ArmorPenetration;

        public override void Launch(Thing launcher, Vector3 origin, LocalTargetInfo usedTarget,
            LocalTargetInfo intendedTarget, ProjectileHitFlags hitFlags, bool preventFriendlyFire = false,
            Thing equipment = null, ThingDef targetCoverDef = null)
        {
            base.Launch(launcher, origin, usedTarget, intendedTarget, hitFlags, preventFriendlyFire, equipment, targetCoverDef);
            CaptureDamage();
        }

        private void CaptureDamage()
        {
            // Native getters read the weapon's current quality. Preserve this
            // launch's fully adjusted values, as penetrating rounds already do.
            capturedDamage = base.DamageAmount;
            capturedArmorPenetration = base.ArmorPenetration;
            captured = true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref captured, "TWLK_impactExplosiveCaptured", false);
            Scribe_Values.Look(ref capturedDamage, "TWLK_impactExplosiveDamage", 0);
            Scribe_Values.Look(ref capturedArmorPenetration, "TWLK_impactExplosiveAP", 0f);
            // Older saves have no damage snapshot. Recover once after their
            // saved equipment references are resolved, without restarting flight.
            if (Scribe.mode == LoadSaveMode.PostLoadInit && !captured) CaptureDamage();
        }

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            TWLK_DirectImpact.Apply(this, hitThing, blockedByShield);
            base.Impact(hitThing, blockedByShield);
        }
    }
}
