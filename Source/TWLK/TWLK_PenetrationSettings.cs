using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TWLK
{
    public sealed class TWLK_PenetrationSettings : DefModExtension
    {
        public float chance;
        public float chanceLoss;
        public bool rearExplosion;
        public bool contactExplosionBehind;
        // Fractions of the remaining launch snapshot kept after a successful
        // random continuation. Unspecified ammunition preserves its old values.
        public float damageRetain = 1f;
        public float armorPenetrationRetain = 1f;

        internal static float BoundedRetain(float value) =>
            float.IsNaN(value) || float.IsInfinity(value) ? 1f : Mathf.Clamp01(value);

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (float.IsNaN(damageRetain) || float.IsInfinity(damageRetain) || damageRetain < 0f || damageRetain > 1f)
                yield return "TWLK damageRetain must be finite and between 0 and 1.";
            if (float.IsNaN(armorPenetrationRetain) || float.IsInfinity(armorPenetrationRetain) || armorPenetrationRetain < 0f || armorPenetrationRetain > 1f)
                yield return "TWLK armorPenetrationRetain must be finite and between 0 and 1.";
        }

        public float ChanceAfter(int successfulPenetrations)
        {
            return Mathf.Clamp01(chance - chanceLoss * Mathf.Max(0, successfulPenetrations));
        }
    }
}
