using System;
using RimWorld;
using UnityEngine;
using Verse;
namespace TWLK
{
    [Flags]
    public enum TWLK_GenerationAppearanceResult
    {
        None = 0, HairApplied = 1, HairColorApplied = 2, BodySupported = 4,
        RejectedHair = 8, RejectedHairColor = 16, RejectedBodyType = 32
    }

    // This is a narrow request adapter. Non-null random native appearance data is
    // not evidence of a personal selection; only captured explicit inputs apply.
    public static class TWLK_TiantuGenerationAppearance
    {
        public static TWLK_GenerationAppearanceResult ApplyExplicitNew(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || !TWLK_TiantuGeneration.IsFreshlyConstructed(pawn)
                || pawn?.story == null || pawn.TryGetComp<Comp_TWLK_Tiantu>()?.initialized != false
                || TWLK_TiantuProfiles.HasTusiYuanProfile(pawn) || TWLK_TiantuProfiles.IsTusiYuan(pawn))
                return TWLK_GenerationAppearanceResult.None;
            var result = TWLK_GenerationAppearanceResult.None;
            var body = TWLK_TiantuGeneration.CurrentRequestedBodyType;
            if (body != null)
            {
                // BodyAppearanceDef choices are texture profiles, not permission
                // to replace the mechanical BodyType with a human body.
                var allowed = TWLK_TiantuProfiles.Appearance(pawn)?.bodyType;
                if (allowed != null && body == allowed)
                {
                    pawn.story.bodyType = body;
                    result |= TWLK_GenerationAppearanceResult.BodySupported;
                }
                else result |= TWLK_GenerationAppearanceResult.RejectedBodyType;
            }
            var hair = TWLK_TiantuGeneration.CurrentRequestedHair;
            if (hair != null)
            {
                if (TWLK_TiantuHairUtility.CanUseHair(pawn, hair))
                {
                    pawn.story.hairDef = hair;
                    result |= TWLK_GenerationAppearanceResult.HairApplied;
                }
                else result |= TWLK_GenerationAppearanceResult.RejectedHair;
            }
            var color = TWLK_TiantuGeneration.CurrentRequestedHairColor;
            if (color.HasValue)
            {
                Color value = color.Value;
                if (InRange(value.r) && InRange(value.g) && InRange(value.b) && value.a == 1f)
                {
                    // The existing setter hook updates HAR's hair channel and
                    // hair-linked parts. Skin, iris and pupil are not written.
                    pawn.story.HairColor = value;
                    TWLK_Patch_LinkedHairColorRefresh.Synchronize(pawn);
                    result |= TWLK_GenerationAppearanceResult.HairColorApplied;
                }
                else result |= TWLK_GenerationAppearanceResult.RejectedHairColor;
            }
            return result;
        }
        private static bool InRange(float value) => !float.IsNaN(value) && !float.IsInfinity(value)
            && value >= 0f && value <= 1f;
    }
}
