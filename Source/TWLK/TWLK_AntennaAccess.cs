using RimWorld;
using Verse;

namespace TWLK
{
    // The two existing body records are the authority, not the optional gene.
    // Ordinary injury does not disable a part; destruction/missing does.
    public static class TWLK_AntennaAccess
    {
        private const string AntennaDef = "TWLK_TiantuLifeDetectionCrystalCluster";

        public static int WorkingAntennae(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || pawn.health?.hediffSet == null || pawn.RaceProps?.body == null)
                return 0;
            var parts = pawn.RaceProps.body.AllParts;
            int installed = 0, working = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                if (part?.def?.defName != AntennaDef) continue;
                installed++;
                if (!pawn.health.hediffSet.PartIsMissing(part) && pawn.health.hediffSet.GetPartHealth(part) > 0f)
                    working++;
            }
            // Fail closed on an incompatible body instead of granting comms with one record.
            return installed == 2 ? working : 0;
        }

        private static bool PoweredAndAwake(Pawn pawn)
        {
            return pawn != null && pawn.Spawned && !pawn.Dead && !pawn.Downed &&
                !pawn.Destroyed && pawn.needs?.food != null && pawn.needs.food.CurLevel > 0f &&
                !TWLK_EnergyRuntime.IsEnergyConsumptionSuspended(pawn);
        }

        // R1 decision (v2): an antenna action may not pay its own way into a shutdown.
        // If the payment would leave zero energy, or would drop a normally running pawn
        // below the energy owner's 5% protection line, the action is refused before any
        // debit. The scanner/caller could not remain operational after such a payment, so
        // charging for it would spend energy without a usable result. A pawn that is
        // already below the line can only be running because the player forced it back on;
        // there the single forbidden payment is the one that reaches zero.
        private static bool PaymentKeepsPawnRunning(Pawn pawn, float amount)
        {
            Need_Food food = pawn.needs?.food;
            if (food == null) return false;
            float max = food.MaxLevel;
            float remaining = food.CurLevel - amount;
            if (remaining <= 0f || max <= 0f) return false;
            if (remaining / max >= TWLK_EnergyRuntime.RestartThreshold) return true;
            return food.CurLevelPercentage < TWLK_EnergyRuntime.RestartThreshold;
        }

        public static bool CanDetect(Pawn pawn) => PoweredAndAwake(pawn) && WorkingAntennae(pawn) >= 1;
        public static bool CanCommunicate(Pawn pawn) => PoweredAndAwake(pawn) && WorkingAntennae(pawn) == 2;

        // Absolute units; the energy owner handles atomic payment and depletion transitions.
        // The reserve check runs before TryConsumeEnergy, so a refused payment never debits.
        public static bool TrySpend(Pawn pawn, float amount)
        {
            return amount > 0f && !float.IsNaN(amount) && !float.IsInfinity(amount) &&
                PoweredAndAwake(pawn) && PaymentKeepsPawnRunning(pawn, amount) &&
                TWLK_EnergyRuntime.TryConsumeEnergy(pawn, amount);
        }
    }
}
