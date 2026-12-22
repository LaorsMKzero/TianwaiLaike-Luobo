using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // One self-contained catalog. IDs are separate from the established five weapons.
    public static class TWLK_MilitiaPDW
    {
        public const string Profile = "MilitiaPDW";
        public const string Weapon = "TWLK_Gun_MilitiaPDW";
        public const string Standard = "TWLK_MilitiaPDW_Standard";
        public const string Short = "TWLK_MilitiaPDW_Short";
        public const string Long = "TWLK_MilitiaPDW_Long";
        public const string Suppressed = "TWLK_MilitiaPDW_Suppressed";
        public const string Mag20 = "TWLK_MilitiaPDW_Mag20";
        public const string Mag30 = "TWLK_MilitiaPDW_Mag30";
        public const string Mag40 = "TWLK_MilitiaPDW_Mag40";
        public const string Reflex = "TWLK_MilitiaPDW_Reflex";
        public const string RedDot = "TWLK_MilitiaPDW_RedDot";
        public const string Holo = "TWLK_MilitiaPDW_Holo";
        public const string Quick = "TWLK_MilitiaPDW_Quick";
        public const string Precision = "TWLK_MilitiaPDW_Precision";
        public const string FireQuick = "TWLK_MilitiaPDW_FireQuick";
        public const string Prism = "TWLK_MilitiaPDW_Prism";
        public const string Vertical = "TWLK_MilitiaPDW_Vertical";
        public const string Angled = "TWLK_MilitiaPDW_Angled";
        public const string Corner = "TWLK_MilitiaPDW_Corner";
        public const string TechGrip = "TWLK_MilitiaPDW_TechGrip";
        public const string Laser = "TWLK_MilitiaPDW_Laser";
        public const string FireLaser = "TWLK_MilitiaPDW_FireLaser";
        public const string MultiLaser = "TWLK_MilitiaPDW_MultiLaser";

        public sealed class Part
        {
            public readonly string Texture, Research;
            public readonly float Near, Mid, Far, Range, Cooldown, Warmup, Penetration, Speed, Reload;
            public readonly int Capacity;
            // Original-author pixels beyond the stock muzzle; exporter uses 0.48 on a 1024 canvas.
            public readonly float MuzzlePixels;
            public Part(string texture, string research, float near = 1, float mid = 1, float far = 1,
                float range = 0, float cooldown = 1, float warmup = 1, float penetration = 1,
                float speed = 1, int capacity = 0, float reload = 0, float muzzlePixels = 0)
            {
                Texture = texture; Research = research; Near = near; Mid = mid; Far = far;
                Range = range; Cooldown = cooldown; Warmup = warmup; Penetration = penetration;
                Speed = speed; Capacity = capacity; Reload = reload; MuzzlePixels = muzzlePixels;
            }
        }

        // 短弹匣换弹时间：固定 0.4 秒拔插 + 每发 0.03 秒推弹。
        // 即 10 发短匣 0.7 秒、20 发短匣 1.0 秒、30 发短匣 1.3 秒。旧枪（民兵三枪、极端派初级两枪、
        // A55/XT7 等）本来就是这种量级的绝对值（民兵 PDW 30 发 2.0 秒 / 20 发 1.0 秒），
        // 新枪原来按「标准匣 × 0.5」算，会得到 1.25–1.55 秒，比旧枪明显迟钝，故统一到这里。
        public static float ShortMagazineReload(int rounds) => 0.4f + 0.03f * rounds;

        static readonly Dictionary<string, Part> Parts = new Dictionary<string, Part>
        {
            [RedDot] = new Part("sight-reddot", TWLK_ResearchUnlocks.BasicSights, near: 1.20f, mid: 1.08f, far: 1.05f, warmup: .92f),
            [Holo] = new Part("sight-holo", TWLK_ResearchUnlocks.BasicSights, near: 1.20f, mid: 1.08f, far: 1.05f, warmup: .92f),
            [Quick] = new Part("sight-quick", TWLK_ResearchUnlocks.BasicSights, near: 1.06f, mid: 1.06f, far: 1.06f, warmup: .90f),
            [Precision] = new Part("sight-precision", TWLK_ResearchUnlocks.ModularParts, near: 1.04f, mid: 1.10f, far: 1.14f, warmup: .90f),
            [FireQuick] = new Part("sight-firequick", TWLK_ResearchUnlocks.MilitaryModular, near: 1.12f, mid: 1.14f, far: 1.16f, warmup: .90f),
            [Prism] = new Part("sight-prism", TWLK_ResearchUnlocks.BasicSights, near: .80f, mid: 1.15f, far: 1.18f, warmup: .92f),
            [Vertical] = new Part("grip-vertical", TWLK_ResearchUnlocks.BasicErgonomics, mid: 1.10f, far: 1.02f, cooldown: .96f),
            [Angled] = new Part("grip-angled", TWLK_ResearchUnlocks.MilitaryErgonomics, near: 1.18f, mid: 1.02f, cooldown: .94f),
            [TechGrip] = new Part("grip-tech", TWLK_ResearchUnlocks.AdvancedErgonomics, near: 1.05f, mid: 1.05f, far: 1.05f, cooldown: .92f),
            [FireLaser] = new Part("laser-fire", TWLK_ResearchUnlocks.MilitaryModular, range: 5, warmup: .94f),
            [MultiLaser] = new Part("laser-multi", TWLK_ResearchUnlocks.AdvancedElectronics, near: 1.06f, mid: 1.06f, far: 1.06f, warmup: .91f)
        };
        static TWLK_MilitiaPDW()
        {
            TWLK_NewWeaponBalance.Apply(Profile, Parts);
            TWLK_CommonAttachmentRemoval.RetireParts(Parts);
            }
        static readonly string[][] Options =
        {
            new[] { Standard, Short, Long, Suppressed }, new[] { Mag30, Mag20, Mag40 },
            new[] { null, RedDot, Holo, Quick, Prism, Precision, FireQuick },
            new[] { null, Vertical, Angled, TechGrip }, new[] { null, FireLaser, MultiLaser }
        };
        // Pending installation jobs serialize mixed-radix indices. Keep the original
        // dimensions and order even though duplicate choices are hidden in the UI.
        static readonly string[][] EncodedOptions =
        {
            new[] { Standard, Short, Long, Suppressed }, new[] { Mag30, Mag20, Mag40 },
            new[] { null, RedDot, Reflex, Holo, Quick, Prism, Precision, FireQuick },
            new[] { null, Vertical, Angled, Corner, TechGrip }, new[] { null, Laser, FireLaser, MultiLaser }
        };
        public static string CanonicalId(string id)
        {
            if (id == "TWLK_FreedomRookiePDW_Mag40") return "TWLK_FreedomRookiePDW_Mag50";
            if (id == "TWLK_FreedomRookieRifle_Short" || id == "TWLK_FreedomRookieRifle_Long" ||
                id == "TWLK_FreedomRookieRifle_Suppressed") return "TWLK_FreedomRookieRifle_Standard";
            if (id == null || !(id.StartsWith("TWLK_MilitiaPDW_", StringComparison.Ordinal) ||
                id.StartsWith("TWLK_MilitiaRifle_", StringComparison.Ordinal) ||
                id.StartsWith("TWLK_MilitiaRifle2_", StringComparison.Ordinal))) return id;
            if (id.EndsWith("_Reflex", StringComparison.Ordinal)) return id.Substring(0, id.Length - 6) + "Holo";
            if (id.EndsWith("_Corner", StringComparison.Ordinal)) return id.Substring(0, id.Length - 6) + "Angled";
            if (id.EndsWith("_Laser", StringComparison.Ordinal)) return id.Substring(0, id.Length - 5) + "FireLaser";
            return id;
        }
        public static string[] EncodingOptionsFor(string profile, TWLK_BattleRifleAttachmentSlot slot)
        {
            // Retain the old barrel radix so queued modifications keep their
            // feed/sight/special choices after the barrel replacements retire.
            if (profile == "FreedomRookieRifle" && slot == TWLK_BattleRifleAttachmentSlot.Barrel)
                return new[] { "TWLK_FreedomRookieRifle_Standard", "TWLK_FreedomRookieRifle_Standard", "TWLK_FreedomRookieRifle_Standard" };
            if (profile != Profile && profile != "MilitiaRifle" && profile != "MilitiaRifle2") return null;
            string[] original = EncodedOptions[(int)slot];
            if (profile == Profile) return original;
            return Array.ConvertAll(original, id => id?.Replace("MilitiaPDW", profile));
        }
        public static bool TryGet(string id, out Part part)
        {
            part = null;
            if (TWLK_CommonAttachmentRemoval.IsRemoved(id)) return false;
            return id != null && Parts.TryGetValue(CanonicalId(id), out part);
        }
        public static string[] OptionsFor(TWLK_BattleRifleAttachmentSlot slot)
        {
            int index = (int)slot;
            return index >= 0 && index < Options.Length ? Options[index] : Array.Empty<string>();
        }
        public static float MuzzleExtension(string barrel, float drawSize)
        {
            return TryGet(barrel, out Part part) ? part.MuzzlePixels * .48f / 1024f * drawSize : 0;
        }

        // Match DrawEquipmentAndApparelExtras + DrawEquipmentAiming. The muzzle follows
        // the same canvas, aim origin, left/right flip and recoil as the visible weapon.
        // This is evaluated on demand, independent of whether the pawn is on screen.
        public static Vector3 MuzzleWorldPosition(Pawn pawn, ThingWithComps weapon, string barrel,
            Vector3 target, Vector3 bodyOffset)
        {
            Vector3 aim = target - pawn.DrawPos; aim.y = 0f;
            float angle = aim.sqrMagnitude > .0001f ? aim.AngleFlat() : pawn.Rotation.AsAngle;
            var effectiveVerb = pawn.CurrentEffectiveVerb;
            if (effectiveVerb != null && effectiveVerb.AimAngleOverride.HasValue)
                angle = effectiveVerb.AimAngleOverride.Value;
            bool flipped = angle > 200f && angle < 340f;
            float rotation = angle - 90f + (flipped ? -180f - weapon.def.equippedAngleOffset : weapon.def.equippedAngleOffset);
            var stage = pawn.ageTracker.CurLifeStage;
            Vector3 origin = pawn.DrawPos + stage.bodyDrawOffset + bodyOffset +
                new Vector3(0f, 0f, .4f + weapon.def.equippedDistanceOffset).RotatedBy(angle) * stage.equipmentDrawDistanceFactor;
            var equippable = weapon.GetComp<CompEquippable>();
            if (equippable != null)
            {
                EquipmentUtility.Recoil(weapon.def, EquipmentUtility.GetRecoilVerb(equippable.AllVerbs),
                    out Vector3 recoil, out float turn, angle);
                origin += recoil; rotation += turn;
            }
            float sourceX = 1564f + (TryGet(barrel, out Part part) ? part.MuzzlePixels : 0f);
            Vector2 size = weapon.def.graphicData.drawSize;
            float x = ((150f + sourceX * .48f) / 1024f - .5f) * size.x;
            float z = (.5f - (414f + 201f * .48f) / 1024f) * size.y;
            Vector3 result = origin + Quaternion.AngleAxis(rotation, Vector3.up) * new Vector3(flipped ? -x : x, 0f, z);
            result.y = pawn.DrawPos.y;
            return result;
        }
    }
}
