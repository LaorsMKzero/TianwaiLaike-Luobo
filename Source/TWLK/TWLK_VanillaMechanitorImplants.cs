using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // Substitute only the anatomical lookup; vanilla retains ownership of use
    // eligibility, existing-implant checks, upgrade limits and implantation.
    [HarmonyPatch]
    public static class TWLK_VanillaMechanitorImplants
    {
        private static readonly HashSet<string> Implants = new HashSet<string>(StringComparer.Ordinal)
        {
            "MechlinkImplant", "ControlSublinkImplant", "RemoteRepairerImplant",
            "MechFormfeederImplant", "RemoteShielderImplant", "RepairProbeImplant"
        };

        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CompUseEffect_InstallImplant),
                nameof(CompUseEffect_InstallImplant.CanBeUsedBy), new[] { typeof(Pawn) });
            yield return AccessTools.Method(typeof(CompUseEffect_InstallImplant),
                nameof(CompUseEffect_InstallImplant.DoEffect), new[] { typeof(Pawn) });
            yield return AccessTools.Method(typeof(CompUseEffect_InstallImplant),
                nameof(CompUseEffect_InstallImplant.GetExistingImplant), new[] { typeof(Pawn) });
        }

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
            MethodBase __originalMethod)
        {
            var lookup = AccessTools.Method(typeof(BodyDef), nameof(BodyDef.GetPartsWithDef),
                new[] { typeof(BodyPartDef) });
            var replacement = AccessTools.Method(typeof(TWLK_VanillaMechanitorImplants), nameof(PartsFor));
            var result = new List<CodeInstruction>();
            int replacements = 0;
            foreach (var instruction in instructions)
            {
                if (!instruction.Calls(lookup))
                {
                    result.Add(instruction);
                    continue;
                }

                // Stack already contains BodyDef and requested BodyPartDef.
                // All three instance methods receive the pawn as argument 1.
                var component = new CodeInstruction(OpCodes.Ldarg_0);
                component.labels.AddRange(instruction.labels);
                instruction.labels.Clear();
                result.Add(component);
                result.Add(new CodeInstruction(OpCodes.Ldarg_1));
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
                result.Add(instruction);
                replacements++;
            }
            if (replacements != 1)
                throw new InvalidOperationException("[TWLK] Mechanitor implant anatomy lookup changed: " +
                    __originalMethod + " had " + replacements + " calls; expected exactly one.");
            return result;
        }

        public static List<BodyPartRecord> PartsFor(BodyDef body, BodyPartDef requested,
            CompUseEffect_InstallImplant component, Pawn pawn)
        {
            List<BodyPartRecord> compatible;
            if (requested?.defName != "Brain" || body != pawn?.RaceProps?.body ||
                !TryGetTiantuMechanitorImplantParts(pawn, component?.Props?.hediffDef, out compatible))
                return body.GetPartsWithDef(requested);
            return compatible;
        }

        // true + an empty list means this is our mapping but the head is missing.
        // The caller must not fall back to Brain or install on the whole body.
        internal static bool TryGetTiantuMechanitorImplantParts(Pawn pawn, HediffDef implant,
            out List<BodyPartRecord> parts)
        {
            parts = null;
            if (!Implants.Contains(implant?.defName ?? string.Empty) ||
                !TWLK_TiantuUtility.IsTiantuPawn(pawn)) return false;
            parts = pawn.RaceProps.body.AllParts.Where(part =>
                part.def.defName == TWLK_TiantuUtility.HeadModulePartDefName &&
                !pawn.health.hediffSet.PartIsMissing(part)).ToList();
            return true;
        }
    }
}
