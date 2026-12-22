using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace TWLK
{
    [HarmonyPatch]
    public static class TWLK_MihoRemoteRepairerCompat
    {
        private const string MihoPackageId = "miho.fortifiedoutremer";
        private const string MihoRaceDefName = "Alien_Miho";
        private const string RemoteRepairerDefName = "RemoteRepairerImplant";
        private const string BrainPartDefName = "Brain";

        private static bool MihoLoaded =>
            LoadedModManager.RunningModsListForReading.Any(mod =>
                string.Equals(
                    mod?.PackageIdPlayerFacing,
                    MihoPackageId,
                    StringComparison.OrdinalIgnoreCase));

        public static MethodBase TargetMethod()
        {
            var target = TWLK_PatchSafety.ResolveTarget("miho-repairer-owner", typeof(Pawn_HealthTracker),
                nameof(Pawn_HealthTracker.AddHediff), typeof(Hediff), new[] { typeof(HediffDef), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) });
            if (target == null) throw new MissingMethodException("Miho repair implant interface unavailable; no guessed body part.");
            return target;
        }

        public static void Prefix(
            Pawn_HealthTracker __instance,
            HediffDef def,
            ref BodyPartRecord part)
        {
            if (part != null ||
                def?.defName != RemoteRepairerDefName)
            {
                return;
            }

            Pawn pawn = TWLK_TiantuImmunityUtility
                .GetPawnFromHealthTracker(__instance);
            if (!MihoLoaded ||
                pawn?.def?.defName != MihoRaceDefName ||
                pawn.RaceProps?.body?.AllParts == null)
            {
                return;
            }

            part = pawn.RaceProps.body.AllParts.FirstOrDefault(record =>
                record?.def?.defName == BrainPartDefName &&
                !pawn.health.hediffSet.PartIsMissing(record));
        }
    }
}
