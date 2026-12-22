using UnityEngine;
using Verse;
using RimWorld;

namespace TWLK
{
    // Coordinates normalized to 1024 per axis, measured on each author canvas.
    // No alpha bounds/texture reads in the firing path. Keep in sync with the art.
    internal static class TWLK_WeaponMuzzleGeometry
    {
        public static bool TryWorldPosition(Pawn pawn, ThingWithComps weapon, Vector3 target,
            Vector3 bodyOffset, bool casing, out Vector3 result)
        {
            result = Vector3.zero;
            if (pawn == null || weapon == null) return false;
            var rifle = weapon.GetComp<Comp_TWLK_SingleShotFireModes>();
            var cannon = weapon.GetComp<Comp_TWLK_Autocannon>();
            Vector2 point;
            if (cannon != null)
            {
                switch (cannon.barrelAttachment)
                {
                    case TWLK_AutocannonAttachmentUtility.ShortBarrelDefName: point = new Vector2(814, 529); break;
                    case TWLK_AutocannonAttachmentUtility.LongBarrelDefName: point = new Vector2(980, 529); break;
                    case TWLK_AutocannonAttachmentUtility.RapidFireBarrelDefName: point = new Vector2(913, 530); break;
                    default: point = new Vector2(899, 529); break;
                }
                if (casing) point = new Vector2(315, 525);
            }
            else if (rifle != null)
            {
                var extension = TWLK_ExtensionRegistry.WeaponProfile(rifle.AttachmentProfile);
                if (extension != null)
                {
                    float x = casing ? extension.casingX : extension.muzzleX;
                    float y = casing ? extension.casingY : extension.muzzleY;
                    if (x < 0f || y < 0f) return false;
                    point = new Vector2(x / extension.canvasWidth * 1024f, y / extension.canvasHeight * 1024f);
                }
                else
                switch (rifle.AttachmentProfile)
                {
                    case TWLK_WeaponAttachmentProfiles.BattleRifle:
                        switch (rifle.barrelAttachment)
                        {
                            case TWLK_BattleRifleAttachmentUtility.UltraShortBarrelDefName: point = new Vector2(766, 585); break;
                            case TWLK_BattleRifleAttachmentUtility.LongBarrelDefName: point = new Vector2(938, 583); break;
                            case TWLK_BattleRifleAttachmentUtility.SuppressorBarrelDefName: point = new Vector2(924, 585); break;
                            default: point = new Vector2(816, 583); break;
                        }
                        if (casing) point = new Vector2(385, 562);
                        break;
                    case TWLK_WeaponAttachmentProfiles.A55:
                        point = casing ? new Vector2(396, 487) : new Vector2(998, 523);
                        break;
                    case TWLK_WeaponAttachmentProfiles.AK55:
                        point = casing ? new Vector2(430, 558) : new Vector2(1018, 583);
                        break;
                    case TWLK_WeaponAttachmentProfiles.CombatMG:
                        switch (rifle.barrelAttachment)
                        {
                            case TWLK_WeaponAttachmentProfiles.MG_ShortBarrel: point = new Vector2(852, 517); break;
                            case TWLK_WeaponAttachmentProfiles.MG_LongBarrel: point = new Vector2(973, 516); break;
                            case TWLK_WeaponAttachmentProfiles.MG_Suppressor: point = new Vector2(915, 520); break;
                            default: point = new Vector2(917, 514); break;
                        }
                        if (casing) point = new Vector2(412, 501);
                        break;
                    case TWLK_WeaponAttachmentProfiles.ExtremeRookiePDW:
                    case TWLK_WeaponAttachmentProfiles.ExtremeRookieRifle:
                        if (!TWLK_ExtremeRookieAttachments.TryCanvasPoint(rifle.AttachmentProfile,
                            rifle.barrelAttachment, casing, out point)) return false;
                        break;
                    case TWLK_MilitiaPDW.Profile:
                        // TA100 receiver window, directly above its magazine.
                        // Its variable barrel endpoints retain their own helper.
                        point = casing ? new Vector2(400, 500) : new Vector2(
                            150f + (1564f + (TWLK_MilitiaPDW.TryGet(rifle.barrelAttachment, out var part) ? part.MuzzlePixels : 0f)) * .48f, 510.48f);
                        break;
                    default:
                        if (!TWLK_ExtremeServiceAttachments.TryCanvasPoint(rifle.AttachmentProfile, rifle.barrelAttachment, casing, out point)
                            && !TWLK_FreedomAttachments.TryCanvasPoint(rifle.AttachmentProfile, rifle.barrelAttachment, casing, out point)
                            && !TWLK_VolunteerAttachments.TryCanvasPoint(rifle.AttachmentProfile, rifle.barrelAttachment, casing, out point)
                            && !TWLK_MilitiaRifles.TryCanvasPoint(rifle.AttachmentProfile, rifle.barrelAttachment, casing, out point)) return false;
                        break;
                }
            }
            else return false;

            if (casing && rifle != null)
                point = TWLK_AuthorWeaponArt.Casing(rifle.AttachmentProfile, rifle.barrelAttachment, point);

            if (!casing && rifle != null && TWLK_MuzzleAttachments.TryPoint(rifle.AttachmentProfile,
                rifle.barrelAttachment, rifle.muzzleAttachment, out Vector2 muzzlePoint))
                point = TWLK_MuzzleAttachments.AdjustPoint(rifle.AttachmentProfile, muzzlePoint,
                    rifle.visualAdjustment?.muzzleX ?? 0, rifle.visualAdjustment?.muzzleY ?? 0);
            else if (!casing && cannon != null && TWLK_MuzzleAttachments.TryPoint("Autocannon",
                cannon.barrelAttachment, cannon.muzzleAttachment, out Vector2 cannonPoint))
                point = TWLK_MuzzleAttachments.AdjustPoint("Autocannon", cannonPoint,
                    cannon.visualAdjustment?.muzzleX ?? 0, cannon.visualAdjustment?.muzzleY ?? 0);

            // Match PawnRenderUtility's standing equipment transform, including
            // life-stage offset, native aim origin, flipped UV and recoil. This
            // works off screen and does not depend on a preceding render frame.
            EquipmentTransform(pawn, weapon, target, out float angle, out bool flip,
                out float rotation, out Vector3 recoil);
            var stage = pawn.ageTracker.CurLifeStage;
            Vector3 origin = pawn.DrawPos + stage.bodyDrawOffset + bodyOffset +
                new Vector3(0, 0, .4f + weapon.def.equippedDistanceOffset).RotatedBy(angle) * stage.equipmentDrawDistanceFactor;
            origin += recoil;
            origin += TWLK_EquipmentGrip.Correction(weapon, angle);
            Vector2 size = cannon != null ? Vector2.one * TWLK_AutocannonDraw.WeaponDrawSize : weapon.def.graphicData.drawSize;
            Vector3 local = new Vector3((point.x / 1024f - .5f) * size.x,
                0, (.5f - point.y / 1024f) * size.y);
            if (flip) local.x = -local.x;
            result = origin + Quaternion.AngleAxis(rotation, Vector3.up) * local;
            result.y = pawn.DrawPos.y;
            return true;
        }

