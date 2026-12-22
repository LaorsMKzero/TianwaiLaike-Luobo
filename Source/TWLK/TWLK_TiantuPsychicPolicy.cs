using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace TWLK
{
    // This policy concerns the operator, not targets of somebody else's psycast.
    public static class TWLK_TiantuPsychicPolicy
    {
        public static bool IsTiantu(Pawn pawn) => TWLK_TiantuUtility.IsTiantuPawn(pawn);
        public static string Rejection => "TWLK_TiantuNoVanillaPsylink".Translate();
        public static bool IsForbiddenImplant(HediffDef def)
        {
            if (def == null) return false;
            switch (def.defName)
            {
                case "PsychicAmplifier":
                case "PsychicSensitizer":
                case "PsychicHarmonizer":
                case "PsychicReader": return true;
                default: return false;
            }
        }
        public static bool IsVanillaPsycast(AbilityDef def)
        {
            if (def == null || !def.IsPsycast) return false;
            string owner = def.modContentPack?.PackageId;
            return string.Equals(owner, "ludeon.rimworld", StringComparison.OrdinalIgnoreCase)
                || string.Equals(owner, "ludeon.rimworld.royalty", StringComparison.OrdinalIgnoreCase);
        }
        public static bool Blocks(Pawn pawn, AbilityDef def) => IsTiantu(pawn) && IsVanillaPsycast(def);
        public static bool Blocks(Pawn pawn, HediffDef def) => IsTiantu(pawn) && IsForbiddenImplant(def);
        public static bool BlocksUse(ThingWithComps item, Pawn pawn)
        {
            if (!IsTiantu(pawn) || item == null) return false;
            foreach (ThingComp comp in item.AllComps)
            {
                if (comp is CompUseEffect_InstallImplant install && IsForbiddenImplant(install.Props.hediffDef)) return true;
                if (comp is CompUseEffect_GainAbility gain && IsVanillaPsycast(gain.Props.ability)) return true;
            }
            return false;
        }
        public static string BestowingPsylinkText(Pawn pawn, int level, IEnumerable<AbilityDef> abilities)
        {
            return IsTiantu(pawn) ? "TWLK_TiantuBestowingWithoutPsylink".Translate(pawn.Named("PAWN")).ToString()
                : Hediff_Psylink.MakeLetterTextNewPsylinkLevel(pawn, level, abilities);
        }
    }

    // CompUsable checks this before all effects, including DestroySelf. A void
    // DoEffect prefix alone would protect the pawn but consume the item anyway.
    [HarmonyPatch(typeof(CompUsable), nameof(CompUsable.CanBeUsedBy), new[] { typeof(Pawn), typeof(bool), typeof(bool) })]
    public static class TWLK_PsychicItemQualification
    {
        public static bool Prefix(CompUsable __instance, Pawn p, ref AcceptanceReport __result)
        {
            if (!TWLK_TiantuPsychicPolicy.BlocksUse(__instance.parent, p)) return true;
            __result = new AcceptanceReport(TWLK_TiantuPsychicPolicy.Rejection); return false;
        }
    }
    [HarmonyPatch]
    public static class TWLK_PsychicEffectQualification
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CompUseEffect_InstallImplant), nameof(CompUseEffect_InstallImplant.CanBeUsedBy));
            yield return AccessTools.Method(typeof(CompUseEffect_GainAbility), nameof(CompUseEffect_GainAbility.CanBeUsedBy));
        }
        public static bool Prefix(CompUseEffect __instance, Pawn p, ref AcceptanceReport __result)
        {
            if (!TWLK_TiantuPsychicPolicy.BlocksUse(__instance.parent, p)) return true;
            __result = new AcceptanceReport(TWLK_TiantuPsychicPolicy.Rejection); return false;
        }
    }
    [HarmonyPatch]
    public static class TWLK_PsychicDirectEffects
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CompUseEffect_InstallImplant), nameof(CompUseEffect_InstallImplant.DoEffect));
            yield return AccessTools.Method(typeof(CompUseEffect_GainAbility), nameof(CompUseEffect_GainAbility.DoEffect));
        }
        public static bool Prefix(CompUseEffect __instance, Pawn user)
        {
            return !TWLK_TiantuPsychicPolicy.BlocksUse(__instance.parent, user);
        }
    }
    [HarmonyPatch(typeof(Pawn_AbilityTracker), nameof(Pawn_AbilityTracker.GainAbility))]
    public static class TWLK_PsychicAbilityAddition
    {
        public static bool Prefix(Pawn_AbilityTracker __instance, AbilityDef def)
            => !TWLK_TiantuPsychicPolicy.Blocks(__instance.pawn, def);
    }
    [HarmonyPatch(typeof(Psycast), nameof(Psycast.CanCast), MethodType.Getter)]
    public static class TWLK_PsychicCastingQualification
    {
        public static bool Prefix(Psycast __instance, ref AcceptanceReport __result)
        {
            if (!TWLK_TiantuPsychicPolicy.Blocks(__instance.pawn, __instance.def)) return true;
            __result = new AcceptanceReport(TWLK_TiantuPsychicPolicy.Rejection); return false;
        }
    }
    [HarmonyPatch]
    public static class TWLK_PsychicCastingExecution
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Psycast), nameof(Psycast.Activate), new[] { typeof(LocalTargetInfo), typeof(LocalTargetInfo) });
            yield return AccessTools.Method(typeof(Psycast), nameof(Psycast.Activate), new[] { typeof(GlobalTargetInfo) });
        }
        public static bool Prefix(Psycast __instance, ref bool __result)
        {
            if (!TWLK_TiantuPsychicPolicy.Blocks(__instance.pawn, __instance.def)) return true;
            __result = false; return false;
        }
    }
    [HarmonyPatch(typeof(Recipe_Surgery), nameof(Recipe_Surgery.AvailableOnNow))]
    public static class TWLK_PsychicSurgeryQualification
    {
        public static bool Prefix(Recipe_Surgery __instance, Thing thing, ref bool __result)
        {
            if (!TWLK_TiantuPsychicPolicy.Blocks(thing as Pawn, __instance.recipe?.addsHediff)) return true;
            __result = false; return false;
        }
    }
    [HarmonyPatch(typeof(Recipe_InstallImplant), nameof(Recipe_InstallImplant.GetPartsToApplyOn))]
    public static class TWLK_PsychicSurgeryParts
    {
        public static bool Prefix(Pawn pawn, RecipeDef recipe, ref IEnumerable<BodyPartRecord> __result)
        {
            if (!TWLK_TiantuPsychicPolicy.Blocks(pawn, recipe?.addsHediff)) return true;
            __result = Enumerable.Empty<BodyPartRecord>(); return false;
        }
    }
    [HarmonyPatch(typeof(Recipe_InstallImplant), nameof(Recipe_InstallImplant.ApplyOnPawn))]
    public static class TWLK_PsychicSurgeryExecution
    {
        public static bool Prefix(Recipe_InstallImplant __instance, Pawn pawn)
            => !TWLK_TiantuPsychicPolicy.Blocks(pawn, __instance.recipe?.addsHediff);
    }
    // Stale/forced medical bills must stop before anesthesia and final ingredient
    // consumption, not only when RecipeWorker.ApplyOnPawn eventually runs.
    [HarmonyPatch(typeof(JobDriver_DoBill), nameof(JobDriver_DoBill.TryMakePreToilReservations))]
    public static class TWLK_PsychicMedicalJobQualification
    {
        public static bool Prefix(JobDriver_DoBill __instance, ref bool __result)
        {
            var job = __instance.job;
            if (!TWLK_TiantuPsychicPolicy.Blocks(job?.GetTarget(TargetIndex.A).Thing as Pawn, job?.RecipeDef?.addsHediff)) return true;
            __result = false; return false;
        }
    }
    [HarmonyPatch]
    public static class TWLK_PsychicMedicalToilResources
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Toils_Recipe), nameof(Toils_Recipe.DoRecipeWork));
            yield return AccessTools.Method(typeof(Toils_Recipe), nameof(Toils_Recipe.FinishRecipeAndStartStoringProduct));
        }
        public static void Postfix(Toil __result)
        {
            Action original = __result.initAction;
            __result.initAction = () =>
            {
                Pawn worker = __result.actor;
                var job = worker?.CurJob;
                if (TWLK_TiantuPsychicPolicy.Blocks(job?.GetTarget(TargetIndex.A).Thing as Pawn, job?.RecipeDef?.addsHediff))
                {
                    worker.jobs.EndCurrentJob(JobCondition.Incompletable);
                    return;
                }
                original?.Invoke();
            };
        }
    }
    [HarmonyPatch(typeof(PawnUtility), nameof(PawnUtility.ChangePsylinkLevel))]
    public static class TWLK_PsychicLinkLevel
    {
        // Removal remains available. Source-specific gates protect resources.
        public static bool Prefix(Pawn pawn, int levelOffset) => levelOffset <= 0 || !TWLK_TiantuPsychicPolicy.IsTiantu(pawn);
    }
    [HarmonyPatch(typeof(CompPsylinkable), nameof(CompPsylinkable.CanPsylink))]
    public static class TWLK_AnimaLinkQualification
    {
        public static bool Prefix(Pawn pawn, ref AcceptanceReport __result)
        {
            if (!TWLK_TiantuPsychicPolicy.IsTiantu(pawn)) return true;
            __result = new AcceptanceReport(TWLK_TiantuPsychicPolicy.Rejection); return false;
        }
    }
    [HarmonyPatch(typeof(RitualRoleAnimaLinker), nameof(RitualRoleAnimaLinker.AppliesToPawn))]
    public static class TWLK_AnimaLinkRole
    {
        public static bool Prefix(Pawn p, ref string reason, ref bool __result)
        {
            if (!TWLK_TiantuPsychicPolicy.IsTiantu(p)) return true;
            reason = TWLK_TiantuPsychicPolicy.Rejection; __result = false; return false;
        }
    }
    [HarmonyPatch(typeof(CompPsylinkable), nameof(CompPsylinkable.FinishLinkingRitual))]
    public static class TWLK_AnimaLinkExecution
    {
        public static bool Prefix(Pawn pawn) => !TWLK_TiantuPsychicPolicy.IsTiantu(pawn);
    }

    [HarmonyPatch(typeof(RitualOutcomeEffectWorker_Bestowing), nameof(RitualOutcomeEffectWorker_Bestowing.Apply))]
    public static class TWLK_BestowingWithoutPsychicLink
    {
        // Keep the complete native title/honor/outcome flow. Only bypass the
        // inventory removal + psylink loop, before either can spend resources.
        // Semantic IL checks deliberately fail on an unknown game layout.
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var inventory = AccessTools.Field(typeof(Pawn), nameof(Pawn.inventory));
            var target = AccessTools.Field(typeof(LordJob_BestowingCeremony), nameof(LordJob_BestowingCeremony.target));
            var maxLevel = AccessTools.Method(typeof(PawnUtility), nameof(PawnUtility.GetMaxPsylinkLevelByTitle));
            var nativeText = AccessTools.Method(typeof(Hediff_Psylink), nameof(Hediff_Psylink.MakeLetterTextNewPsylinkLevel));
            int start = code.FindIndex(c => c.opcode == OpCodes.Ldfld && Equals(c.operand, inventory)) - 1;
            int limit = code.FindIndex(c => c.Calls(maxLevel));
            int text = code.FindIndex(c => c.Calls(nativeText));
            if (start < 0 || limit <= start || text <= limit || code[limit + 1].opcode.FlowControl != FlowControl.Cond_Branch
                || code.Skip(limit + 2).Take(text - limit - 2).Any(c => c.Calls(maxLevel))
                || code.Count(c => c.Calls(nativeText)) != 1
                || code.Skip(start).Take(limit - start).Count(c => c.Calls(AccessTools.Method(typeof(PawnUtility), nameof(PawnUtility.ChangePsylinkLevel)))) != 1)
                throw new InvalidOperationException("TWLK: unrecognized bestowing psylink/resource IL; review this game version before enabling HF02.");
            int end = limit + 2;
            if (code.Skip(start).Take(end - start).Any(c => c.blocks.Count != 0))
                throw new InvalidOperationException("TWLK: unexpected exception boundary in bestowing psylink block.");
            Label skip = generator.DefineLabel();
            code[end].labels.Add(skip);
            var check = new List<CodeInstruction>
            {
                new CodeInstruction(OpCodes.Ldarg_3),
                new CodeInstruction(OpCodes.Castclass, typeof(LordJob_BestowingCeremony)),
                new CodeInstruction(OpCodes.Ldfld, target),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(TWLK_TiantuPsychicPolicy), nameof(TWLK_TiantuPsychicPolicy.IsTiantu))),
                new CodeInstruction(OpCodes.Brtrue, skip)
            };
            check[0].labels.AddRange(code[start].labels); code[start].labels.Clear();
            code[text].opcode = OpCodes.Call;
            code[text].operand = AccessTools.Method(typeof(TWLK_TiantuPsychicPolicy), nameof(TWLK_TiantuPsychicPolicy.BestowingPsylinkText));
            code.InsertRange(start, check);
            return code;
        }
    }
}
