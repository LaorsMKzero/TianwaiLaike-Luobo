using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    /// <summary>
    /// 天菟发型种族锁定。
    ///
    /// 天菟只能使用天菟发型（hairTags 含 Tiantu），
    /// 其他种族不能使用天菟发型。与服装的种族专属规则对称。
    /// </summary>
    public static class TWLK_TiantuHairUtility
    {
        public static bool IsTiantuHair(HairDef hair)
        {
            return TWLK_TiantuStyleUtility.IsTiantuStyle(hair);
        }

        public static bool CanUseHair(Pawn pawn, HairDef hair)
        {
            if (pawn == null || hair == null)
            {
                return true;
            }

            return IsTiantuHair(hair) == TWLK_TiantuUtility.IsTiantuPawn(pawn);
        }

        public static HairDef FirstTiantuHair()
        {
            return DefDatabase<HairDef>.AllDefsListForReading.FirstOrDefault(IsTiantuHair);
        }

        /// <summary>
        /// 把违反种族锁定的发型换成合规发型。
        /// 每次读档在 PostLoadInit 阶段对旧档遗留发型执行一次。
        /// </summary>
        public static void EnforceHair(Pawn pawn)
        {
            if (pawn?.story == null || pawn.RaceProps == null || !pawn.RaceProps.Humanlike)
            {
                return;
            }

            HairDef hair = pawn.story.hairDef;
            if (hair != null && CanUseHair(pawn, hair))
            {
                return;
            }

            if (TWLK_TiantuUtility.IsTiantuPawn(pawn))
            {
                // 天菟优先恢复外观档案指定的发型。
                HairDef preferred = TWLK_TiantuProfiles.Appearance(pawn)?.hair;
                pawn.story.hairDef = IsTiantuHair(preferred) ? preferred : FirstTiantuHair();
                return;
            }

            // 其他种族不能保留天菟发型；换一个可用发型。
            List<HairDef> allowed = DefDatabase<HairDef>.AllDefsListForReading
                .Where(h => h != null && !IsTiantuHair(h))
                .ToList();
            if (allowed.TryRandomElement(out HairDef replacement))
            {
                pawn.story.hairDef = replacement;
            }
        }
    }

    /// <summary>
    /// All cosmetic StyleItemDefs use the same opt-in Tiantu tag. Neutral removal
    /// entries are shared; an untagged tattoo/beard/accessory is never Tiantu art.
    /// Future authored tattoos can opt in without disabling tattoos globally.
    /// </summary>
    public static class TWLK_TiantuStyleUtility
    {
        public static bool IsTiantuStyle(StyleItemDef style)
        {
            return style?.styleTags?.Contains(TWLK_TiantuEquipmentUtility.TiantuTag) == true;
        }

        public static bool CanUseStyle(Pawn pawn, StyleItemDef style)
        {
            if (pawn == null || style == null) return true;
            if (style is HairDef hair) return TWLK_TiantuHairUtility.CanUseHair(pawn, hair);
            if (style == BeardDefOf.NoBeard || style == TattooDefOf.NoTattoo_Face ||
                style == TattooDefOf.NoTattoo_Body) return true;
            return IsTiantuStyle(style) == TWLK_TiantuUtility.IsTiantuPawn(pawn);
        }

        public static TattooDef AllowedTattoo(Pawn pawn, TattooDef tattoo, TattooType type)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) return tattoo;
            if (tattoo != null && tattoo.tattooType == type && CanUseStyle(pawn, tattoo))
                return tattoo;
            return type == TattooType.Face ? TattooDefOf.NoTattoo_Face : TattooDefOf.NoTattoo_Body;
        }

        // Event/load/style-change boundaries only; no render-loop mutation or RNG.
        public static void EnforceStyle(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) return;
            TWLK_TiantuHairUtility.EnforceHair(pawn);
            Pawn_StyleTracker style = pawn.style;
            if (style == null) return;
            bool changed = false;
            if (style.beardDef == null || !CanUseStyle(pawn, style.beardDef))
            {
                style.beardDef = BeardDefOf.NoBeard;
                changed = true;
            }
            if (ModsConfig.IdeologyActive)
            {
                TattooDef face = AllowedTattoo(pawn, style.FaceTattoo, TattooType.Face);
                TattooDef body = AllowedTattoo(pawn, style.BodyTattoo, TattooType.Body);
                if (style.FaceTattoo != face) { style.FaceTattoo = face; changed = true; }
                if (style.BodyTattoo != body) { style.BodyTattoo = body; changed = true; }
            }
            if (style.nextHairDef != null && !CanUseStyle(pawn, style.nextHairDef)) style.nextHairDef = null;
            if (style.nextBeardDef != null && !CanUseStyle(pawn, style.nextBeardDef)) style.nextBeardDef = null;
            if (style.nextFaceTattooDef != null &&
                (style.nextFaceTattooDef.tattooType != TattooType.Face || !CanUseStyle(pawn, style.nextFaceTattooDef)))
                style.nextFaceTattooDef = null;
            if (style.nextBodyTatooDef != null &&
                (style.nextBodyTatooDef.tattooType != TattooType.Body || !CanUseStyle(pawn, style.nextBodyTatooDef)))
                style.nextBodyTatooDef = null;
            if (changed && pawn.Spawned) pawn.Drawer?.renderer?.SetAllGraphicsDirty();
        }
    }

    /// <summary>
    /// 生成期、造型台、Ideology 自主换装、基因与异种重掷统一从这里过滤发型。
    /// </summary>
    [HarmonyPatch(typeof(PawnStyleItemChooser), nameof(PawnStyleItemChooser.WantsToUseStyle))]
    [HarmonyPriority(Priority.Last)]
    public static class TWLK_Patch_StyleItemChooser_WantsToUseStyle
    {
        public static void Postfix(Pawn pawn, StyleItemDef styleItemDef, ref bool __result)
        {
            if (!__result)
            {
                return;
            }

            if (TWLK_TiantuStyleUtility.CanUseStyle(pawn, styleItemDef))
            {
                return;
            }

            __result = false;
        }
    }

    // Forced-hair PawnKinds and the chooser's Bald fallback bypass WantsToUseStyle.
    [HarmonyPatch(typeof(PawnStyleItemChooser), nameof(PawnStyleItemChooser.RandomHairFor))]
    [HarmonyPriority(Priority.Last)]
    public static class TWLK_Patch_RandomHairFor_TiantuStyle
    {
        public static void Postfix(Pawn pawn, ref HairDef __result)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) ||
                TWLK_TiantuHairUtility.IsTiantuHair(__result)) return;
            HairDef preferred = TWLK_TiantuProfiles.Appearance(pawn)?.hair;
            __result = TWLK_TiantuHairUtility.IsTiantuHair(preferred)
                ? preferred : TWLK_TiantuHairUtility.FirstTiantuHair();
        }
    }

    [HarmonyPatch(typeof(Pawn_StyleTracker), nameof(Pawn_StyleTracker.ExposeData))]
    public static class TWLK_Patch_StyleTracker_ExposeData_TiantuStyle
    {
        // Before vanilla's female-beard validation, avoiding its error for an
        // imported invalid style; only PostLoadInit is a migration boundary.
        public static void Prefix(Pawn_StyleTracker __instance)
        {
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                TWLK_TiantuStyleUtility.EnforceStyle(__instance.pawn);
        }
    }

    [HarmonyPatch(typeof(Pawn_StyleTracker), nameof(Pawn_StyleTracker.FaceTattoo), MethodType.Setter)]
    public static class TWLK_Patch_StyleTracker_FaceTattoo_TiantuStyle
    {
        public static void Prefix(Pawn_StyleTracker __instance, ref TattooDef value)
        {
            value = TWLK_TiantuStyleUtility.AllowedTattoo(__instance.pawn, value, TattooType.Face);
        }
    }

    [HarmonyPatch(typeof(Pawn_StyleTracker), nameof(Pawn_StyleTracker.BodyTattoo), MethodType.Setter)]
    public static class TWLK_Patch_StyleTracker_BodyTattoo_TiantuStyle
    {
        public static void Prefix(Pawn_StyleTracker __instance, ref TattooDef value)
        {
            value = TWLK_TiantuStyleUtility.AllowedTattoo(__instance.pawn, value, TattooType.Body);
        }
    }

    [HarmonyPatch(typeof(Pawn_StyleTracker), nameof(Pawn_StyleTracker.SetupNextLookChangeData))]
    public static class TWLK_Patch_StyleTracker_Plan_TiantuStyle
    {
        public static void Postfix(Pawn_StyleTracker __instance)
        {
            TWLK_TiantuStyleUtility.EnforceStyle(__instance.pawn);
        }
    }

    [HarmonyPatch(typeof(Pawn_StyleTracker), nameof(Pawn_StyleTracker.Notify_StyleItemChanged))]
    public static class TWLK_Patch_StyleTracker_Changed_TiantuStyle
    {
        public static void Prefix(Pawn_StyleTracker __instance)
        {
            TWLK_TiantuStyleUtility.EnforceStyle(__instance.pawn);
        }
    }

    [HarmonyPatch(typeof(Dialog_StylingStation), MethodType.Constructor,
        new System.Type[] { typeof(Pawn), typeof(Thing) })]
    public static class TWLK_Patch_StylingStation_TiantuStyle
    {
        public static void Prefix(Pawn pawn)
        {
            TWLK_TiantuStyleUtility.EnforceStyle(pawn);
        }
    }

    /// <summary>
    /// 旧档里可能存在违反发型锁定的小人（早期版本造型台对所有人开放了天菟发型）。
    /// 每次读档在 PostLoadInit 阶段修正一次。
    /// </summary>
    [HarmonyPatch(typeof(Pawn_StoryTracker), nameof(Pawn_StoryTracker.ExposeData))]
    public static class TWLK_Patch_PawnStoryTracker_ExposeData_Hair
    {
        private static readonly AccessTools.FieldRef<Pawn_StoryTracker, Pawn> TrackerPawnField =
            AccessTools.FieldRefAccess<Pawn_StoryTracker, Pawn>("pawn");

        public static void Postfix(Pawn_StoryTracker __instance)
        {
            if (Scribe.mode != LoadSaveMode.PostLoadInit)
            {
                return;
            }

            TWLK_TiantuHairUtility.EnforceHair(TrackerPawnField(__instance));
        }
    }
}
