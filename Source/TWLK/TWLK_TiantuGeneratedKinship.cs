using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // Manufactured individuals have no biological ancestry. Vanilla sibling
    // generation creates a male parent of the child's PawnKind, which conflicts
    // with the race's female-only initialization and can abort pawn generation.
    // Exclude blood-family choices without disabling non-family generation or
    // changing existing saved relationships and later social interactions.
    [HarmonyPatch]
    public static class TWLK_TiantuGeneratedKinship
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            var methods = new HashSet<MethodBase>();
            foreach (PawnRelationDef relation in DefDatabase<PawnRelationDef>.AllDefsListForReading)
            {
                if (!relation.familyByBloodRelation || relation.generationChanceFactor <= 0f) continue;
                PawnRelationWorker worker = relation.Worker;
                MethodInfo method = AccessTools.Method(worker.GetType(), nameof(PawnRelationWorker.GenerationChance));
                if (method != null && methods.Add(method)) yield return method;
            }
        }

        public static bool Prefix(PawnRelationWorker __instance, Pawn __0, Pawn __1, ref float __result)
        {
            if (__instance?.def == null || !__instance.def.familyByBloodRelation ||
                (!TWLK_TiantuUtility.IsTiantuPawn(__0) && !TWLK_TiantuUtility.IsTiantuPawn(__1))) return true;
            __result = 0f;
            return false;
        }
    }
}
