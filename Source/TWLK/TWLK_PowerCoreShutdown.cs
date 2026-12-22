using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    public static class TWLK_PowerCoreUtility
    {
        public const string PowerCorePartDefName = "TWLK_TiantuPowerCore";
        public const string PowerCoreHediffDefName = "TWLK_PowerCore";
        public const string PowerCoreShutdownHediffDefName = "TWLK_PowerCoreShutdown";

        // SynchronizePowerCoreShutdown 挂在每次 AddHediff 的天菟分支上（战斗挂伤
        // 成串出现），def 库的字符串查询缓存一次；def 加载后不变。
        private static HediffDef shutdownDefCache;

        private static HediffDef ShutdownDef =>
            shutdownDefCache ?? (shutdownDefCache =
                DefDatabase<HediffDef>.GetNamedSilentFail(PowerCoreShutdownHediffDefName));

        public static BodyPartRecord GetPowerCorePart(Pawn pawn)
        {
            return pawn?.RaceProps?.body?.AllParts.FirstOrDefault(part =>
                part?.def?.defName == PowerCorePartDefName);
        }

        public static bool IsPowerCoreMissing(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || pawn.health?.hediffSet == null)
            {
                return false;
            }

            BodyPartRecord powerCore = GetPowerCorePart(pawn);
            if (powerCore == null)
            {
                return false;
            }

            return pawn.health.hediffSet.PartIsMissing(powerCore);
        }

        public static void SynchronizePowerCoreShutdown(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || pawn.health?.hediffSet == null)
            {
                return;
            }

            HediffDef shutdownDef = ShutdownDef;
            if (shutdownDef == null)
            {
                return;
            }

            Hediff shutdown = pawn.health.hediffSet.GetFirstHediffOfDef(shutdownDef);
            if (IsPowerCoreMissing(pawn))
            {
                if (shutdown == null)
                {
                    pawn.health.AddHediff(shutdownDef);
                }

                return;
            }

            if (shutdown != null)
            {
                pawn.health.RemoveHediff(shutdown);
            }
        }

        public static void RestorePowerCore(Pawn pawn, BodyPartRecord powerCore)
        {
            if (pawn?.health?.hediffSet == null || powerCore == null)
            {
                return;
            }

            pawn.health.RestorePart(powerCore);

            SynchronizePowerCoreShutdown(pawn);
            pawn.health.Notify_HediffChanged(null);
        }
    }

    public class Recipe_InstallTiantuModule : Recipe_InstallImplant
    {
        public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(Pawn pawn, RecipeDef recipe)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn))
            {
                yield break;
            }

            foreach (BodyPartRecord part in base.GetPartsToApplyOn(pawn, recipe))
            {
                yield return part;
            }
        }
    }

    public class Recipe_InstallTiantuArtificialBodyPart :
        Recipe_InstallArtificialBodyPart
    {
        public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(
            Pawn pawn,
            RecipeDef recipe)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn))
            {
                yield break;
            }

            foreach (BodyPartRecord part in base.GetPartsToApplyOn(pawn, recipe))
            {
                yield return part;
            }
        }
    }

    public class Recipe_InstallTiantuOriginalBodyPart : Recipe_InstallNaturalBodyPart
    {
        public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(Pawn pawn, RecipeDef recipe)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn))
            {
                yield break;
            }

            foreach (BodyPartRecord part in base.GetPartsToApplyOn(pawn, recipe))
            {
                yield return part;
            }
        }
    }

    public class Recipe_InstallTiantuPowerCore : Recipe_InstallNaturalBodyPart
    {
        public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(Pawn pawn, RecipeDef recipe)
        {
            BodyPartRecord powerCore = TWLK_PowerCoreUtility.GetPowerCorePart(pawn);
            if (powerCore != null && TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn))
            {
                yield return powerCore;
            }
        }

        public override void ApplyOnPawn(
            Pawn pawn,
            BodyPartRecord part,
            Pawn billDoer,
            List<Thing> ingredients,
            Bill bill)
        {
            base.ApplyOnPawn(pawn, part, billDoer, ingredients, bill);
            TWLK_PowerCoreUtility.SynchronizePowerCoreShutdown(pawn);
        }
    }

    [HarmonyPatch(typeof(Pawn_HealthTracker), "ShouldBeDeadFromRequiredCapacity")]
    public static class TWLK_Patch_PowerCoreMissingNotDead
    {
        public static void Postfix(Pawn_HealthTracker __instance, ref PawnCapacityDef __result)
        {
            if (__result != PawnCapacityDefOf.BloodPumping) return;
            Pawn pawn = TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(__instance);
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)
                || !TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn)
                || TWLK_PersonalityCoreLifeUtility.IsTerminal(pawn)
                || !TWLK_PersonalityCoreLifeUtility.HasPersonalityCore(pawn)) return;
            __result = null;
            List<PawnCapacityDef> defs = DefDatabase<PawnCapacityDef>.AllDefsListForReading;
            for (int i = 0; i < defs.Count; i++)
            {
                PawnCapacityDef capacity = defs[i];
                if (capacity != PawnCapacityDefOf.BloodPumping
                    && (pawn.RaceProps.IsFlesh ? capacity.lethalFlesh : capacity.lethalMechanoids)
                    && !__instance.capacities.CapableOf(capacity))
                {
                    __result = capacity;
                    break;
                }
            }
        }
    }
}
