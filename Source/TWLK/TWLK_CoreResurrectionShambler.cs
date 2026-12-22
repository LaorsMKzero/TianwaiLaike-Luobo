using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
namespace TWLK
{
    internal static class TWLK_CoreResurrectionShambler
    {
        private static readonly MethodInfo Cancel = AccessTools.Method(typeof(Hediff_Shambler), "CancelRising", Type.EmptyTypes);
        private static bool Continue(Hediff_Shambler hediff)
        {
            if (!TWLK_CoreResurrectionPolicy.Refuse(hediff.pawn)) return true;
            if (hediff.IsRising)
            {
                if (Cancel==null || Cancel.ReturnType!=typeof(void) || Cancel.GetParameters().Length!=0)
                    throw new InvalidOperationException("[TWLK] Native Shambler.CancelRising cleanup shape changed");
                Cancel.Invoke(hediff,Array.Empty<object>());
            }
            return false;
        }
        [HarmonyPatch(typeof(MutantUtility), nameof(MutantUtility.CanResurrectAsShambler), new[]{typeof(Corpse),typeof(bool)})]
        private static class CanRise
        {
            private static bool Prefix(Corpse corpse,ref bool __result)
            {
                if (!TWLK_CoreResurrectionPolicy.Refuse(corpse?.InnerPawn)) return true;
                __result=false;return false;
            }
        }
        [HarmonyPatch(typeof(MutantUtility), nameof(MutantUtility.ResurrectAsShambler),new[]{typeof(Pawn),typeof(int),typeof(Faction)})]
        private static class Factory
        {
            private static bool Prefix(Pawn pawn)=>!TWLK_CoreResurrectionPolicy.Refuse(pawn);
        }
        [HarmonyPatch(typeof(Hediff_Shambler), nameof(Hediff_Shambler.StartRising),new[]{typeof(int)})]
        private static class Start
        {
            private static bool Prefix(Hediff_Shambler __instance)=>Continue(__instance);
        }
        [HarmonyPatch(typeof(Hediff_Shambler), "FinishRising",new[]{typeof(bool)})]
        private static class Finish
        {
            private static bool Prefix(Hediff_Shambler __instance)=>Continue(__instance);
        }
    }
}
