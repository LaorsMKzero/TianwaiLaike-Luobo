using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    /// <summary>
    /// 改装材料：按配件研究档 T0–T5，仅对相对当前配置有变化的槽计费。
    /// </summary>
    public static class TWLK_AttachmentEconomy
    {
        public const int TierNone = -1;

        public struct Cost
        {
            public int steel;
            public int plasteel;
            public int componentIndustrial;
            public int componentSpacer;
            public int changedSlots;
            private Dictionary<ThingDef, int> additionalMaterials;
            public IEnumerable<KeyValuePair<ThingDef, int>> AdditionalMaterials =>
                additionalMaterials == null ? (IEnumerable<KeyValuePair<ThingDef, int>>)Array.Empty<KeyValuePair<ThingDef, int>>()
                    : new System.Collections.ObjectModel.ReadOnlyDictionary<ThingDef, int>(additionalMaterials);

            public void AddMaterial(ThingDef def, int count)
            {
                if (def == null || count <= 0) throw new ArgumentException("Material requires a ThingDef and positive count.");
                if (def == ThingDefOf.Steel) steel += count;
                else if (def == ThingDefOf.Plasteel) plasteel += count;
                else if (def == ThingDefOf.ComponentIndustrial) componentIndustrial += count;
                else if (def == ThingDefOf.ComponentSpacer) componentSpacer += count;
                else
                {
                    additionalMaterials = additionalMaterials == null ? new Dictionary<ThingDef, int>() : new Dictionary<ThingDef, int>(additionalMaterials);
                    additionalMaterials.TryGetValue(def, out int previous);
                    additionalMaterials[def] = previous + count;
                }
            }

            public bool IsEmpty =>
                steel <= 0 &&
                plasteel <= 0 &&
                componentIndustrial <= 0 &&
                componentSpacer <= 0 &&
                changedSlots <= 0 && (additionalMaterials == null || additionalMaterials.Count == 0);

            public void AddAttachmentTier(int tier)
            {
                if (tier < 0)
                {
                    return;
                }

                changedSlots++;
                switch (tier)
                {
                    case 0:
                        steel += 15;
                        break;
                    case 1:
                        steel += 20;
                        plasteel += 5;
                        break;
                    case 2:
                        steel += 10;
                        plasteel += 10;
                        break;
                    case 3:
                        plasteel += 15;
                        componentIndustrial += 1;
                        break;
                    case 4:
                        plasteel += 20;
                        componentIndustrial += 3;
                        break;
                    default:
                        plasteel += 40;
                        componentIndustrial += 1;
                        componentSpacer += 1;
                        break;
                }
            }
        }

        public static int TierForResearch(string researchDefName)
        {
            if (string.IsNullOrEmpty(researchDefName))
            {
                return TierNone;
            }

            switch (researchDefName)
            {
                case TWLK_ResearchUnlocks.BasicWeapons:
                case TWLK_ResearchUnlocks.BasicErgonomics:
                case TWLK_ResearchUnlocks.PersonalDefense:
                case TWLK_ResearchUnlocks.ModularParts:
                case TWLK_ResearchUnlocks.BasicSights:
                    return 0;
                case TWLK_ResearchUnlocks.MilitaryWeapons:
                case TWLK_ResearchUnlocks.MilitaryErgonomics:
                case TWLK_ResearchUnlocks.MilitaryModular:
                    return 1;
                case TWLK_ResearchUnlocks.HeavyMilitaryWeapons:
                    return 2;
                case TWLK_ResearchUnlocks.AdvancedErgonomics:
                case TWLK_ResearchUnlocks.AdvancedWeaponParts:
                    return 3;
                case TWLK_ResearchUnlocks.AdvancedWeapons:
                case TWLK_ResearchUnlocks.AdvancedModular:
                case TWLK_ResearchUnlocks.AdvancedElectronics:
                    return 4;
                case TWLK_ResearchUnlocks.ExperimentalWeapons:
                    return 5;
                default:
                    return 5;
            }
        }

        public static int TierForAttachment(string defName)
        {
            if (TWLK_ResearchProgression.TryPart(defName, out var planned)) return planned.MaterialTier;
            if (string.IsNullOrEmpty(defName))
            {
                return TierNone;
            }

            return TierForResearch(TWLK_ResearchUnlocks.ResearchForAttachment(defName));
        }

        public static void AccumulateSlotChange(ref Cost cost, string current, string next)
        {
            if (TWLK_TacticalAttachments.IsPair(current) || TWLK_TacticalAttachments.IsPair(next))
            {
                AccumulateSlotChange(ref cost, TWLK_TacticalAttachments.ForRail(current, null, false), TWLK_TacticalAttachments.ForRail(next, null, false));
                AccumulateSlotChange(ref cost, TWLK_TacticalAttachments.ForRail(current, null, true), TWLK_TacticalAttachments.ForRail(next, null, true));
                return;
            }
            if (TWLK_CommonAttachmentRemoval.IsRemoved(next) ||
                string.Equals(TWLK_CommonParts.BaseLaserId(current), TWLK_CommonParts.BaseLaserId(next)))
            {
                return;
            }

            // 卸下/清空不计费；装上新配件按新配件档计费。
            if (string.IsNullOrEmpty(next))
            {
                return;
            }

            var extension = TWLK_ExtensionRegistry.Attachment(next);
            // Legacy built-in parts have no AttachmentDef. Extension parts are
            // always charged or exempted by their actual owning package.
            if (TWLK_Mod.DevMode && (extension != null ? TWLK_DevEcology.InRecipes(extension)
                : TWLK_DevEcology.InRecipePackage(TWLK_DevEcology.PackageId))) return;
            if (extension != null && extension.costList != null)
            {
                cost.changedSlots++;
                foreach (var material in extension.costList) cost.AddMaterial(material.thingDef, material.count);
            }
            else cost.AddAttachmentTier(extension != null ? extension.materialTier : TierForAttachmentSafe(next));
        }

        private static int TierForAttachmentSafe(string defName)
        {
            int tier = TierForAttachment(defName);
            return tier < 0 ? 0 : tier;
        }

        public static Cost CostForRifleChange(
            string curBarrel, string curFeed, string curSight, string curGrip, string curSpecial,
            string nextBarrel, string nextFeed, string nextSight, string nextGrip, string nextSpecial, string oldMuzzle = null, string newMuzzle = null,
            string oldRailKnife = null, string newRailKnife = null)
        {
            TWLK_TacticalAttachments.NormalizeLegacy(ref curSpecial, ref oldRailKnife);
            TWLK_TacticalAttachments.NormalizeLegacy(ref nextSpecial, ref newRailKnife);
            Cost cost = default;
            AccumulateSlotChange(ref cost, curBarrel, nextBarrel);
            AccumulateSlotChange(ref cost, curFeed, nextFeed);
            AccumulateSlotChange(ref cost, curSight, nextSight);
            AccumulateSlotChange(ref cost, curGrip, nextGrip);
            AccumulateSlotChange(ref cost, curSpecial, nextSpecial);
            AccumulateSlotChange(ref cost, oldMuzzle, newMuzzle);
            AccumulateSlotChange(ref cost, oldRailKnife, newRailKnife);
            return cost;
        }

        public static Cost CostForAutocannonChange(
            string curBarrel, string curFeed, string curSight, string curGrip, string curSpecial,
            string nextBarrel, string nextFeed, string nextSight, string nextGrip, string nextSpecial,
            string oldMuzzle = null, string newMuzzle = null, string oldRailKnife = null, string newRailKnife = null)
        {
            return CostForRifleChange(
                curBarrel, curFeed, curSight, curGrip, curSpecial,
                nextBarrel, nextFeed, nextSight, nextGrip, nextSpecial, oldMuzzle, newMuzzle, oldRailKnife, newRailKnife);
        }

        public static string FormatCost(Cost cost)
        {
            if (cost.IsEmpty)
            {
                return TWLK_Translation.Get("TWLK_Economy_CostNone");
            }

            StringBuilder sb = new StringBuilder();
            sb.Append(TWLK_Translation.Get("TWLK_Economy_RequiredMaterials"));
            bool any = false;
            any |= AppendPart(sb, any, TWLK_Translation.Get("TWLK_Material_Steel"), cost.steel);
            any |= AppendPart(sb, any, TWLK_Translation.Get("TWLK_Material_Plasteel"), cost.plasteel);
            any |= AppendPart(sb, any, TWLK_Translation.Get("TWLK_Material_Component"), cost.componentIndustrial);
            any |= AppendPart(sb, any, TWLK_Translation.Get("TWLK_Material_AdvancedComponent"), cost.componentSpacer);
            foreach (var material in cost.AdditionalMaterials)
                any |= AppendPart(sb, any, material.Key.LabelCap, material.Value);
            if (!any)
            {
                sb.Append(TWLK_Translation.Get("TWLK_None"));
            }

            if (cost.changedSlots > 0)
            {
                sb.Append(TWLK_Translation.Get("TWLK_Economy_ChangedSlots"));
                sb.Append(cost.changedSlots);
            }

            return sb.ToString();
        }

        private static bool AppendPart(StringBuilder sb, bool any, string label, int count)
        {
            if (count <= 0)
            {
                return false;
            }

            if (any)
            {
                sb.Append(" + ");
            }

            sb.Append(label);
            sb.Append(' ');
            sb.Append(count);
            return true;
        }

        public static int CountAvailable(Map map, ThingDef def)
        {
            if (map == null || def == null)
            {
                return 0;
            }

            int count = 0;
            List<Thing> things = map.listerThings.ThingsOfDef(def);
            for (int i = 0; i < things.Count; i++)
                if (CanConsume(things[i], map)) count += things[i].stackCount;
            return count;
        }

        public static bool HasMaterials(Map map, Cost cost, out string missing)
        {
            missing = null;
            if (map == null)
            {
                missing = TWLK_Translation.Get("TWLK_Economy_NoMap");
                return false;
            }

            if (cost.steel > 0 && CountAvailable(map, ThingDefOf.Steel) < cost.steel)
            {
                missing = TWLK_Translation.Format("TWLK_Economy_MissingMaterial", TWLK_Translation.Get("TWLK_Material_Steel"), cost.steel);
                return false;
            }

            if (cost.plasteel > 0 && CountAvailable(map, ThingDefOf.Plasteel) < cost.plasteel)
            {
                missing = TWLK_Translation.Format("TWLK_Economy_MissingMaterial", TWLK_Translation.Get("TWLK_Material_Plasteel"), cost.plasteel);
                return false;
            }

            if (cost.componentIndustrial > 0 &&
                CountAvailable(map, ThingDefOf.ComponentIndustrial) < cost.componentIndustrial)
            {
                missing = TWLK_Translation.Format("TWLK_Economy_MissingMaterial", TWLK_Translation.Get("TWLK_Material_Component"), cost.componentIndustrial);
                return false;
            }

            if (cost.componentSpacer > 0 &&
                CountAvailable(map, ThingDefOf.ComponentSpacer) < cost.componentSpacer)
            {
                missing = TWLK_Translation.Format("TWLK_Economy_MissingMaterial", TWLK_Translation.Get("TWLK_Material_AdvancedComponent"), cost.componentSpacer);
                return false;
            }

            foreach (var material in cost.AdditionalMaterials)
                if (CountAvailable(map, material.Key) < material.Value)
                {
                    missing = TWLK_Translation.Format("TWLK_Economy_MissingMaterial", material.Key.LabelCap, material.Value);
                    return false;
                }
            return true;
        }

        public static bool TryConsumeMaterials(Map map, Cost cost)
        {
            return TryApplyWithMaterials(map, cost, () => true, out _);
        }

        private static bool CanConsume(Thing thing, Map map) =>
            thing != null && !thing.Destroyed && thing.Spawned && thing.Map == map &&
            thing.stackCount > 0 && !thing.IsForbidden(Faction.OfPlayer) &&
            (thing.Faction == null || thing.Faction == Faction.OfPlayer);

        private sealed class MaterialPart
        {
            internal Thing Source;
            internal Thing Held;
            internal int Count;
            internal IntVec3 Cell;
        }

        private static bool Plan(Map map, ThingDef def, int count, List<MaterialPart> plan)
        {
            int remaining = count;
            List<Thing> things = map.listerThings.ThingsOfDef(def);
            for (int i = things.Count - 1; i >= 0 && remaining > 0; i--)
            {
                Thing thing = things[i];
                if (!CanConsume(thing, map)) continue;
                int take = Mathf.Min(remaining, thing.stackCount);
                plan.Add(new MaterialPart { Source = thing, Count = take, Cell = thing.Position });
                remaining -= take;
            }
            return remaining <= 0;
        }

        // Build the complete plan before taking anything. Keep split stacks alive
        // until the synchronous apply succeeds, so false/exception can return them.
        public static bool TryApplyWithMaterials(Map map, Cost cost, Func<bool> apply, out string failReason)
        {
            failReason = null;
            if (apply == null) return false;
            if (cost.IsEmpty) return apply();
            if (!HasMaterials(map, cost, out failReason)) return false;
            var plan = new List<MaterialPart>();
            if (!Plan(map, ThingDefOf.Steel, cost.steel, plan) ||
                !Plan(map, ThingDefOf.Plasteel, cost.plasteel, plan) ||
                !Plan(map, ThingDefOf.ComponentIndustrial, cost.componentIndustrial, plan) ||
                !Plan(map, ThingDefOf.ComponentSpacer, cost.componentSpacer, plan))
            {
                failReason = TWLK_Translation.Get("TWLK_Economy_ConsumeFailed");
                return false;
            }

            foreach (var material in cost.AdditionalMaterials)
                if (!Plan(map, material.Key, material.Value, plan))
                {
                    failReason = TWLK_Translation.Get("TWLK_Economy_ConsumeFailed");
                    return false;
                }

            bool applied = false;
            try
            {
                foreach (MaterialPart part in plan)
                {
                    if (!CanConsume(part.Source, map) || part.Source.stackCount < part.Count)
                    {
                        failReason = TWLK_Translation.Get("TWLK_Economy_ConsumeFailed");
                        return false;
                    }
                    part.Held = part.Source.SplitOff(part.Count);
                    if (part.Held == null || part.Held.stackCount != part.Count)
                    {
                        failReason = TWLK_Translation.Get("TWLK_Economy_ConsumeFailed");
                        return false;
                    }
                }
                applied = apply();
                return applied;
            }
            finally
            {
                foreach (MaterialPart part in plan)
                {
                    Thing held = part.Held;
                    if (held == null || held.Destroyed) continue;
                    if (applied) held.Destroy(DestroyMode.Vanish);
                    else
                    {
                        if (part.Source != held && CanConsume(part.Source, map))
                            part.Source.TryAbsorbStack(held, respectStackLimit: true);
                        if (!held.Destroyed && !held.Spawned)
                            GenPlace.TryPlaceThing(held, part.Cell, map, ThingPlaceMode.Near);
                    }
                }
            }
        }

        public static bool TryValidateAndConsume(
            Pawn pawn,
            Map map,
            Cost cost,
            out string failReason)
        {
            failReason = null;
            if (cost.IsEmpty)
            {
                return true;
            }

            if (!HasMaterials(map, cost, out string missing))
            {
                failReason = missing;
                return false;
            }

            if (!TryConsumeMaterials(map, cost))
            {
                failReason = TWLK_Translation.Get("TWLK_Economy_ConsumeFailed");
                return false;
            }

            return true;
        }
    }
}
