using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TWLK
{
    public sealed class CompProperties_TWLK_FieldAttachmentEffects : CompProperties
    {
        public CompProperties_TWLK_FieldAttachmentEffects() { compClass = typeof(Comp_TWLK_FieldAttachmentEffects); }
    }

    // An optional composable effect, never another firing/ammo owner. Lighting
    // is sampled where the target stands; the complete shot effect is frozen
    // by the existing projectile snapshot pipeline.
    public sealed class Comp_TWLK_FieldAttachmentEffects : ThingComp, ITWLK_WeaponEffectProvider, ITWLK_WeaponPreviewEffects
    {
        public string EffectId => "TWLK.FieldAttachmentLighting";
        public int Priority => 100;
        public TWLK_WeaponEffect EffectsFor(Verb verb) => Resolve(verb, null);
        public TWLK_WeaponEffect EffectsForPreview(Verb verb, TWLK_ModificationRequest draft) => Resolve(verb, draft);
        private TWLK_WeaponEffect Resolve(Verb verb, TWLK_ModificationRequest draft)
        {
            var rifle = parent.GetComp<Comp_TWLK_SingleShotFireModes>();
            var cannon = parent.GetComp<Comp_TWLK_Autocannon>();
            if (rifle == null && cannon == null) return TWLK_WeaponEffect.Identity;
            string sight = draft != null ? draft.AttachmentFor("Sight") : rifle != null ? rifle.sightAttachment : cannon.sightAttachment;
            string grip = draft != null ? draft.AttachmentFor("Grip") : rifle != null ? rifle.gripAttachment : cannon.gripAttachment;
            string special = draft != null ? draft.AttachmentFor("Special") : rifle != null ? rifle.specialAttachment : cannon.specialAttachment;
            // Static optical reach must work without a map or darkness and in
            // drafts. Only this provider adds Sight range, exactly once.
            float sightRange = TWLK_ExtensionRegistry.Attachment(sight)?.effects?.range ?? 0f;
            var staticEffect = new TWLK_WeaponEffect(rangeOffset: sightRange);
            if ((TWLK_ExtensionRegistry.Attachment(sight)?.nightAccuracy ?? 1f) == 1f &&
                (TWLK_ExtensionRegistry.Attachment(grip)?.nightAccuracy ?? 1f) == 1f &&
                (TWLK_ExtensionRegistry.Attachment(special)?.nightAccuracy ?? 1f) == 1f)
                return staticEffect;
            var wearer = (parent.ParentHolder as Pawn_EquipmentTracker)?.pawn;
            var shooter = verb?.Caster ?? wearer;
            Map map = shooter?.Map;
            if (map == null) return staticEffect;
            IntVec3 cell = verb?.CurrentTarget.IsValid == true ? verb.CurrentTarget.Cell : shooter.Position;
            if (!cell.InBounds(map)) cell = shooter.Position;
            float darkness = Mathf.Clamp01((.5f - map.glowGrid.GroundGlowAt(cell)) / .5f);
            float distance = cell.DistanceTo(shooter.Position);
            return new TWLK_WeaponEffect(rangeOffset: sightRange,
                accuracy: LightingFactor(new[] { sight, grip, special }, darkness, distance));
        }
        public static float LightingFactor(IEnumerable<string> parts, float darkness, float distance)
        {
            float result = 1f;
            foreach (string id in parts)
            {
                var part = TWLK_ExtensionRegistry.Attachment(id);
                if (part == null || (part.nightMaxRange > 0 && distance > part.nightMaxRange)) continue;
                result *= Mathf.Lerp(1f, part.nightAccuracy, Mathf.Clamp01(darkness));
            }
            return result;
        }
    }
}
