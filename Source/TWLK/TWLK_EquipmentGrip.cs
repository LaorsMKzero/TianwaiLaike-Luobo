using UnityEngine;
using Verse;

namespace TWLK
{
    internal static class TWLK_EquipmentGrip
    {
        // Match the actual DrawEquipmentAiming rotation, including the strict flip
        // boundaries. This is an art-canvas correction, never a pawn altitude shift.
        internal static Vector3 Correction(Thing weapon, float aimAngle)
        {
            var props = weapon?.def?.GetCompProperties<CompProperties_TWLK_SingleShotFireModes>();
            if (props == null || props.equipmentGrip.x < 0f || props.equipmentGrip.y < 0f)
                return Vector3.zero;
            // Author-selected poses: Tiantu keeps the original equipment origin;
            // Miho and other wearers retain the calibrated rear-grip placement.
            // Drawing and muzzle/casing geometry share this same decision.
            var wearer = (weapon.ParentHolder as Pawn_EquipmentTracker)?.pawn;
            if (wearer?.def?.defName == "TWLK_Tiantu")
                return Vector3.zero;
            Vector2 size = weapon.def.graphicData.drawSize;
            Vector3 local = new Vector3(props.equipmentGripTarget.x - (props.equipmentGrip.x - .5f) * size.x,
                0f, props.equipmentGripTarget.y - (.5f - props.equipmentGrip.y) * size.y);
            bool flipped = aimAngle > 200f && aimAngle < 340f;
            if (flipped) local.x = -local.x;
            float rotation = aimAngle - 90f + (flipped ? -180f - weapon.def.equippedAngleOffset : weapon.def.equippedAngleOffset);
            return Quaternion.AngleAxis(rotation, Vector3.up) * local;
        }
    }
}
