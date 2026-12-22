using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace TWLK
{
    [HarmonyPatch]
    public static class TWLK_HarInitialMechanitorImplants
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            Type type = AccessTools.TypeByName("AlienRace.HarmonyPatches");
            if (type == null) yield break;
            MethodInfo method = TWLK_PatchSafety.ResolveTarget("har-initial-mechanitor-implants", type,
                "GenerateInitialHediffsPostfix", typeof(void), new[] { typeof(Pawn) }, true);
            if (method == null || !method.IsStatic)
                throw new MissingMethodException("[TWLK] HAR initial hediff exact static target unavailable.");
            yield return method;
        }

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var parameters = new[] { typeof(HediffDef), typeof(BodyPartRecord),
                typeof(DamageInfo?), typeof(DamageWorker.DamageResult) };
            MethodInfo original = TWLK_PatchSafety.ExactMethod(typeof(Pawn_HealthTracker),
                nameof(Pawn_HealthTracker.AddHediff), typeof(Hediff), parameters);
            MethodInfo replacement = TWLK_PatchSafety.ExactMethod(typeof(TWLK_HarInitialMechanitorImplants),
                nameof(AddInitialHediff), typeof(Hediff), new[] { typeof(Pawn_HealthTracker),
                    typeof(HediffDef), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) });
            var input = instructions.ToList();
            int count = original == null ? 0 : input.Count(instruction => instruction.Calls(original));
            if (replacement == null || !replacement.IsStatic || count != 1)
                throw new InvalidOperationException("[TWLK] HAR initial hediff call shape changed: " +
                    count + " exact AddHediff calls; expected one with a stack-equivalent helper.");
            // Validate before editing; preserve branch labels and exception boundaries.
            return input.Select(instruction =>
            {
                var copy = new CodeInstruction(instruction);
                if (copy.Calls(original)) { copy.opcode = OpCodes.Call; copy.operand = replacement; }
                return copy;
            }).ToList();
        }

        public static Hediff AddInitialHediff(Pawn_HealthTracker tracker, HediffDef def,
            BodyPartRecord part, DamageInfo? dinfo, DamageWorker.DamageResult result)
        {
            Pawn pawn = TWLK_TiantuImmunityUtility.GetPawnFromHealthTracker(tracker);
            List<BodyPartRecord> compatible;
            if (!TWLK_VanillaMechanitorImplants.TryGetTiantuMechanitorImplantParts(pawn, def, out compatible))
                return tracker.AddHediff(def, part, dinfo, result);
            // Only these six implants are known to use the mechanical head.
            // No global Brain/Recipe mutation and no generation initialization replay.
            BodyPartRecord head = compatible.Contains(part) ? part : compatible.FirstOrDefault();
            if (head == null)
            {
                Log.Warning("[TWLK] HAR initial implant skipped: pawn=" + pawn.ThingID +
                    " race=" + pawn.def.defName + " hediff=" + def.defName +
                    " reason=no-valid-mechanical-head backgrounds=" +
                    string.Join(",", pawn.story.AllBackstories.Select(story => story.defName).ToArray()));
                return null;
            }
            Hediff existing = tracker.hediffSet.hediffs.FirstOrDefault(h => h.def == def && h.Part == head);
            if (existing != null) return existing;
            return tracker.AddHediff(def, head, dinfo, result);
        }
    }
}
