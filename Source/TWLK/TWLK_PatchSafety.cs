using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace TWLK
{
    // Startup/load-tail diagnostics only. No per-tick patch enumeration, no
    // assumption that another owner's presence is a conflict.
    public static class TWLK_PatchSafety
    {
        private sealed class Expected
        {
            internal MethodBase Target;
            internal MethodInfo Method;
            internal string Owner;
            internal HarmonyPatchType Kind;
            internal HarmonyMethod Metadata;
            internal bool Retried;
        }
        private static readonly List<Expected> expected = new List<Expected>();
        private static readonly ConcurrentDictionary<string, string> states = new ConcurrentDictionary<string, string>();
        private static bool finalized;
        public static IReadOnlyDictionary<string, string> States => states;

        public static void Run(string feature, Action operation)
        {
            try { operation(); states[feature] = "operation-returned; installed targets audited separately"; }
            catch (Exception exception) { Failure(feature, exception); }
        }

        private static void Failure(string feature, Exception exception)
        {
            states[feature] = "degraded: " + exception.GetType().Name;
            Log.Error("[TWLK] Patch feature " + feature + " failed; other features continue. " + exception);
        }

        public static void ApplyClasses(Harmony harmony, Assembly assembly)
        {
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException exception)
            {
                types = exception.Types.Where(type => type != null).ToArray();
                Failure("assembly-type-discovery", exception);
            }
            foreach (Type type in types.OrderBy(type => type.FullName, StringComparer.Ordinal))
            {
                if (!type.IsDefined(typeof(HarmonyPatch), false)) continue;
                try
                {
                    var patched = harmony.CreateClassProcessor(type).Patch();
                    states[type.FullName] = patched == null || patched.Count == 0 ? "no-target-or-not-applicable" : "installed";
                }
                catch (Exception exception)
                {
                    // Preserve this owner ID and all other classes. Removing an
                    // entire owner here would disable unrelated critical hooks.
                    try { RollbackClass(harmony, type); }
                    catch (Exception rollbackException) { Failure(type.FullName + ":rollback-enumeration", rollbackException); }
                    Failure(type.FullName, exception);
                }
            }
        }

        private static IEnumerable<Patch> Patches(Patches info)
        {
            return info == null ? Enumerable.Empty<Patch>() : info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers);
        }

        private static IEnumerable<Patch> PatchesOfKind(Patches info, HarmonyPatchType kind)
        {
            if (info == null) return Enumerable.Empty<Patch>();
            if (kind == HarmonyPatchType.Prefix) return info.Prefixes;
            if (kind == HarmonyPatchType.Postfix) return info.Postfixes;
            if (kind == HarmonyPatchType.Transpiler) return info.Transpilers;
            return info.Finalizers;
        }

        private static void RollbackClass(Harmony harmony, Type type)
        {
            foreach (MethodBase target in harmony.GetPatchedMethods().ToArray())
                foreach (Patch patch in Patches(Harmony.GetPatchInfo(target)).ToArray())
                    if (patch.owner == harmony.Id && patch.PatchMethod.DeclaringType == type)
                        try { harmony.Unpatch(target, patch.PatchMethod); }
                        catch (Exception exception) { Failure(type.FullName + ":rollback", exception); }
        }

        public static void CaptureOwned(Harmony harmony)
        {
            // Called once per explicitly registered owner at startup, never a
            // search of every external mod from a render/tick callback.
            foreach (MethodBase target in harmony.GetPatchedMethods().ToArray())
            {
                var info = Harmony.GetPatchInfo(target);
                if (info == null) continue;
                Capture(target, info.Prefixes, HarmonyPatchType.Prefix, harmony.Id);
                Capture(target, info.Postfixes, HarmonyPatchType.Postfix, harmony.Id);
                Capture(target, info.Transpilers, HarmonyPatchType.Transpiler, harmony.Id);
                Capture(target, info.Finalizers, HarmonyPatchType.Finalizer, harmony.Id);
            }
        }

        private static void Capture(MethodBase target, IEnumerable<Patch> patches, HarmonyPatchType kind, string owner)
        {
            foreach (Patch patch in patches.Where(patch => patch.owner == owner))
                if (!expected.Any(entry => entry.Target == target && entry.Method == patch.PatchMethod && entry.Owner == owner && entry.Kind == kind))
                    expected.Add(new Expected { Target = target, Method = patch.PatchMethod, Owner = owner, Kind = kind,
                        Metadata = new HarmonyMethod(patch.PatchMethod) { priority = patch.priority, before = patch.before, after = patch.after } });
        }

        public static void ForgetOwner(string owner)
        {
            expected.RemoveAll(entry => entry.Owner == owner);
        }

        public static void InstallLoadAudit(Harmony harmony)
        {
            MethodInfo target = ExactMethod(typeof(Game), "FinalizeInit", typeof(void), Type.EmptyTypes);
            if (target == null) { Log.Error("[TWLK] FinalizeInit patch verification unavailable; startup verification remains active."); return; }
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(TWLK_PatchSafety), nameof(AfterFinalize)));
        }
        private static void AfterFinalize()
        {
            if (finalized) return;
            finalized = true;
            LongEventHandler.ExecuteWhenFinished(() => Verify(true));
        }

        public static void Verify(bool allowOneRepair)
        {
            int missing = 0, restored = 0;
            foreach (Expected entry in expected.ToArray())
            {
                bool exists = PatchesOfKind(Harmony.GetPatchInfo(entry.Target), entry.Kind).Any(patch => patch.owner == entry.Owner && patch.PatchMethod == entry.Method);
                if (exists) continue;
                missing++;
                string key = entry.Method.DeclaringType.FullName + "::" + entry.Method.Name;
                if (allowOneRepair && !entry.Retried)
                {
                    entry.Retried = true;
                    try
                    {
                        var harmony = new Harmony(entry.Owner);
                        harmony.Patch(entry.Target,
                            prefix: entry.Kind == HarmonyPatchType.Prefix ? entry.Metadata : null,
                            postfix: entry.Kind == HarmonyPatchType.Postfix ? entry.Metadata : null,
                            transpiler: entry.Kind == HarmonyPatchType.Transpiler ? entry.Metadata : null,
                            finalizer: entry.Kind == HarmonyPatchType.Finalizer ? entry.Metadata : null);
                        exists = PatchesOfKind(Harmony.GetPatchInfo(entry.Target), entry.Kind).Any(patch => patch.owner == entry.Owner && patch.PatchMethod == entry.Method);
                        if (exists) { restored++; states[key] = "registration-restored-once"; }
                    }
                    catch (Exception exception) { Failure(key + ":repair", exception); }
                }
                if (!exists)
                {
                    states[key] = "degraded: expected patch missing";
                    Log.Error("[TWLK] Required installed hook missing: " + key + " -> " + entry.Target + ". No gameplay action was replayed; damage/immunity/ammo guarantees for this hook are unavailable.");
                }
            }
            Log.Message("[TWLK] Fixed-target patch audit: expected=" + expected.Count + " missing=" + missing + " restored=" + restored + " repairAllowed=" + allowOneRepair + ". This verifies registration, not cross-mod semantic compatibility.");
        }

        public static void Supported(string feature, string reason)
        {
            states[feature] = "validated: " + reason;
            Log.Message("[TWLK] " + feature + ": " + reason);
        }

        public static void Degraded(string feature, string reason)
        {
            states[feature] = "degraded: " + reason;
            Log.Error("[TWLK] " + feature + ": " + reason + ". Original game path remains; the affected custom behavior is NOT guaranteed.");
        }

        public static MethodInfo ResolveTarget(string feature, Type type, string name, Type result, Type[] parameters, bool declaredOnly = false)
        {
            MethodInfo method = declaredOnly ? AccessTools.DeclaredMethod(type, name, parameters) : AccessTools.Method(type, name, parameters);
            if (method != null && !method.ContainsGenericParameters && method.ReturnType == result) return method;
            Degraded(feature, "missing exact target " + type.FullName + "." + name + "(" + string.Join(",", parameters.Select(parameter => parameter.FullName).ToArray()) + ") -> " + result.FullName);
            return null;
        }

        public static MethodInfo ExactMethod(Type type, string name, Type result, Type[] parameters)
        {
            MethodInfo method = AccessTools.DeclaredMethod(type, name, parameters);
            return method != null && method.ReturnType == result ? method : null;
        }

        public static Func<T, TValue> FieldGetter<T, TValue>(string name, Func<T, TValue> fallback = null)
        {
            try
            {
                FieldInfo field = AccessTools.Field(typeof(T), name);
                if (field != null && !field.IsStatic && field.FieldType == typeof(TValue))
                {
                    var source = Expression.Parameter(typeof(T), "source");
                    return Expression.Lambda<Func<T, TValue>>(Expression.Field(source, field), source).Compile();
                }
                // A public, exactly typed owner property is an explicit API
                // alternative; do not pick an arbitrary same-typed field.
                PropertyInfo property = AccessTools.Property(typeof(T), "Pawn");
                if (typeof(TValue) == typeof(Pawn) && property?.PropertyType == typeof(TValue) && property.GetIndexParameters().Length == 0 && property.GetGetMethod() != null)
                {
                    var source = Expression.Parameter(typeof(T), "source");
                    return Expression.Lambda<Func<T, TValue>>(Expression.Property(source, property), source).Compile();
                }
            }
            catch (Exception exception)
            {
                Log.Warning("[TWLK] Field accessor unavailable: " + typeof(T).FullName + "." + name + ": " + exception.GetType().Name);
            }
            Log.Warning("[TWLK] Field accessor unavailable: " + typeof(T).FullName + "." + name + "; " + (fallback != null ? "using explicit owner fallback." : "feature must report degraded; no guessed owner."));
            return fallback;
        }
    }
}
