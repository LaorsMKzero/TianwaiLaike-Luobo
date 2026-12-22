using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace TWLK
{
    public static class TWLK_AmmoValidation
    {
        public static bool IsProjectile(ThingDef def) => def?.projectile != null &&
            def.thingClass != null && typeof(Projectile).IsAssignableFrom(def.thingClass);

        public static IEnumerable<string> WeaponErrors(ThingDef weapon, List<TWLK_AmmoDef> ammo, TWLK_AmmoCaliberDef caliber)
        {
            string owner = weapon?.modContentPack?.PackageId + "/" + weapon?.defName;
            if (ammo == null || ammo.Count == 0)
            {
                if (caliber != null) yield return "[TWLK] " + owner + ": ammo caliber has no compatibleAmmoDefs.";
                yield break; // Existing non-ammo weapons may continue using the verb's default projectile.
            }
            if (caliber == null) { yield return "[TWLK] " + owner + ": compatible ammo requires an ammoCaliber."; yield break; }
            var seen = new HashSet<TWLK_AmmoDef>();
            foreach (var choice in ammo)
            {
                if (choice == null) yield return "[TWLK] " + owner + ": null compatible ammo reference.";
                else if (!seen.Add(choice)) yield return "[TWLK] " + owner + ": duplicate compatible ammo " + choice.defName;
                else if (!IsProjectile(caliber.ProjectileFor(choice)))
                    yield return "[TWLK] " + owner + ": missing, invalid or ambiguous projectile mapping for " + choice.defName + " in " + caliber.defName;
            }
        }
    }
}
