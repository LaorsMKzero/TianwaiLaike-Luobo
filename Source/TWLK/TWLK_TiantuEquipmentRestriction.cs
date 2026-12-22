using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    /// <summary>
    /// 天菟专属装备/武器限制。
    /// 服装：apparel.tags 含 Tiantu
    /// 武器：weaponTags 含 Tiantu
    /// </summary>
    public static class TWLK_TiantuEquipmentUtility
    {
        public const string TiantuTag = "Tiantu";

        public static bool IsTiantuOnlyThing(ThingDef def)
        {
            if (def == null)
            {
                return false;
            }

            if (def.apparel?.tags != null && def.apparel.tags.Contains(TiantuTag))
            {
                return true;
            }

            if (def.weaponTags != null && def.weaponTags.Contains(TiantuTag))
            {
                return true;
            }

            return false;
        }

        public static bool CanUseTiantuThing(Pawn pawn, ThingDef def, out string reason)
        {
            reason = null;

            bool isTiantuPawn = pawn != null && TWLK_TiantuUtility.IsTiantuPawn(pawn);
            bool isTiantuApparel = def?.apparel?.tags != null &&
                def.apparel.tags.Contains(TiantuTag);
            if (def?.apparel != null)
            {
                if (isTiantuPawn)
                {
                    if (isTiantuApparel || TWLK_VanillaUtilityCompatibility.AllowsApparel(def))
                    {
                        return true;
                    }

                    reason = TWLK_Translation.Get("TWLK_Equipment_TiantuOnlyApparel");
                    return false;
                }

                if (isTiantuApparel)
                {
                    reason = TWLK_Translation.Get("TWLK_Equipment_ApparelOnlyTiantu");
                    return false;
                }

                return true;
            }

            if (!IsTiantuOnlyThing(def) || isTiantuPawn)
            {
                return true;
            }

            if (def.IsWeapon)
            {
                reason = TWLK_Translation.Get("TWLK_Equipment_WeaponOnlyTiantu");
            }
            else
            {
                reason = TWLK_Translation.Get("TWLK_Equipment_ApparelOnlyTiantu");
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(Apparel), nameof(Apparel.PawnCanWear))]
    public static class TWLK_Patch_Apparel_PawnCanWear_Equipment
    {
        public static void Postfix(Apparel __instance, Pawn pawn, ref bool __result)
        {
            if (!__result || __instance == null)
            {
                return;
            }

            if (!TWLK_TiantuEquipmentUtility.CanUseTiantuThing(pawn, __instance.def, out _))
            {
                __result = false;
            }
        }
    }

    [HarmonyPatch]
    public static class TWLK_Patch_EquipmentUtility_CanEquip_All
    {
        public static System.Reflection.MethodBase TargetMethod()
        {
            var target = TWLK_PatchSafety.ResolveTarget("equipment-restriction", typeof(EquipmentUtility),
                nameof(EquipmentUtility.CanEquip), typeof(bool), new[] { typeof(Thing), typeof(Pawn), typeof(string).MakeByRefType(), typeof(bool) });
            if (target == null) throw new System.MissingMethodException("Actual CanEquip interface unavailable; UI-only rejection cannot enforce exclusivity.");
            return target;
        }

        public static void Postfix(Thing thing, Pawn pawn, ref string cantReason, ref bool __result)
        {
            if (!__result || thing?.def == null)
            {
                return;
            }

            if (!TWLK_TiantuEquipmentUtility.CanUseTiantuThing(pawn, thing.def, out string reason))
            {
                __result = false;
                cantReason = reason;
            }
        }
    }

    // 无阵营的天菟只在等待阶段存在，不应把 null Faction 写入目的地预留字典。
    [HarmonyPatch(
        typeof(PawnDestinationReservationManager),
        nameof(PawnDestinationReservationManager.Reserve))]
    public static class TWLK_Patch_TiantuDestinationReservation
    {
        public static bool Prefix(Pawn __0)
        {
            return __0 == null || __0.Faction != null ||
                !TWLK_TiantuUtility.IsTiantuPawn(__0);
        }
    }
}
