using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.Grammar;

namespace TWLK
{
    // This weight competes with an unchanged native outcome, not an extra incident.
    public static class TWLK_OrdinaryTiantuNativeSelection
    {
        public const float OrdinaryTiantuWeight = 5f;
        public const float NativeWeight = 100f;
        public static bool SelectOrdinaryTiantu() => Rand.Value < OrdinaryTiantuWeight / (OrdinaryTiantuWeight + NativeWeight);

        public static Pawn GeneratePodRescuePawn(Map map)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed(TWLK_TiantuRescueQuest.PawnKindDefName);
            Faction faction = DownedRefugeeQuestUtility.GetRandomFactionForRefugee();
            Pawn pawn = TWLK_TiantuGeneration.GeneratePawn(new PawnGenerationRequest(kind, faction,
                PawnGenerationContext.NonPlayer, map.Tile, forceGenerateNewPawn: true,
                allowDead: false, allowDowned: false, canGeneratePawnRelations: true,
                colonistRelationChanceFactor: 20f,
                allowPregnant: false, allowAddictions: false, fixedGender: Gender.Female),
                TWLK_TiantuGenerationOrigin.Rescue);
            try
            {
                TWLK_TiantuProfiles.InitializeNewPawn(pawn);
                bool lowEnergy = Rand.Bool;
                bool prepared = lowEnergy ? TWLK_TiantuRescueQuest.PrepareLowEnergyRescuePawn(pawn) :
                    TWLK_TiantuRescueQuest.PrepareRescuePawn(pawn, addMinorInjuries: true);
                if (!prepared) throw new InvalidOperationException("Could not prepare an ordinary Tiantu pod refugee.");
                // Faction was selected before generation, matching the native
                // relation/backstory context; rescue does not guarantee joining.
                pawn.guest.Recruitable = true;
                pawn.mindState.WillJoinColonyIfRescued = false;
                return pawn;
            }
            catch
            {
                if (!pawn.Destroyed) pawn.Destroy();
                throw;
            }
        }
    }

    // XML replaces only the RefugeePodCrash quest root; the original incident,
    // pod arrival, charity signals and rejection/faction behavior are inherited.
    public sealed class QuestNode_Root_TWLK_OrdinaryRefugeePodCrash : QuestNode_Root_RefugeePodCrash
    {
        public override Pawn GeneratePawn() => GeneratePawn_NewTemp(null);
        public override Pawn GeneratePawn_NewTemp(Map map)
        {
            if (!TWLK_OrdinaryTiantuNativeSelection.SelectOrdinaryTiantu())
                return base.GeneratePawn_NewTemp(map);
            return TWLK_OrdinaryTiantuNativeSelection.GeneratePodRescuePawn(map ?? Find.AnyPlayerHomeMap);
        }

        public override void SendLetter_NewTemp(Quest quest, Pawn pawn, Map map)
        {
            bool tiantu = TWLK_TiantuUtility.IsTiantuPawn(pawn);
            bool missingCore = tiantu && TWLK_PowerCoreUtility.IsPowerCoreMissing(pawn);
            bool depleted = tiantu && pawn.needs?.food != null && pawn.needs.food.CurLevel <= 0f;
            if (!missingCore && !depleted)
            {
                base.SendLetter_NewTemp(quest, pawn, map);
                return;
            }
            TaggedString title = "LetterLabelRefugeePodCrash".Translate();
            TaggedString text = "RefugeePodCrash".Translate(pawn.Named("PAWN")).AdjustedFor(pawn);
            text += "\n\n" + (pawn.Faction == null ? "RefugeePodCrash_Factionless" :
                pawn.Faction.HostileTo(Faction.OfPlayer) ? "RefugeePodCrash_Hostile" :
                "RefugeePodCrash_NonHostile").Translate(pawn.Named("PAWN")).AdjustedFor(pawn);
            text += "\n\n" + (missingCore ? "TWLK_OrdinaryPodRescueMissingCore" :
                "TWLK_OrdinaryPodRescueLowEnergy").Translate();
            QuestNode_Root_WandererJoin_WalkIn.AppendCharityInfoToLetter("JoinerCharityInfo".Translate(pawn), ref text);
            PawnRelationUtility.TryAppendRelationsWithColonistsInfo(ref text, ref title, pawn);
            Find.LetterStack.ReceiveLetter(title, text, LetterDefOf.NeutralEvent, new TargetInfo(pawn));
        }
    }

    // The native SitePart/GenStep/WorldObjectComp keeps ownership and the later
    // prisoner-to-free-joiner transition. Only its generated pawn is selected here.
    public sealed class SitePartWorker_TWLK_OrdinaryPrisoner : SitePartWorker_PrisonerWillingToJoin
    {
        public override void Notify_GeneratedByQuestGen(SitePart part, Slate slate,
            List<Rule> outExtraDescriptionRules, Dictionary<string, string> outExtraDescriptionConstants)
        {
            if (!TWLK_OrdinaryTiantuNativeSelection.SelectOrdinaryTiantu())
            {
                base.Notify_GeneratedByQuestGen(part, slate, outExtraDescriptionRules, outExtraDescriptionConstants);
                return;
            }
            if (part?.site?.Faction == null)
                throw new InvalidOperationException("Ordinary Tiantu prisoner requires the native captor faction.");
            outExtraDescriptionRules.AddRange(GrammarUtility.RulesForDef("", part.def));
            outExtraDescriptionConstants.Add("sitePart", part.def.defName);
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed(TWLK_TiantuRescueQuest.PawnKindDefName);
            Pawn pawn = TWLK_TiantuGeneration.GeneratePawn(new PawnGenerationRequest(kind, part.site.Faction,
                PawnGenerationContext.NonPlayer, part.site.Tile, forceGenerateNewPawn: true,
                allowDead: false, allowDowned: false, canGeneratePawnRelations: true,
                colonistRelationChanceFactor: 75f, forceAddFreeWarmLayerIfNeeded: true,
                allowPregnant: false, allowAddictions: true, forceRedressWorldPawnIfFormerColonist: true,
                worldPawnFactionDoesntMatter: true, fixedGender: Gender.Female),
                TWLK_TiantuGenerationOrigin.World);
            try
            {
                TWLK_TiantuProfiles.InitializeNewPawn(pawn);
                if (!TWLK_TiantuUtility.IsTiantuPawn(pawn) || TWLK_TiantuProfiles.HasTusiYuanProfile(pawn) ||
                    TWLK_TiantuProfiles.IsTusiYuan(pawn) || pawn.Dead)
                    throw new InvalidOperationException("Prisoner pool generated an invalid ordinary Tiantu.");
                pawn.guest.SetGuestStatus(part.site.Faction, GuestStatus.Prisoner);
                pawn.guest.Recruitable = true;
                part.things = new ThingOwner<Pawn>(part, oneStackOnly: true);
                if (!part.things.TryAdd(pawn)) throw new InvalidOperationException("Could not store ordinary Tiantu prisoner.");
                PawnRelationUtility.Notify_PawnsSeenByPlayer(Gen.YieldSingle(pawn), out string relations,
                    informEvenIfSeenBefore: true, writeSeenPawnsNames: false);
                string output = relations.NullOrEmpty() ? "" : "\n\n" +
                    "PawnHasTheseRelationshipsWithColonists".Translate(pawn.LabelShort, pawn) + "\n\n" + relations;
                slate.Set("prisoner", pawn);
                outExtraDescriptionRules.Add(new Rule_String("prisonerFullRelationInfo", output));
            }
            catch
            {
                if (!pawn.Destroyed) pawn.Destroy();
                throw;
            }
        }
    }
}
