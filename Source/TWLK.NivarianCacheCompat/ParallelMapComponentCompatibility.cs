using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace TWLK.NivarianCacheCompat
{
    // These two Nivarian rendering methods run on parallel pawn draw workers.
    // PerformanceOptimizer replaces Map.GetComponent<T> with a non-thread-safe
    // Dictionary cache. Keep the original read-only lookup at these call sites;
    // all other optimizer patches and the warp/material behavior stay active.
    [StaticConstructorOnStartup]
    internal static class ParallelMapComponentCompatibility
    {
        private const string OptimizerOwner = "PerformanceOptimizer.Main";
        private const string CompatibilityOwner = "twlk.compat.nivarian-parallel-map-lookup";
        private const string OptimizerPackage = "taranchuk.performanceoptimizer";
        private const string NivarianPackage = "local.nivarian.mothership.commander";
        private static MethodInfo nativeLookup, optimizerLookup;
        private static Type fieldWarpType, fieldWarpVisualsType;

        static ParallelMapComponentCompatibility()
        {
            // Do not touch optional game/third-party APIs until both owners are active.
            if (!ModsConfig.IsActive(OptimizerPackage) || !ModsConfig.IsActive(NivarianPackage)) return;
            var harmony = new Harmony(CompatibilityOwner);
            MethodInfo warpTarget = null, visualsTarget = null;
            try
            {
                var optimizerPack = FindActiveMod(OptimizerPackage);
                var nivarianPack = FindActiveMod(NivarianPackage);
                if (optimizerPack == null || nivarianPack == null)
                    throw new InvalidOperationException("An enabled compatibility owner has no loaded ModContentPack.");

                Type optimizerCacheType = FindOwnedType(optimizerPack, "PerformanceOptimizer.ComponentCache");
                fieldWarpType = FindOwnedType(nivarianPack, "NivarianCommander.FieldWarp");
                fieldWarpVisualsType = FindOwnedType(nivarianPack, "NivarianCommander.FieldWarpVisuals");
                if (optimizerCacheType == null || fieldWarpType == null || fieldWarpVisualsType == null)
                    throw new TypeLoadException("A compatibility type is missing from its owning mod's assemblies.");

                // Resolve every API dependency before installing either patch.
                nativeLookup = FindGenericLookup(typeof(Map), "GetComponent", false, Type.EmptyTypes);
                optimizerLookup = FindGenericLookup(optimizerCacheType, "GetMapComponentFast", true, new[] { typeof(Map) });
                Type orderType = FindOwnedType(nivarianPack, "NivarianCommander.FieldWarpOrder");
                if (orderType == null)
                    throw new TypeLoadException("Nivarian field warp order type is missing.");
                warpTarget = FindStaticMethod(fieldWarpType, "For", orderType, typeof(Thing));
                visualsTarget = FindStaticMethod(fieldWarpVisualsType, "MaterialFor", typeof(Material), typeof(Thing), typeof(Material));
                var patch = new HarmonyMethod(typeof(ParallelMapComponentCompatibility), nameof(KeepNativeLookup))
                { priority = Priority.Last, after = new[] { OptimizerOwner } };

                // Install both as a single transaction. If either Harmony patch
                // fails, remove every patch owned here before logging the fallback.
                harmony.Patch(warpTarget, transpiler: patch);
                harmony.Patch(visualsTarget, transpiler: patch);
                if (!HasOwnedTranspiler(warpTarget) || !HasOwnedTranspiler(visualsTarget))
                    throw new InvalidOperationException("Both native lookup transpilers were not registered.");
                Log.Message("[TWLK] Nivarian parallel material lookup compatibility active; native map component reads preserved at two warp call sites.");
            }
            catch (Exception e)
            {
                bool visualsRemoved = RemoveTranspiler(harmony, visualsTarget);
                bool warpRemoved = RemoveTranspiler(harmony, warpTarget);
                if (visualsRemoved && warpRemoved)
                    Log.Warning("[TWLK] Nivarian parallel map lookup compatibility was not installed. " + e);
                else
                    Log.Error("[TWLK] Nivarian parallel map lookup compatibility failed and may retain a partial patch. " + e);
            }
        }

        private static ModContentPack FindActiveMod(string packageId) =>
            LoadedModManager.RunningModsListForReading.FirstOrDefault(m =>
                string.Equals(m?.PackageId, packageId, StringComparison.OrdinalIgnoreCase));

        private static Type FindOwnedType(ModContentPack pack, string fullName) => pack?.assemblies?.loadedAssemblies?
            .Select(assembly => assembly?.GetType(fullName, false))
            .SingleOrDefault(type => type != null);

        private static MethodInfo FindGenericLookup(Type owner, string name, bool isStatic, Type[] parameters)
        {
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly
                | (isStatic ? BindingFlags.Static : BindingFlags.Instance);
            return owner.GetMethods(flags).SingleOrDefault(method => method.Name == name && method.IsGenericMethodDefinition
                && method.GetGenericArguments().Length == 1 && method.ReturnType == method.GetGenericArguments()[0]
                && method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(parameters))
                ?? throw new MissingMethodException(owner.FullName, name);
        }

        private static MethodInfo FindStaticMethod(Type owner, string name, Type returnType, params Type[] parameters)
        {
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;
            return owner.GetMethods(flags).SingleOrDefault(method => method.Name == name && !method.IsGenericMethod
                && method.ReturnType == returnType
                && method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(parameters))
                ?? throw new MissingMethodException(owner.FullName, name);
        }

        private static bool RemoveTranspiler(Harmony harmony, MethodBase target)
        {
            if (target == null) return true;
            try
            {
                if (HasOwnedTranspiler(target))
                    harmony.Unpatch(target, HarmonyPatchType.Transpiler, CompatibilityOwner);
                return !HasOwnedTranspiler(target);
            }
            catch (Exception e)
            {
                Log.Error("[TWLK] Could not roll back the Nivarian compatibility patch on " + target + ". " + e);
                return false;
            }
        }

        private static bool HasOwnedTranspiler(MethodBase target) =>
            Harmony.GetPatchInfo(target)?.Transpilers?.Any(patch => patch.owner == CompatibilityOwner) == true;

        private static IEnumerable<CodeInstruction> KeepNativeLookup(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var rewritten = instructions.ToList();
            Type expectedComponent = __originalMethod.DeclaringType == fieldWarpType ? fieldWarpType :
                __originalMethod.DeclaringType == fieldWarpVisualsType ? fieldWarpVisualsType : null;
            if (expectedComponent == null)
                throw new InvalidOperationException("Unexpected Nivarian compatibility target: " + __originalMethod);

            bool foundLookup = false;
            foreach (var instruction in rewritten)
            {
                if ((instruction.opcode != OpCodes.Call && instruction.opcode != OpCodes.Callvirt)
                    || !(instruction.operand is MethodInfo method) || !method.IsGenericMethod)
                    continue;
                Type[] arguments = method.GetGenericArguments();
                if (arguments.Length != 1 || arguments[0] != expectedComponent)
                    continue;

                MethodInfo definition = method.GetGenericMethodDefinition();
                if (definition == optimizerLookup)
                {
                    instruction.opcode = OpCodes.Callvirt;
                    instruction.operand = nativeLookup.MakeGenericMethod(arguments);
                    foundLookup = true;
                }
                else if (definition == nativeLookup)
                {
                    // The optimizer may be disabled or may install its patch later.
                    foundLookup = true;
                }
            }
            if (!foundLookup)
                throw new InvalidOperationException("Expected map component lookup was not found in " + __originalMethod);
            return rewritten;
        }
    }
}
