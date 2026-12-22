using System;
using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using Verse;

namespace TWLK
{
    public static class TWLK_TiantuDevelopment
    {
        [DebugAction("TWLK", "Spawn Tiantu test group", actionType = DebugActionType.ToolMap,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void SpawnTestGroupAtCursor()
        {
            SpawnTestGroup(Find.CurrentMap, UI.MouseCell());
        }

        [DebugAction("TWLK", "Run Tiantu assembly and isolation checks", actionType = DebugActionType.ToolMap,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void RunChecksAtCursor()
        {
            RunChecks(Find.CurrentMap, UI.MouseCell());
        }

        [DebugAction("TWLK", "Log selected Tiantu state", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void LogSelectedState()
        {
            Pawn pawn = Find.Selector.SingleSelectedThing as Pawn;
            if (TWLK_TiantuUtility.IsTiantuPawn(pawn)) LogState(pawn);
        }

        public static List<Pawn> SpawnTestGroup(Map map, IntVec3 origin)
        {
            TWLK_GameComponent game = Current.Game.GetComponent<TWLK_GameComponent>();
            if (!game.tiantuDropPodArrived)
            {
                Pawn storyPawn = Generate(DefDatabase<PawnKindDef>.GetNamed("TWLK_Tiantu"));
                if (!game.RegisterTiantu(storyPawn))
                {
                    storyPawn.Destroy();
                    throw new InvalidOperationException("Could not register the Tusi Yuan test character.");
                }
                game.MarkTiantuAccepted(storyPawn);
                SpawnNear(storyPawn, map, origin);
                LogState(storyPawn);
            }

            List<Pawn> tests = new List<Pawn>();
            foreach (PawnKindDef kind in DefDatabase<PawnKindDef>.AllDefsListForReading
                .Where(kind => kind.GetModExtension<TWLK_TiantuPawnKindExtension>()?.developmentOnly == true)
                .OrderBy(kind => kind.defName))
            {
                Pawn pawn = Generate(kind);
                SpawnNear(pawn, map, origin);
                tests.Add(pawn);
                LogState(pawn);
            }
            return tests;
        }

        public static List<Pawn> RunChecks(Map map, IntVec3 origin)
        {
            List<Pawn> tests = SpawnTestGroup(map, origin);
            Require(tests.Count >= 2, "two independent development configurations");
            TWLK_GameComponent game = Current.Game.GetComponent<TWLK_GameComponent>();
            Pawn storyPawn = game.tiantu;
            bool arrived = game.tiantuDropPodArrived;
            foreach (Pawn pawn in tests)
            {
                Require(pawn.TryGetComp<Comp_TWLK_Tiantu>()?.initialized == true, "generation completed");
                Require(TWLK_PersonalityCoreLifeUtility.HasPersonalityCore(pawn), "personality core installed");
                Require(!TWLK_TiantuProfiles.IsTusiYuan(pawn), "ordinary Tiantu has no story identity");
                Require(!pawn.genes.GenesListForReading.Any(g => g.def.defName == "TWLK_Gene_MemoryFragmentEcho"),
                    "ordinary Tiantu has no Tusi Yuan memories");
                Require(!game.RegisterTiantu(pawn) && game.tiantu == storyPawn &&
                    game.tiantuDropPodArrived == arrived, "ordinary Tiantu cannot replace the story character");
            }

            Pawn basic = tests.First(p => p.kindDef.defName == "TWLK_TiantuBasicTest");
            Pawn enhanced = tests.First(p => p.kindDef.defName == "TWLK_TiantuEnhancedTest");
            Require(!basic.health.hediffSet.hediffs.Any(h => h.def.defName == "TWLK_BionicPowerArm"),
                "basic assembly has native arms");
            Require(enhanced.health.hediffSet.hediffs.Count(h => h.def.defName == "TWLK_BionicPowerArm") == 2,
                "enhanced assembly has two powered arms");
            Require(basic.story.traits.allTraits.Count == 1 &&
                basic.story.traits.HasTrait(DefDatabase<TraitDef>.GetNamed("TWLK_BionicBody")),
                "race traits are separate from character traits");
            Require(basic.skills.GetSkill(SkillDefOf.Shooting).GetLevel(false) == 4 &&
                enhanced.skills.GetSkill(SkillDefOf.Shooting).GetLevel(false) == 10, "distinct base character skills");

            Hediff arm = enhanced.health.hediffSet.hediffs.First(h => h.def.defName == "TWLK_BionicPowerArm");
            BodyPartRecord removedPart = arm.Part;
            enhanced.health.RemoveHediff(arm);
            Require(enhanced.health.hediffSet.PartIsMissing(removedPart), "removal leaves a missing arm");
            Require(!basic.health.hediffSet.PartIsMissing(removedPart), "removal affects only its owner");
            Require(!TWLK_TiantuImmunityUtility.GetOrderedRepairTargets(enhanced)
                .Any(h => h is Hediff_MissingPart), "missing parts cannot be repaired");

            BodyPartRecord torso = basic.RaceProps.body.AllParts.First(p => p.def.defName == "TWLK_TiantuChassis");
            Hediff injury = HediffMaker.MakeHediff(HediffDefOf.Cut, basic, torso);
            injury.Severity = 10f;
            basic.health.AddHediff(injury, torso);
            float energyBefore = basic.needs.food.CurLevel;
            float otherEnergy = enhanced.needs.food.CurLevel;
            Hediff_TWLK_PowerCoreAutoRepair controller = basic.health.hediffSet.hediffs
                .OfType<Hediff_TWLK_PowerCoreAutoRepair>().Single();
            TWLK_TiantuImmunityUtility.TryAutoRepairBody(basic, controller);
            Require(injury.Severity < 10f && basic.needs.food.CurLevel < energyBefore,
                "repair restores health and charges its owner");
            Require(enhanced.needs.food.CurLevel == otherEnergy, "repair does not charge another pawn");

            basic.skills.GetSkill(SkillDefOf.Shooting).Level = 3;
            float remainingInjury = injury.Severity;
            float remainingEnergy = basic.needs.food.CurLevel;
            TWLK_TiantuProfiles.InitializeNewPawn(basic);
            TWLK_TiantuProfiles.InitializeNewPawn(enhanced);
            Require(basic.skills.GetSkill(SkillDefOf.Shooting).GetLevel(false) == 3 &&
                injury.Severity == remainingInjury && basic.needs.food.CurLevel == remainingEnergy,
                "initialization does not reset an existing pawn");
            Require(!enhanced.health.hediffSet.hediffs.Any(h => h.def == arm.def && h.Part == removedPart),
                "initialization does not reinstall a removed module");
            foreach (Pawn pawn in tests) LogState(pawn);
            Log.Message("[TWLK race checks] PASS: generation, role isolation, assembly, repair and repeat initialization.");
            return tests;
        }

        public static void LogState(Pawn pawn)
        {
            Comp_TWLK_Tiantu state = pawn.TryGetComp<Comp_TWLK_Tiantu>();
            Log.Message("[TWLK race state] " + pawn.GetUniqueLoadID() +
                " kind=" + pawn.kindDef.defName + " profile=" + TWLK_TiantuProfiles.Character(pawn)?.defName +
                " initialized=" + state?.initialized + " story=" + TWLK_TiantuProfiles.IsTusiYuan(pawn) +
                " skin=" + pawn.story?.SkinColor + " hair=" + pawn.story?.HairColor +
                " energy=" + pawn.needs?.food?.CurLevel +
                " shootingBase=" + pawn.skills?.GetSkill(SkillDefOf.Shooting).GetLevel(false) +
                " shooting=" + pawn.skills?.GetSkill(SkillDefOf.Shooting).Level +
                " hediffs=" + string.Join(",", pawn.health.hediffSet.hediffs.Select(h =>
                    h.def.defName + "@" + (h.Part?.Index.ToString() ?? "whole") + ":" + h.Severity)));
        }

        private static Pawn Generate(PawnKindDef kind)
        {
            return PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, Faction.OfPlayer,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false,
                allowAddictions: false, forceNoGear: true));
        }

        private static void SpawnNear(Pawn pawn, Map map, IntVec3 origin)
        {
            if (!CellFinder.TryRandomClosewalkCellNear(origin, map, 8, out IntVec3 cell))
                cell = origin;
            GenSpawn.Spawn(pawn, cell, map);
        }

        private static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException("[TWLK race checks] FAIL: " + description);
        }
    }
}
