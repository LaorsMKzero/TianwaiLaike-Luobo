using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace TWLK.Parasitism
{
    [HarmonyPatch]
    public static class DependencyAntennaAccessPatch
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(TWLK_AntennaAccess), nameof(TWLK_AntennaAccess.CanDetect));
            yield return AccessTools.Method(typeof(TWLK_AntennaAccess), nameof(TWLK_AntennaAccess.CanCommunicate));
            yield return AccessTools.Method(typeof(TWLK_AntennaAccess), nameof(TWLK_AntennaAccess.TrySpend));
        }
        public static bool Prefix(Pawn pawn, ref bool __result)
        {
            var r = DependencyApi.Component?.Find(pawn);
            if (r?.Bound == true && r.dataLinkInitialized && DataLinkUtility.Intact(r.host)) return true;
            __result = false;
            return false;
        }
    }
}
