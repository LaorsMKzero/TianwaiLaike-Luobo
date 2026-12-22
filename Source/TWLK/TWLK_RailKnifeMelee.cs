using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    /// <summary>
    /// Gives each modular weapon its own native melee tools. The tools stay in
    /// its VerbTracker so vanilla save/load IDs and shooting verbs remain stable;
    /// availability follows the installed side attachment on that exact instance.
    /// </summary>
    internal static class TWLK_RailKnifeMelee
    {
        internal const string AttachmentId = "TWLK_MLOKRailKnife";
        internal const string BladeToolId = "TWLK_MLOKRailKnife_Blade";
        internal const string PointToolId = "TWLK_MLOKRailKnife_Point";
        // 2026-10-16 author values, before the native quality/pawn modifiers.
        internal const float Damage = 19f;
        internal const float ArmorPenetration = 0.36f;

        private sealed class InstanceTools
        {
            internal List<Tool> original;
            internal int originalCount;
            internal List<Tool> combined;
            internal float damageFactor;
        }

        private static readonly ConditionalWeakTable<CompEquippable, InstanceTools> tools =
            new ConditionalWeakTable<CompEquippable, InstanceTools>();

        internal static bool Supports(ThingWithComps weapon)
        {
            return weapon != null && (weapon.GetComp<Comp_TWLK_SingleShotFireModes>() != null ||
                weapon.GetComp<Comp_TWLK_Autocannon>() != null);
        }

        internal static bool Installed(ThingWithComps weapon)
        {
            if (weapon == null) return false;
            var rifle = weapon.GetComp<Comp_TWLK_SingleShotFireModes>();
            if (rifle != null) return rifle.railKnifeAttachment == AttachmentId || rifle.specialAttachment == AttachmentId;
            var cannon = weapon.GetComp<Comp_TWLK_Autocannon>();
            return cannon != null && (cannon.railKnifeAttachment == AttachmentId || cannon.specialAttachment == AttachmentId);
        }

        internal static bool IsKnifeTool(Tool tool)
        {
            return tool != null && (tool.id == BladeToolId || tool.id == PointToolId);
        }

        internal static float DamageFactor(ThingWithComps weapon)
        {
            var rifle = weapon?.GetComp<Comp_TWLK_SingleShotFireModes>();
            var cannon = weapon?.GetComp<Comp_TWLK_Autocannon>();
            if (rifle == null && cannon == null) return 1f;
            string barrel = rifle != null ? rifle.barrelAttachment : cannon.barrelAttachment;
            string muzzle = rifle != null ? rifle.muzzleAttachment : cannon.muzzleAttachment;
            bool shortBarrel = TWLK_MuzzleAttachments.BarrelKind(barrel) == "Short";
            bool suppressed = (rifle?.UsesSuppressedSound ?? false) ||
                TWLK_WeaponAttachmentProfiles.HasSuppressor(muzzle) ||
                TWLK_ExtensionRegistry.Attachment(barrel)?.suppressor == true ||
                (barrel != null && (barrel.EndsWith("_Suppressed", StringComparison.Ordinal) ||
                    barrel.EndsWith("_Suppressor", StringComparison.Ordinal) ||
                    barrel.EndsWith("_SuppressorBarrel", StringComparison.Ordinal)));
            // The two bonuses add (+50% bare muzzle, +100% short barrel).
            // Native quality/pawn modifiers still run after this base Tool power.
            return 1f + (suppressed ? 0f : .5f) + (shortBarrel ? 1f : 0f);
        }

        internal static List<Tool> ToolsFor(CompEquippable equippable, List<Tool> original)
        {
            if (!Supports(equippable?.parent)) return original;
            var state = tools.GetValue(equippable, _ => new InstanceTools());
            int count = original?.Count ?? 0;
            float factor = DamageFactor(equippable.parent);
            if (state.combined != null && ReferenceEquals(state.original, original) && state.originalCount == count)
            {
                // Retain Tool identities referenced by existing native verbs.
                // The final factor includes barrel, muzzle and fixed suppression.
                if (state.damageFactor != factor)
                    foreach (Tool tool in state.combined)
                        if (IsKnifeTool(tool)) tool.power = Damage * factor;
                state.damageFactor = factor;
                return state.combined;
            }

            // Add independent knife Tool objects to a new list: never modify a
            // shared ThingDef tool or the vanilla knife definition.
            var knife = DefDatabase<ThingDef>.GetNamedSilentFail("MeleeWeapon_Knife");
            if (knife?.tools == null) return original;
            var combined = original == null ? new List<Tool>() : new List<Tool>(original);
            foreach (var template in knife.tools)
            {
                bool cut = template.capacities?.Exists(c => c.defName == "Cut") == true;
                bool stab = template.capacities?.Exists(c => c.defName == "Stab") == true;
                if (!cut && !stab) continue;
                combined.Add(new Tool
                {
                    id = cut ? BladeToolId : PointToolId,
                    label = template.label,
                    labelNoLocation = template.labelNoLocation,
                    untranslatedLabel = template.untranslatedLabel,
                    capacities = new List<ToolCapacityDef>(template.capacities),
                    power = Damage * factor,
                    armorPenetration = ArmorPenetration,
                    cooldownTime = template.cooldownTime,
                    chanceFactor = template.chanceFactor,
                    alwaysTreatAsWeapon = template.alwaysTreatAsWeapon,
                    soundMeleeHit = template.soundMeleeHit,
                    soundMeleeMiss = template.soundMeleeMiss
                });
            }
            state.original = original;
            state.originalCount = count;
            state.combined = combined;
            state.damageFactor = factor;
            return combined;
        }
    }

    // Existing VerbTracker tools may be used without fetching Tools again after
    // a modification. Refresh only our knife at the native damage entry point.
    [HarmonyPatch(typeof(VerbProperties), nameof(VerbProperties.AdjustedMeleeDamageAmount),
        new Type[] { typeof(Tool), typeof(Pawn), typeof(Thing), typeof(HediffComp_VerbGiver) })]
    internal static class TWLK_Patch_RailKnife_DamagePower
    {
        private static void Prefix(Tool tool, Thing equipment)
        {
            if (TWLK_RailKnifeMelee.IsKnifeTool(tool) && equipment is ThingWithComps weapon &&
                TWLK_RailKnifeMelee.Supports(weapon))
                tool.power = TWLK_RailKnifeMelee.Damage * TWLK_RailKnifeMelee.DamageFactor(weapon);
        }
    }

    [HarmonyPatch(typeof(CompEquippable), nameof(CompEquippable.Tools), MethodType.Getter)]
    internal static class TWLK_Patch_RailKnife_InstanceTools
    {
        private static void Postfix(CompEquippable __instance, ref List<Tool> __result)
        {
            __result = TWLK_RailKnifeMelee.ToolsFor(__instance, __result);
        }
    }

    [HarmonyPatch(typeof(Verb), nameof(Verb.Available))]
    internal static class TWLK_Patch_RailKnife_Available
    {
        private static void Postfix(Verb __instance, ref bool __result)
        {
            if (__result && TWLK_RailKnifeMelee.IsKnifeTool(__instance.tool))
                __result = TWLK_RailKnifeMelee.Installed(__instance.EquipmentSource);
        }
    }

    // Vanilla weapon information workers read ThingDef.tools rather than the
    // actual CompEquippable. Scope their tool enumeration to the concrete request
    // while retaining vanilla weighting, damage, penetration and explanations.
    [HarmonyPatch]
    internal static class TWLK_Patch_RailKnife_InfoRequest
    {
        [ThreadStatic] internal static ThingWithComps weapon;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var type in new[] { typeof(StatWorker_MeleeAverageDPS), typeof(StatWorker_MeleeAverageArmorPenetration) })
            {
                MethodInfo value = TWLK_PatchSafety.ResolveTarget("railknife-stat-value:" + type.Name,
                    type, "GetValueUnfinalized", typeof(float), new[] { typeof(StatRequest), typeof(bool) });
                MethodInfo explanation = TWLK_PatchSafety.ResolveTarget("railknife-stat-explanation:" + type.Name,
                    type, "GetExplanationUnfinalized", typeof(string), new[] { typeof(StatRequest), typeof(ToStringNumberSense) });
                if (value != null) yield return value;
                if (explanation != null) yield return explanation;
            }
        }

        private static void Prefix(StatRequest req, out ThingWithComps __state)
        {
            __state = weapon;
            var candidate = req.Thing as ThingWithComps;
            weapon = TWLK_RailKnifeMelee.Installed(candidate) || candidate?.GetComp<Comp_TWLK_MeleeModular>() != null ? candidate : null;
        }

        private static Exception Finalizer(Exception __exception, ThingWithComps __state)
        {
            weapon = __state;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(VerbUtility), nameof(VerbUtility.GetAllVerbProperties))]
    internal static class TWLK_Patch_RailKnife_InfoTools
    {
        private static void Prefix(ref List<Tool> tools)
        {
            var weapon = TWLK_Patch_RailKnife_InfoRequest.weapon;
            if (weapon != null && ReferenceEquals(tools, weapon.def.tools))
            {
                var equippable = weapon.GetComp<CompEquippable>();
                if (equippable != null) tools = weapon.GetComp<Comp_TWLK_MeleeModular>() is Comp_TWLK_MeleeModular melee
                    ? melee.ToolsFor(tools) : TWLK_RailKnifeMelee.ToolsFor(equippable, tools);
            }
        }
    }
}
