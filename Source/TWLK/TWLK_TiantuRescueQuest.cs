using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.Grammar;

namespace TWLK
{
    public static class TWLK_TiantuRescueQuest
    {
        public const string QuestDefName = "TWLK_OpportunitySite_DamagedTiantu";
        public const string SitePartDefName = "TWLK_DamagedTiantu";
        public const string LowEnergySitePartDefName = "TWLK_LowEnergyTiantu";
        public const string PawnKindDefName = "TWLK_TiantuColonist";

        // Uses the same public quest entry as a normal generated opportunity.
        // Fixtures may omit the letter, then inspect the quest's site and pawn.
        public static Quest GenerateQuest(Map map, float points, bool sendLetter = true)
        {
            if (map == null || !map.IsPlayerHome)
                throw new ArgumentException("Tiantu rescue requires a player home map.", nameof(map));

            QuestScriptDef script = DefDatabase<QuestScriptDef>.GetNamed(QuestDefName);
            Slate slate = new Slate();
            slate.Set("map", map);
            slate.Set("points", Math.Max(0f, points));
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(script, slate);
            if (sendLetter) QuestUtility.SendLetterQuestAvailable(quest);
            return quest;
        }

        public static Pawn GenerateRescuePawn(Site site) => GenerateRescuePawn(site, false);

        public static Pawn GenerateRescuePawn(Site site, bool lowEnergy)
        {
            if (site == null) throw new ArgumentNullException(nameof(site));

            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed(PawnKindDefName);
            Pawn pawn = TWLK_TiantuGeneration.GeneratePawn(new PawnGenerationRequest(
                kind, null, PawnGenerationContext.NonPlayer, site.Tile,
                forceGenerateNewPawn: true, allowDead: false, allowDowned: false,
                canGeneratePawnRelations: false, mustBeCapableOfViolence: false,
                allowPregnant: false, allowAddictions: false, fixedGender: Gender.Female), TWLK_TiantuGenerationOrigin.Rescue);

            TWLK_TiantuProfiles.InitializeNewPawn(pawn);
            pawn.SetFaction(null);
            bool prepared;
            try
            {
                prepared = lowEnergy ? PrepareLowEnergyRescuePawn(pawn) : PrepareRescuePawn(pawn, addMinorInjuries: true);
            }
            catch
            {
                if (!pawn.Destroyed) pawn.Destroy();
                throw;
            }
            if (!prepared)
            {
                if (!pawn.Destroyed) pawn.Destroy();
                throw new InvalidOperationException("Could not prepare a living, disabled ordinary Tiantu for rescue.");
            }
            pawn.guest.Recruitable = true;
            pawn.mindState.WillJoinColonyIfRescued = true;
            return pawn;
        }

        // Called only once, on this quest's freshly generated pawn. Energy state
        // belongs to the energy package; initialization is not an exhaustion event.
        // Map creation and reload must never call this method again.
        internal static bool PrepareLowEnergyRescuePawn(Pawn pawn)
        {
            if (!HasLivingOrdinaryIdentity(pawn) || TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn))
                return false;
            bool previouslyForceDowned = pawn.health.forceDowned;
            try
            {
                pawn.health.forceDowned = true;
                if (!TWLK_EnergyRuntime.TryInitializeEnergy(pawn, 0f))
                    throw new InvalidOperationException("Low-energy rescue requires the integrated energy initialization API.");
                pawn.health.Notify_HediffChanged(null);
            }
            finally { pawn.health.forceDowned = previouslyForceDowned; }
            return IsValidStoredRescuePawn(pawn, true);
        }