        public static bool TryCasingEjectionDirection(Pawn pawn, ThingWithComps weapon,
            Vector3 target, out Vector3 direction)
        {
            direction = Vector3.zero;
            if (pawn == null || weapon == null ||
                (weapon.GetComp<Comp_TWLK_SingleShotFireModes>() == null &&
                 weapon.GetComp<Comp_TWLK_Autocannon>() == null)) return false;
            EquipmentTransform(pawn, weapon, target, out _, out _, out float rotation, out _);
            // Above the magazine in the source art is local +Z. Mirroring flips
            // the bore axis only; applying the actual equipment rotation keeps
            // the ejection fan on the receiver's upper side in every direction.
            direction = Quaternion.AngleAxis(rotation, Vector3.up) * Vector3.forward;
            return true;
        }

        private static void EquipmentTransform(Pawn pawn, ThingWithComps weapon, Vector3 target,
            out float angle, out bool flip, out float rotation, out Vector3 recoil)
        {
            Vector3 delta = target - pawn.DrawPos; delta.y = 0;
            angle = delta.sqrMagnitude > .0001f ? delta.AngleFlat() : pawn.Rotation.AsAngle;
            var verb = pawn.CurrentEffectiveVerb;
            if (verb != null && verb.AimAngleOverride.HasValue) angle = verb.AimAngleOverride.Value;
            flip = angle > 200f && angle < 340f;
            rotation = angle - 90f + (flip ? -180f - weapon.def.equippedAngleOffset : weapon.def.equippedAngleOffset);
            recoil = Vector3.zero;
            var eq = weapon.GetComp<CompEquippable>();
            if (eq != null)
            {
                EquipmentUtility.Recoil(weapon.def, EquipmentUtility.GetRecoilVerb(eq.AllVerbs),
                    out recoil, out float turn, angle);
                rotation += turn;
            }
        }
    }
}
