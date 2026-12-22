using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK.ConventionalGripFix
{
    // New positioning is restricted to stationary equipment drawing.
    // The entry-version shared compensation is retained unchanged so moving,
    // aiming, firing and muzzle/casing geometry keep their existing positions.
    [StaticConstructorOnStartup]
    public static class TWLK_ConventionalGripFix
    {
        private static readonly ThingDef ReferenceWeapon = DefDatabase<ThingDef>.GetNamed("TWLK_Gun_ExtremeStandardRifle");
        private static readonly CompProperties_TWLK_SingleShotFireModes ReferenceProps = ReferenceWeapon.GetCompProperties<CompProperties_TWLK_SingleShotFireModes>();
        public const string HarmonyId = "laors.tianwailaike.standing-equipment-only";
        [ThreadStatic] private static Pawn standingPawn;
        private static readonly Vector3[] NativeOffsets = {
            ReadOffset("EqLocNorth"), ReadOffset("EqLocEast"),
            ReadOffset("EqLocSouth"), ReadOffset("EqLocWest")
        };

        static TWLK_ConventionalGripFix()
        {
            // Frozen entry-version behavior. Do not retune this shared path.
            new Harmony("laors.tianwailaike.conventional-grip-redo").Patch(
                AccessTools.Method("TWLK.TWLK_EquipmentGrip:Correction"),
                postfix: new HarmonyMethod(typeof(TWLK_ConventionalGripFix), nameof(Postfix)));
            var harmony = new Harmony(HarmonyId);
            harmony.Patch(AccessTools.Method(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAndApparelExtras)),
                prefix: new HarmonyMethod(typeof(TWLK_ConventionalGripFix), nameof(BeginDraw)),
                finalizer: new HarmonyMethod(typeof(TWLK_ConventionalGripFix), nameof(EndDraw)));
            harmony.Patch(AccessTools.Method(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawCarriedWeapon)),
                prefix: new HarmonyMethod(typeof(TWLK_ConventionalGripFix), nameof(DrawStandingWeapon)));
            harmony.Patch(AccessTools.Method(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAiming)),
                transpiler: new HarmonyMethod(typeof(TWLK_ConventionalGripFix), nameof(StandingAngleInstructions)));
        }

        private static Vector3 ReadOffset(string name) =>
            (Vector3)AccessTools.Field(typeof(PawnRenderUtility), name).GetValue(null);

        private static void BeginDraw(Pawn pawn, PawnRenderFlags flags, out Pawn __state)
        {
            __state = standingPawn;
            const PawnRenderFlags excluded = PawnRenderFlags.Portrait | PawnRenderFlags.Cache |
                PawnRenderFlags.Statue | PawnRenderFlags.StylingStation | PawnRenderFlags.NoBody;
            standingPawn = (flags & excluded) == 0 && IsStandingIdle(pawn) ? pawn : null;
        }

        private static Exception EndDraw(Exception __exception, Pawn __state)
        {
            standingPawn = __state;
            return __exception;
        }

        public static bool IsStandingIdle(Pawn pawn) =>
            pawn?.def?.defName == "TWLK_Tiantu" && pawn.Spawned && !pawn.Dead && !pawn.Downed &&
            pawn.Drafted && pawn.GetPosture() == PawnPosture.Standing &&
            pawn.stances?.curStance is Stance_Mobile && pawn.pather != null && !pawn.pather.Moving &&
            pawn.carryTracker?.CarriedThing == null;

        private static void DrawStandingWeapon(ThingWithComps weapon, ref Vector3 drawPos,
            Rot4 facing, float equipmentDrawDistanceFactor)
        {
            if (standingPawn == null || standingPawn.equipment?.Primary != weapon) return;
            if (TryStandingOffset(weapon, facing, equipmentDrawDistanceFactor, out Vector3 offset))
            {
                drawPos.x += offset.x;
                drawPos.z += offset.z;
            }
        }

        // Keep the natural tilt. UAG-9 uses a local stationary scale because
        // restoring its full canvas size made it visibly oversized.
        private static float StandingAngleDelta(ThingDef def, Rot4 facing) => 0f;

        private static float StandingScale(ThingDef def) =>
            def.defName == "TWLK_Gun_ExtremeRookiePDW" ? .72f : 1f;

        private static Vector3 SizeForStanding(Vector3 size) =>
            standingPawn?.equipment?.Primary is ThingWithComps weapon
                ? size * StandingScale(weapon.def) : size;

        // Keep the native flip decision based on the original aim angle. The
        // existing equipped-angle branch then mirrors the local tilt itself.
        private static float EquippedAngleForStanding(ThingDef def) =>
            def.equippedAngleOffset + (standingPawn?.equipment?.Primary?.def == def
                ? Math.Abs(StandingAngleDelta(def, standingPawn.Rotation)) : 0f);

        private static IEnumerable<CodeInstruction> StandingAngleInstructions(IEnumerable<CodeInstruction> instructions)
        {
            var field = AccessTools.Field(typeof(ThingDef), nameof(ThingDef.equippedAngleOffset));
            var replacement = AccessTools.Method(typeof(TWLK_ConventionalGripFix), nameof(EquippedAngleForStanding));
            var trs = AccessTools.Method(typeof(Matrix4x4), nameof(Matrix4x4.TRS),
                new[] { typeof(Vector3), typeof(Quaternion), typeof(Vector3) });
            var scale = AccessTools.Method(typeof(TWLK_ConventionalGripFix), nameof(SizeForStanding));
            int replaced = 0;
            bool scaled = false;
            foreach (var instruction in instructions)
            {
                if (instruction.LoadsField(field))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                    replaced++;
                }
                if (instruction.Calls(trs))
                {
                    yield return new CodeInstruction(OpCodes.Call, scale);
                    scaled = true;
                }
                yield return instruction;
            }
            if (replaced == 0 || !scaled) throw new InvalidOperationException("Standing pose: native angle/size branch was not found.");
        }

        public static bool TryStandingOffset(Thing weapon, Rot4 facing, float factor, out Vector3 offset)
        {
            offset = Vector3.zero;
            var pawn = (weapon?.ParentHolder as Pawn_EquipmentTracker)?.pawn;
            if (!IsStandingIdle(pawn)) return false;
            if (!TryGrip(weapon, out Vector2 grip)) return false;
            var comp = weapon.TryGetComp<Comp_TWLK_SingleShotFireModes>();
            var presentation = TWLK_ModularWeaponUtility.InterfaceFor<ITWLK_WeaponPresentation>(weapon as ThingWithComps);
            // Melee retains the native offset: the main presentation patch only
            // applies its body offset to firearms and the portable autocannon.
            Vector3 bodyOffset = comp != null ? comp.GunBodyOffset(pawn) :
                weapon.TryGetComp<Comp_TWLK_Autocannon>() != null && presentation != null ?
                presentation.EquipmentDrawOffset : Vector3.zero;
            float angle = facing == Rot4.West ? 217f : 143f;
            // Keep the rear grip within the left torso silhouette, matching the
            // author-approved XT14 / AM-400 reference. Do not push it outside.
            // This is only the stationary drawing target; other poses keep the
            // pre-existing shared compensation below.
            bool hasBaselineCorrection = TryCorrection(weapon, angle, out Vector3 baselineCorrection);
            float targetZ = hasBaselineCorrection ? .04f : -.06f;
            // Receiver-specific heights keep the grip on the torso. Large
            // top-fed geometry retains its original size and natural angle.
            if (weapon.def.defName == "TWLK_Gun_A55_Subsonic") targetZ = -.08f;
            else if (weapon.def.defName == "TWLK_Gun_9P47_CombatMG") targetZ = -.10f;
            else if (weapon.def.defName == "TWLK_Reserved_Weapon_TopFedHeavyRifle") targetZ = -.12f;
            else if (weapon.def.defName == "TWLK_Reserved_Weapon_ArmorPiercingLauncher") targetZ = -.14f;
            else if (weapon.def.defName == "TWLK_Gun_AK55_Sniper") targetZ = -.10f;
            else if (weapon.def.defName == "TWLK_Reserved_Weapon_AntiqueRevolver" ||
                weapon.def.defName == "TWLK_Reserved_Weapon_RhinoRevolver" ||
                weapon.def.defName == "TWLK_Reserved_Weapon_M1911Dark" ||
                weapon.def.defName == "TWLK_Reserved_Weapon_M1911Silver") targetZ = .14f;
            else if (weapon.def.IsMeleeWeapon) targetZ = .06f;
            float targetX = -.06f;
            if (facing != Rot4.West && weapon.def.defName == "TWLK_Gun_9P47_CombatMG") targetX = .08f;
            else if (facing != Rot4.West && weapon.def.defName == "TWLK_Reserved_Weapon_Onyx") targetX = -.04f;

            if (weapon.def.defName == "TWLK_Reserved_Weapon_TopFedHeavyRifle") targetX = facing == Rot4.West ? -.02f : .02f;
            // Align a measured point on the visible receiver with the torso.
            // A centred transparent canvas did not centre the actual gun body.
            if (TryBodyMiddleAnchor(weapon.def, out Vector2 receiverAnchor))
            {
                float sideX = facing == Rot4.East ? .07f : facing == Rot4.West ? -.07f : 0f;
                // Lower the NRF2000's wide stock clear of the eye and nose.
                // Preserve the accepted positions of the other eleven weapons.
                float receiverZ = weapon.def.defName == "TWLK_Gun_FreedomRookieRifle" ? -.06f : .10f;
                Vector3 receiverPoint = GripPoint(weapon.def, receiverAnchor, angle) * StandingScale(weapon.def);
                offset = new Vector3(sideX, 0f, receiverZ) - receiverPoint
                    - NativeOffsets[facing.AsInt] * factor - bodyOffset;
                if (hasBaselineCorrection) offset -= baselineCorrection;
                offset.y = 0f;
                return true;
            }
            Vector3 target = new Vector3(targetX, 0f, targetZ);
            float scale = StandingScale(weapon.def);
            Vector3 standingGrip = Quaternion.AngleAxis(StandingAngleDelta(weapon.def, facing), Vector3.up)
                * GripPoint(weapon.def, grip, angle) * scale;
            offset = target - NativeOffsets[facing.AsInt] * factor - bodyOffset
                - standingGrip;
            if (hasBaselineCorrection) offset -= baselineCorrection;
            offset.y = 0f;
            return true;
        }

        // Receiver landmarks were selected on the actual composed default images,
        // then converted across outline padding. No texture reads occur at draw time.
        private static bool TryBodyMiddleAnchor(ThingDef def, out Vector2 anchor)
        {
            anchor = Vector2.zero;
            switch (def.defName)
            {
                case "TWLK_Gun_A55_Subsonic": anchor = new Vector2(0.35699219f, 0.53064453f); break;
                case "TWLK_Gun_ExtremeRookiePDW": anchor = new Vector2(0.39794521f, 0.46884191f); break;
                case "TWLK_Gun_ExtremeStandardPDW": anchor = new Vector2(0.46936441f, 0.53104167f); break;
                case "TWLK_Gun_FreedomAdvancedRifle": anchor = new Vector2(0.39789274f, 0.47925676f); break;
                case "TWLK_Gun_FreedomRookiePDW": anchor = new Vector2(0.45913232f, 0.41756097f); break;
                case "TWLK_Gun_FreedomRookieRifle": anchor = new Vector2(0.44895832f, 0.46888513f); break;
                case "TWLK_Gun_FreedomStandardPDW": anchor = new Vector2(0.50000000f, 0.46906250f); break;
                case "TWLK_Gun_FreedomStandardRifle": anchor = new Vector2(0.41828574f, 0.45863636f); break;
                case "TWLK_Gun_MilitiaRifle": anchor = new Vector2(0.42849609f, 0.52042969f); break;
                case "TWLK_Gun_MilitiaRifleII": anchor = new Vector2(0.42849609f, 0.50000000f); break;
                case "TWLK_Gun_VolunteerRookiePDW": anchor = new Vector2(0.46937853f, 0.47923611f); break;
                case "TWLK_Gun_VolunteerRookieRifle": anchor = new Vector2(0.43872093f, 0.47925676f); break;
                default: return false;
            }
            return true;
        }

        public static bool TryGrip(Thing weapon, out Vector2 grip)
        {
            grip = Vector2.zero;
            if (weapon?.def == null) return false;
            switch (weapon.def.defName)
            {
                case "TWLK_Reserved_Weapon_SG552Rifle": grip = new Vector2(248f/640f,230f/440f); break;
                case "TWLK_Reserved_Weapon_Onyx": grip = new Vector2(205f/640f,236f/456f); break;
                case "TWLK_Reserved_Weapon_Griffiths": grip = new Vector2(250f/640f,252f/492f); break;
                case "TWLK_Reserved_Weapon_Lebel": grip = new Vector2(198f/640f,189f/364f); break;
                case "TWLK_Reserved_Weapon_LeverRifle": grip = new Vector2(285f/640f,196f/364f); break;
                case "TWLK_Reserved_Weapon_MauserRifle": grip = new Vector2(220f/640f,171f/372f); break;
                case "TWLK_Reserved_Weapon_PistolCarbineKit": grip = new Vector2(323f/640f,238f/468f); break;
                case "TWLK_Gun_MilitiaPDW": grip = new Vector2(450f/1024f,530f/1024f); break;
                case "TWLK_Gun_BattleRifle": grip = new Vector2(252f/1024f,685f/1024f); break;
                case "TWLK_Gun_A55_Subsonic": grip = new Vector2(610f/1024f,700f/1024f); break;
                case "TWLK_Gun_9P47_CombatMG": grip = new Vector2(340f/1024f,580f/1024f); break;
                case "TWLK_Gun_FreedomStandardPDW": grip = weapon.def.GetCompProperties<CompProperties_TWLK_SingleShotFireModes>().equipmentGrip; break;
                // Keep the two accepted references exactly where they were.
                case "TWLK_Gun_ExtremeStandardRifle":
                case "TWLK_Gun_VolunteerStandardRifle": return false;
                case "TWLK_Gun_30mmAutocannon": grip = new Vector2(350f/1024f,580f/1024f); break;
                case "TWLK_Gun_AK55_Sniper": grip = new Vector2(340f/1024f,680f/1024f); break;
                case "TWLK_Gun_MilitiaRifle": grip = new Vector2(530f/1024f,580f/1024f); break;
                case "TWLK_Gun_MilitiaRifleII": grip = new Vector2(470f/1024f,570f/1024f); break;
                case "TWLK_Reserved_Weapon_AntiqueRevolver": grip = new Vector2(130f/640f,260f/444f); break;
                case "TWLK_Reserved_Weapon_RhinoRevolver": grip = new Vector2(135f/640f,275f/492f); break;
                case "TWLK_Reserved_Weapon_M1911Dark":
                case "TWLK_Reserved_Weapon_M1911Silver": grip = new Vector2(185f/640f,335f/620f); break;
                case "TWLK_Reserved_Weapon_ArmorPiercingLauncher": grip = new Vector2(518f/1024f,390f/672f); break;
                case "TWLK_Reserved_Weapon_BluntHammer": grip = new Vector2(230f/640f,275f/552f); break;
                case "TWLK_Reserved_Weapon_TacticalAxe": grip = new Vector2(230f/640f,200f/456f); break;
                default:
                    // Only the Mod's remaining measured firearms; no fallback
                    // behavior for vanilla or third-party weapon definitions.
                    if (weapon.def.modContentPack != ReferenceWeapon.modContentPack) return false;
                    var props = weapon.def.GetCompProperties<CompProperties_TWLK_SingleShotFireModes>();
                    if (props == null || props.equipmentGrip.x < 0f || props.equipmentGrip.y < 0f) return false;
                    grip = props.equipmentGrip;
                    break;
            }
            return true;
        }

        private static void Postfix(Thing weapon, float aimAngle, ref Vector3 __result)
        {
            if (TryCorrection(weapon, aimAngle, out Vector3 correction)) __result = correction;
        }

        // Match the untouched XT14's actual hand position, including each gun's
        // existing equipment offset. Do not align to the old (0,-.20) target.
        public static bool TryCorrection(Thing weapon, float aimAngle, out Vector3 correction)
        {
            correction = Vector3.zero;
            var pawn = (weapon?.ParentHolder as Pawn_EquipmentTracker)?.pawn;
            if (pawn?.def?.defName != "TWLK_Tiantu") return false;
            Vector2 grip;
            switch (weapon.def.defName)
            {
                case "TWLK_Reserved_Weapon_SG552Rifle": grip = new Vector2(248f/640f,230f/440f); break;
                case "TWLK_Reserved_Weapon_Onyx": grip = new Vector2(205f/640f,236f/456f); break;
                case "TWLK_Reserved_Weapon_Griffiths": grip = new Vector2(250f/640f,252f/492f); break;
                case "TWLK_Reserved_Weapon_Lebel": grip = new Vector2(198f/640f,189f/364f); break;
                case "TWLK_Reserved_Weapon_LeverRifle": grip = new Vector2(285f/640f,196f/364f); break;
                case "TWLK_Reserved_Weapon_MauserRifle": grip = new Vector2(220f/640f,171f/372f); break;
                case "TWLK_Reserved_Weapon_PistolCarbineKit": grip = new Vector2(323f/640f,238f/468f); break;
                case "TWLK_Gun_MilitiaPDW": grip = new Vector2(450f/1024f,530f/1024f); break;
                case "TWLK_Gun_BattleRifle": grip = new Vector2(252f/1024f,685f/1024f); break;
                case "TWLK_Gun_A55_Subsonic": grip = new Vector2(610f/1024f,700f/1024f); break;
                case "TWLK_Gun_9P47_CombatMG": grip = new Vector2(340f/1024f,580f/1024f); break;
                case "TWLK_Gun_FreedomStandardPDW": grip = weapon.def.GetCompProperties<CompProperties_TWLK_SingleShotFireModes>().equipmentGrip; break;
                default: return false;
            }
            var comp = weapon.TryGetComp<Comp_TWLK_SingleShotFireModes>();
            if (comp == null || ReferenceProps == null) return false;
            Vector3 referenceOffset = ReferenceProps.equipmentDrawOffset;
            if (ReferenceProps.useDirectionalBodyOffsets)
            {
                if (pawn.Rotation == Rot4.North) referenceOffset += ReferenceProps.bodyOffsetNorth;
                else if (pawn.Rotation == Rot4.South) referenceOffset += ReferenceProps.bodyOffsetSouth;
                else if (pawn.Rotation == Rot4.East) referenceOffset += ReferenceProps.bodyOffsetEast;
                else referenceOffset += ReferenceProps.bodyOffsetWest;
            }
            else referenceOffset += ReferenceProps.aimPieOffset;
            correction = referenceOffset + GripPoint(ReferenceWeapon, ReferenceProps.equipmentGrip, aimAngle)
                - comp.GunBodyOffset(pawn) - GripPoint(weapon.def, grip, aimAngle);
            return true;
        }


        public static Vector3 GripPoint(ThingDef def, Vector2 grip, float angle)
        {
            Vector2 size = def.graphicData.drawSize;
            Vector3 point = new Vector3((grip.x-.5f)*size.x,0f,(.5f-grip.y)*size.y);
            bool flip = angle > 200f && angle < 340f;
            if (flip) point.x = -point.x;
            float rotation = angle-90f + (flip ? -180f-def.equippedAngleOffset : def.equippedAngleOffset);
            return Quaternion.AngleAxis(rotation,Vector3.up)*point;
        }
    }
}