        private static bool HasLivingOrdinaryIdentity(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || pawn.Dead || pawn.Destroyed ||
                TWLK_TiantuProfiles.HasTusiYuanProfile(pawn) || TWLK_TiantuProfiles.IsTusiYuan(pawn))
                return false;
            HediffDef personality = DefDatabase<HediffDef>.GetNamedSilentFail("TWLK_AutonomousPersonalityCore");
            Hediff core = personality == null ? null : pawn.health?.hediffSet?.GetFirstHediffOfDef(personality);
            return core?.Part != null && !pawn.health.hediffSet.PartIsMissing(core.Part);
        }

        // Read-only. The saved SitePartDef identifies the selected damage tier.
        // Never initialize, redamage, refill or remove parts during map entry.
        public static bool IsValidStoredRescuePawn(Pawn pawn, bool lowEnergy)
        {
            if (!HasLivingOrdinaryIdentity(pawn) || !pawn.Downed) return false;
            if (!lowEnergy) return TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn);
            return !TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn) && pawn.needs?.food != null &&
                pawn.needs.food.CurLevel <= 0f &&
                (TWLK_EnergyRuntime.GetShutdownReasons(pawn) & TWLK_ShutdownReason.ZeroEnergy) != 0;
        }

        // Missing power is persistent damage, not a timed stun: existing core
        // surgery restores it, and existing self-maintenance remains offline.
        // Do not touch the head or personality core and do not use native random
        // damage-until-downed, which is inappropriate for this mechanical state.
        public static bool PrepareRescuePawn(Pawn pawn, bool addMinorInjuries = false)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || pawn.Dead || pawn.Destroyed ||
                TWLK_TiantuProfiles.HasTusiYuanProfile(pawn) || TWLK_TiantuProfiles.IsTusiYuan(pawn))
                return false;

            HediffSet health = pawn.health.hediffSet;
            HediffDef personality = DefDatabase<HediffDef>.GetNamedSilentFail("TWLK_AutonomousPersonalityCore");
            Hediff personalityCore = personality == null ? null : health.GetFirstHediffOfDef(personality);
            BodyPartRecord powerCore = TWLK_PowerCoreUtility.GetPowerCorePart(pawn);
            if (powerCore == null || personalityCore?.Part == null || health.PartIsMissing(personalityCore.Part))
                return false;

            if (addMinorInjuries && !TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn))
            {
                HediffDef bruise = DefDatabase<HediffDef>.GetNamed("Bruise");
                foreach (BodyPartRecord arm in health.GetNotMissingParts().Where(part =>
                    part.def.defName == "TWLK_TiantuArmModule").Take(2).ToList())
                {
                    const float severity = 3f;
                    if (pawn.health.WouldDieAfterAddingHediff(bruise, arm, severity)) continue;
                    Hediff wound = HediffMaker.MakeHediff(bruise, pawn, arm);
                    wound.Severity = severity;
                    pawn.health.AddHediff(wound);
                }
            }

            // Preparing a rescue subject is not a combat incapacitation. Match
            // native quest preparation's protection from death-on-downed while
            // still leaving ordinary fatal-capacity checks in force.
            bool previouslyForceDowned = pawn.health.forceDowned;
            try
            {
                pawn.health.forceDowned = true;
                if (!TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn))
                    pawn.health.AddHediff(HediffDefOf.MissingBodyPart, powerCore);

                // CheckForStateChange can consume the flag when it makes the
                // pawn downed, so set it again for the explicit synchronization.
                pawn.health.forceDowned = true;
                TWLK_PowerCoreUtility.SynchronizePowerCoreShutdown(pawn);
                pawn.health.Notify_HediffChanged(null);
            }
            finally
            {
                pawn.health.forceDowned = previouslyForceDowned;
            }
            return !pawn.Dead && pawn.Downed && TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn) &&
                health.GetFirstHediffOfDef(personality) != null && !health.PartIsMissing(personalityCore.Part);
        }
    }

    public sealed class SitePartWorker_TWLK_DamagedTiantu : SitePartWorker_DownedRefugee
    {
        public override void Notify_GeneratedByQuestGen(SitePart part, Slate slate,
            List<Rule> outExtraDescriptionRules, Dictionary<string, string> outExtraDescriptionConstants)
        {
            // Reproduce only SitePartWorker's generic grammar setup. Calling
            // the native refugee override would generate and randomly damage a
            // second pawn. The inherited timeout label and expiry handling stay.
            outExtraDescriptionRules.AddRange(GrammarUtility.RulesForDef("", part.def));
            outExtraDescriptionConstants.Add("sitePart", part.def.defName);

            bool lowEnergy = part.def.defName == TWLK_TiantuRescueQuest.LowEnergySitePartDefName;
            Pawn pawn = TWLK_TiantuRescueQuest.GenerateRescuePawn(part.site, lowEnergy);
            part.things = new ThingOwner<Pawn>(part, oneStackOnly: true);
            if (!part.things.TryAdd(pawn))
            {
                if (!pawn.Destroyed) pawn.Destroy();
                throw new InvalidOperationException("Could not store the Tiantu rescue pawn in its site.");
            }
            if (pawn.relations != null) pawn.relations.everSeenByPlayer = true;
            slate.Set("refugee", pawn);
        }
    }

    public sealed class GenStep_TWLK_DamagedTiantu : GenStep_DownedRefugee
    {
        public override int SeedPart => 708259031;

        protected override void ScatterAt(IntVec3 loc, Map map, GenStepParams parms, int count = 1)
        {
            SitePart part = parms.sitePart;
            if (part == null || (part.def.defName != TWLK_TiantuRescueQuest.SitePartDefName &&
                part.def.defName != TWLK_TiantuRescueQuest.LowEnergySitePartDefName) ||
                part.things == null || !part.things.Any)
                throw new InvalidOperationException("Tiantu rescue site is missing its saved occupant.");

            Pawn pawn = part.things[0] as Pawn;
            bool lowEnergy = part.def.defName == TWLK_TiantuRescueQuest.LowEnergySitePartDefName;
            if (!TWLK_TiantuRescueQuest.IsValidStoredRescuePawn(pawn, lowEnergy))
                throw new InvalidOperationException("Tiantu rescue occupant no longer has a valid disabled body.");

            part.things.Take(pawn);
            GenSpawn.Spawn(pawn, loc, map);
            pawn.guest.Recruitable = true;
            pawn.mindState.WillJoinColonyIfRescued = true;
            MapGenerator.SetVar("RectOfInterest", CellRect.CenteredOn(loc, 1, 1));
        }
    }
}
