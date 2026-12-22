using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Presentation-only configuration for the isolated reserved weapons. The
    // modular guns use CompProperties_TWLK_SingleShotFireModes for the held-body
    // offset; this class exposes only the same ITWLK_WeaponPresentation inputs
    // (no ammo, attachment, fire-mode or gizmo behaviour) so a plain ThingDef can
    // be rendered exactly where the weapon belongs on the pawn.
    public class CompProperties_TWLK_ReservedWeaponPresentation : CompProperties
    {
        public Vector3 equipmentDrawOffset = new Vector3(0.08f, 0f, 0.12f);
        public bool useDirectionalBodyOffsets = true;
        public Vector3 bodyOffset = Vector3.zero;
        public Vector3 bodyOffsetNorth = Vector3.zero;
        public Vector3 bodyOffsetSouth = Vector3.zero;
        public Vector3 bodyOffsetEast = Vector3.zero;
        public Vector3 bodyOffsetWest = Vector3.zero;

        public CompProperties_TWLK_ReservedWeaponPresentation()
        {
            compClass = typeof(Comp_TWLK_ReservedWeaponPresentation);
        }
    }

    public class Comp_TWLK_ReservedWeaponPresentation : ThingComp, ITWLK_WeaponPresentation
    {
        private CompProperties_TWLK_ReservedWeaponPresentation Props =>
            (CompProperties_TWLK_ReservedWeaponPresentation)props;

        private static readonly IEnumerable<Gizmo> NoGizmos = new Gizmo[0];

        Vector3 ITWLK_WeaponPresentation.EquipmentDrawOffset => HeldOffset;

        Vector3 ITWLK_WeaponPresentation.AimPieOffset(Thing shooter) => HeldOffset;

        IEnumerable<Gizmo> ITWLK_WeaponPresentation.EquippedGizmos => NoGizmos;

        // Same composition as the modular guns: equipmentDrawOffset + the
        // facing-specific body offset, resolved from the weapon's wearer.
        private Vector3 HeldOffset
        {
            get
            {
                Pawn wearer = (parent?.ParentHolder as Pawn_EquipmentTracker)?.pawn;
                if (!Props.useDirectionalBodyOffsets)
                {
                    return Props.equipmentDrawOffset + Props.bodyOffset;
                }

                Rot4 facing = wearer?.Rotation ?? Rot4.South;
                Vector3 body;
                if (facing == Rot4.North) body = Props.bodyOffsetNorth;
                else if (facing == Rot4.East) body = Props.bodyOffsetEast;
                else if (facing == Rot4.West) body = Props.bodyOffsetWest;
                else body = Props.bodyOffsetSouth;
                return Props.equipmentDrawOffset + body;
            }
        }
    }
}
