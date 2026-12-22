using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // Keep both Def names available to Scribe and external references. Only the old
    // compatibility alias is omitted from the three vanilla selection menus.
    [HarmonyPatch]
    internal static class TWLK_TiantuXenotypeMenuCompatibility
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CharacterCardUtility), "LifestageAndXenotypeOptions");
            yield return AccessTools.Method(typeof(Dialog_CreateXenotype), "DrawSearchRect");
            yield return AccessTools.Method(typeof(ScenPart_ConfigPage_ConfigureStartingPawns_Xenotypes), "DoEditInterface");
        }

        internal static IEnumerable<XenotypeDef> VisibleXenotypes(IEnumerable<XenotypeDef> definitions)
        {
            foreach (XenotypeDef definition in definitions)
                if (definition.defName != "TWLK_Tiantu")
                    yield return definition;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo allDefs = AccessTools.PropertyGetter(typeof(DefDatabase<XenotypeDef>), "AllDefs");
            MethodInfo visible = AccessTools.Method(typeof(TWLK_TiantuXenotypeMenuCompatibility), nameof(VisibleXenotypes));
            foreach (CodeInstruction instruction in instructions)
            {
                yield return instruction;
                if (instruction.Calls(allDefs))
                    yield return new CodeInstruction(OpCodes.Call, visible);
            }
        }
    }
}
