using HarmonyLib;
using RimWorld;
using Verse;
namespace TWLK
{
    internal static class TWLK_CoreResurrectionAbility
    {
        private static bool InvalidTarget(LocalTargetInfo target)=>target.Thing is Corpse corpse && TWLK_CoreResurrectionPolicy.Refuse(corpse.InnerPawn);
        private static bool InvalidAbility(Ability ability,LocalTargetInfo target)
        {
            if (!InvalidTarget(target) || ability?.comps==null) return false;
            for(int i=0;i<ability.comps.Count;i++)
                if(ability.comps[i]?.GetType()==typeof(CompAbilityEffect_Resurrect)) return true;
            return false;
        }
        [HarmonyPatch(typeof(CompAbilityEffect_Resurrect),nameof(CompAbilityEffect_Resurrect.Valid),new[]{typeof(LocalTargetInfo),typeof(bool)})]
        private static class Valid
        {
            private static bool Prefix(LocalTargetInfo target,bool throwMessages,ref bool __result)
            {
                if(!InvalidTarget(target))return true;
                if(throwMessages)TWLK_CoreResurrectionPolicy.Feedback(target.Thing);
                __result=false;return false;
            }
        }
        [HarmonyPatch(typeof(CompAbilityEffect_Resurrect),nameof(CompAbilityEffect_Resurrect.Apply),new[]{typeof(LocalTargetInfo),typeof(LocalTargetInfo)})]
        private static class Apply
        {
            private static bool Prefix(LocalTargetInfo target)=>!InvalidTarget(target);
        }
        [HarmonyPatch(typeof(Ability),nameof(Ability.Activate),new[]{typeof(LocalTargetInfo),typeof(LocalTargetInfo)})]
        private static class Activate
        {
            private static bool Prefix(Ability __instance,LocalTargetInfo target,ref bool __result)
            {
                if(!InvalidAbility(__instance,target))return true;
                TWLK_CoreResurrectionPolicy.Feedback(target.Thing);__result=false;return false;
            }
        }
        [HarmonyPatch(typeof(Psycast),nameof(Psycast.Activate),new[]{typeof(LocalTargetInfo),typeof(LocalTargetInfo)})]
        private static class ActivatePsycast
        {
            private static bool Prefix(Psycast __instance,LocalTargetInfo target,ref bool __result)
            {
                if(!InvalidAbility(__instance,target))return true;
                TWLK_CoreResurrectionPolicy.Feedback(target.Thing);__result=false;return false;
            }
        }
    }
}
