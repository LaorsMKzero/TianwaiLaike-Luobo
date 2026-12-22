using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK.Parasitism
{
    public sealed class Hediff_DataLink : Hediff_Implant
    {
        public const float MaximumDurability = 200f;
        private float durability = MaximumDurability;
        public Pawn linkedTiantu;
        internal bool suppressRemovalNotification;
        public float Durability => durability;
        public bool Broken => durability <= 0f;
        public override bool ShouldRemove => false;
        public override string LabelInBrackets => Broken ? "TWLK_Link_Broken".Translate().ToString() : base.LabelInBrackets;
        public override string TipStringExtra => base.TipStringExtra + "\n" +
            "TWLK_Link_DurabilityValue".Translate(durability.ToString("0.#"), MaximumDurability.ToString("0"));
        public override IEnumerable<StatDrawEntry> SpecialDisplayStats(StatRequest req)
        {
            foreach (var entry in base.SpecialDisplayStats(req)) yield return entry;
            yield return new StatDrawEntry(StatCategoryDefOf.Basics, "TWLK_Link_Durability".Translate(),
                durability.ToString("0.#") + " / 200", "TWLK_Link_Durability".Translate(), 4100);
            yield return new StatDrawEntry(StatCategoryDefOf.Basics, "TWLK_Link_TargetEffect".Translate(),
                Broken ? "—" : "200%", "TWLK_Link_TargetEffect".Translate(), 4090);
        }
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref durability, "TWLK_dataLinkDurability", MaximumDurability);
            Scribe_References.Look(ref linkedTiantu, "TWLK_linkedTiantu", true);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) durability = Mathf.Clamp(durability, 0f, MaximumDurability);
        }
        public float Absorb(float damage)
        {
            if (Broken || damage <= 0f) return 0f;
            float taken = Mathf.Min(durability, damage);
            durability = Mathf.Max(0f, durability - taken);
            pawn.health.Notify_HediffChanged(this);
            if (Broken) DependencyApi.Component?.NotifyDataLinkLost(pawn);
            return taken;
        }
        public override void PostRemoved()
        {
            base.PostRemoved();
            if (!suppressRemovalNotification) DependencyApi.Component?.NotifyDataLinkLost(pawn);
        }
    }

    public static class DataLinkUtility
    {
        public const string LinkDef = "TWLK_Dep_DataLink";
        public static Hediff_DataLink Get(Pawn pawn)
        {
            var hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null) return null;
            for (int i = 0; i < hediffs.Count; i++)
                if (hediffs[i] is Hediff_DataLink link) return link;
            return null;
        }
        public static bool Intact(Pawn host)
        {
            var link = Get(host);
            return link != null && !link.Broken && link.Part != null &&
                !host.health.hediffSet.PartIsMissing(link.Part);
        }
        // No item, install operation, trader stock, recipe or debug scenario entry is supplied.
        public static bool Install(Pawn host)
        {
            var brain = host?.health?.hediffSet?.GetBrain();
            var def = DefDatabase<HediffDef>.GetNamedSilentFail(LinkDef);
            if (brain == null || def == null || Get(host) != null) return false;
            var link = (Hediff_DataLink)HediffMaker.MakeHediff(def, host, brain);
            bool installed = false;
            try
            {
                host.health.AddHediff(link);
                installed = Get(host) == link && Intact(host);
                return installed;
            }
            finally
            {
                if (!installed) RollbackInstallation(host, link);
            }
        }
        internal static void RollbackInstallation(Pawn host, Hediff_DataLink link)
        {
            if (link == null || host?.health?.hediffSet?.hediffs.Contains(link) != true) return;
            link.suppressRemovalNotification = true;
            try { host.health.RemoveHediff(link); }
            finally { link.suppressRemovalNotification = false; }
        }
        internal static void Paralyze(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed || pawn.health == null) return;
            var def = DefDatabase<HediffDef>.GetNamedSilentFail("TWLK_Dep_LinkShock");
            if (def == null || pawn.health.hediffSet.HasHediff(def)) return;
            var shock = pawn.health.AddHediff(def);
            var timer = shock.TryGetComp<HediffComp_Disappears>();
            if (timer != null) timer.ticksToDisappear = Rand.RangeInclusive(2, 10) * DependencyRules.Day;
        }
        internal static void LossMemory(Pawn pawn, Pawn other, int opinion, bool isHost = false)
        {
            if (pawn == null || pawn.Dead || pawn.Destroyed || other == null || opinion == 0) return;
            var memories = pawn.needs?.mood?.thoughts?.memories;
            var def = DefDatabase<ThoughtDef>.GetNamedSilentFail("TWLK_Dep_LinkLoss");
            if (memories == null || def == null) return;
            var memory = (Thought_Memory)ThoughtMaker.MakeThought(def, opinion > 0 ? 0 : 1);
            memory.moodPowerFactor = Mathf.Clamp(Math.Abs(opinion) / 50f, 0f,
                isHost && opinion > 0 ? .5f : 2f);
            memories.TryGainMemory(memory, other);
        }
        internal static void ClampHostLossMemories(Pawn host)
        {
            var memories = host?.needs?.mood?.thoughts?.memories?.Memories;
            if (memories == null) return;
            for (int i = 0; i < memories.Count; i++)
            {
                var memory = memories[i];
                if (memory.def.defName == "TWLK_Dep_LinkLoss" && memory.CurStageIndex == 0 &&
                    memory.moodPowerFactor > .5f) memory.moodPowerFactor = .5f;
            }
        }
    }

    [HarmonyPatch]
    public static class DataLinkBrainDamagePatch
    {
        public static MethodBase TargetMethod() => AccessTools.Method(typeof(DamageWorker_AddInjury),
            "FinalizeAndAddInjury", new[] { typeof(Pawn), typeof(Hediff_Injury), typeof(DamageInfo), typeof(DamageWorker.DamageResult) });
        public static bool Prefix(Pawn pawn, Hediff_Injury injury, DamageInfo dinfo,
            DamageWorker.DamageResult result, ref float __result, out float __state)
        {
            __state = 0f;
            // Exact post-armour injury only: never count a whole multi-part hit twice.
            var link = DataLinkUtility.Get(pawn);
            if (link == null || link.Broken || injury.Part != link.Part || injury.Severity <= 0f ||
                !dinfo.Def.harmsHealth) return true;
            float absorbed = link.Absorb(injury.Severity);
            injury.Severity = Mathf.Max(0f, injury.Severity - absorbed);
            result.totalDamageDealt += absorbed;
            result.wounded = true;
            result.AddPart(pawn, injury.Part);
            if (injury.Severity > 0f) { __state = absorbed; return true; }
            __result = absorbed;
            return false;
        }
        public static void Postfix(ref float __result, float __state) => __result += __state;
    }

    [HarmonyPatch(typeof(ThingDef), nameof(ThingDef.AllRecipes), MethodType.Getter)]
    public static class DataLinkRemovalRecipePatch
    {
        public static void Postfix(ThingDef __instance, ref List<RecipeDef> __result)
        {
            if (__instance.race?.Humanlike != true || __result == null) return;
            var removal = DefDatabase<RecipeDef>.GetNamedSilentFail("TWLK_Dep_RemoveDataLink");
            // Only add this operation. Its native availability check still requires the implant.
            if (removal != null && !__result.Contains(removal)) __result.Add(removal);
        }
    }
}
