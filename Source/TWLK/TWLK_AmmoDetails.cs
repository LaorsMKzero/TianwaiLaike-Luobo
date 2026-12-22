using System.Text;
using UnityEngine;
using Verse;

namespace TWLK
{
    internal static class TWLK_AmmoDetails
    {
        private static void Line(StringBuilder sb, string key, params object[] args)
        { sb.AppendLine(); sb.Append(TWLK_Translation.Format(key, args)); }
        internal static void Append(StringBuilder sb, ThingDef projectile)
        {
            var pp = projectile.projectile;
            var contact = projectile.GetModExtension<TWLK_DirectImpactSettings>();
            var pen = projectile.GetModExtension<TWLK_PenetrationSettings>();
            if (contact != null)
                Line(sb, "TWLK_AmmoData_Contact", contact.damage, contact.armorPenetration.ToStringPercent("F0"));
            if (pp.explosionRadius > 0f)
            {
                Line(sb, "TWLK_AmmoData_Blast", pp.GetDamageAmount((Thing)null, null),
                    pp.GetArmorPenetration((Thing)null, null).ToStringPercent("F0"), pp.explosionRadius.ToString("0.##"));
                Line(sb, "TWLK_AmmoData_Center", TWLK_Translation.Get(pen?.rearExplosion == true
                    ? "TWLK_AmmoData_RearFuse" : "TWLK_AmmoData_ImpactCenter"));
                Line(sb, "TWLK_AmmoData_Falloff", TWLK_Translation.Get(pp.explosionDamageFalloff
                    ? "TWLK_AmmoData_FalloffYes" : "TWLK_AmmoData_FalloffNo"));
            }
            if (pen != null && pen.chance > 0f && !pen.rearExplosion && !pen.contactExplosionBehind)
            {
                Line(sb, "TWLK_AmmoData_PassChance", pen.chance.ToStringPercent("F0"));
                Line(sb, "TWLK_AmmoData_PassLoss", (pen.chanceLoss * 100f).ToString("0.##"));
                Line(sb, "TWLK_AmmoData_PassCondition");
                if (pen.damageRetain != 1f || pen.armorPenetrationRetain != 1f)
                    Line(sb, "TWLK_AmmoData_Retain", pen.damageRetain.ToStringPercent("F0"), pen.armorPenetrationRetain.ToStringPercent("F0"));
            }
            if (projectile.defName == "TWLK_Bullet_30mm_Shot")
                Line(sb, "TWLK_AmmoData_Canister", Verb_TWLK_Autocannon.CanisterPelletCount,
                    Verb_TWLK_Autocannon.CanisterSpreadAngleDegrees,
                    Verb_TWLK_Autocannon.CanisterMinSpreadRadius, Verb_TWLK_Autocannon.CanisterMaxSpreadRadius);
            if (typeof(Projectile_TWLK_GuidedMissile).IsAssignableFrom(projectile.thingClass))
                Line(sb, "TWLK_AmmoData_Guidance");
            if (typeof(Projectile_TWLK_HEVT).IsAssignableFrom(projectile.thingClass))
                Line(sb, "TWLK_AmmoData_Airburst");
        }
    }
}
