using System.Reflection;
using HarmonyLib;
using Verse;

namespace TWLK
{
    [HarmonyPatch]
    public static class TWLK_CapacityLabelPatch
    {
        public static MethodBase TargetMethod()
        {
            var target = TWLK_PatchSafety.ResolveTarget("capacity-label", typeof(PawnCapacityDef),
                nameof(PawnCapacityDef.GetLabelFor), typeof(string), new[] { typeof(Pawn) });
            if (target == null) throw new System.MissingMethodException("Capacity label interface unavailable; original labels retained.");
            return target;
        }

        public static void Postfix(Pawn pawn, PawnCapacityDef __instance, ref string __result)
        {
            if (pawn == null || __instance == null)
            {
                return;
            }

            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn))
            {
                return;
            }

            switch (__instance.defName)
            {
                case "Breathing":
                    __result = TWLK_Translation.Get("TWLK_Capacity_CoolingEfficiency");
                    break;

                case "BloodFiltration":
                    __result = TWLK_Translation.Get("TWLK_Capacity_SelfCheckEfficiency");
                    break;

                case "BloodPumping":
                    __result = TWLK_Translation.Get("TWLK_Capacity_PowerOutput");
                    break;

                case "Metabolism":
                    __result = TWLK_Translation.Get("TWLK_Capacity_EnergyInput");
                    break;
            }
        }
    }
}
