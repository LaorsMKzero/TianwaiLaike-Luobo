using System.Collections.Generic;
using RimWorld;
using Verse;

namespace TWLK.Parasitism
{
    // One cached stage per affected pawn; never mutate a shared HediffDef/stage.
    public sealed class Hediff_Dependency : HediffWithComps
    {
        private float consciousness = 1f, other = 1f;
        private HediffStage cached;
        public float ConsciousnessFactor => consciousness;
        public float OtherFactor => other;
        public override string Description
        {
            get
            {
                var component = DependencyApi.Component;
                if (def.defName == "TWLK_Dep_SelfState")
                {
                    var record = component?.Find(pawn);
                    if (record != null)
                        return (record.Bound ? "TWLK_Dep_CompleteNumbers" : "TWLK_Dep_MassNumbers").Translate();
                }
                else if (def.defName == "TWLK_Dep_HostState")
                {
                    return "TWLK_Dep_HostNumbers".Translate();
                }
                return base.Description;
            }
        }
        public override HediffStage CurStage
        {
            get
            {
                if (DependencyTradeScope.ExcludesStage(pawn, def.defName)) return null;
                if (cached == null)
                {
                    cached = new HediffStage { capMods = new List<PawnCapacityModifier>() };
                    // This is only the independent core-decay effect. Five dependency
                    // capacities are multiplied after the native result, without stat factors.
                    AddCapacity(cached, "Consciousness", consciousness);
                    if (def.defName == "TWLK_Dep_HostState")
                        cached.painOffset = DependencyRules.HostPain * UnityEngine.Mathf.Clamp01(
                            (1f - other) / (1f - DependencyRules.HostOther));
                }
                return cached;
            }
        }
        private static void AddCapacity(HediffStage stage, string name, float factor)
        {
            if (factor == 1f) return;
            var capacity = DefDatabase<PawnCapacityDef>.GetNamedSilentFail(name);
            if (capacity != null) stage.capMods.Add(new PawnCapacityModifier { capacity = capacity, postFactor = factor });
        }
        public void SetFactors(float c, float o)
        {
            if (consciousness == c && other == o) return;
            consciousness = c; other = o; cached = null;
            pawn?.health?.Notify_HediffChanged(this);
        }
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref consciousness, "TWLK_dependencyConsciousness", 1f);
            Scribe_Values.Look(ref other, "TWLK_dependencyOther", 1f);
            if (Scribe.mode == LoadSaveMode.PostLoadInit) cached = null;
        }
        public override string TipStringExtra => base.TipStringExtra + "\n" +
            "TWLK_Dep_Factors".Translate(other.ToStringPercent());
    }

    public sealed class ThoughtWorker_Dependency : ThoughtWorker
    {
        protected override ThoughtState CurrentStateInternal(Pawn p)
        {
            var c = DependencyApi.Component;
            if (c == null || p == null || p.Dead || p.Destroyed) return false;
            var r = c.Find(p);
            switch (def.defName)
            {
                case "TWLK_Dep_Fulfilled":
                    return r?.Bound == true ? ThoughtState.ActiveAtStage(r.origin == PersonalityOrigin.Complete ? 0 : 1) : ThoughtState.Inactive;
                case "TWLK_Dep_Jealous":
                    return r?.Bound == true && DependencyRules.HasAnotherLover(r.host, p);
                case "TWLK_Dep_Romance":
                    r = r ?? c.ForHost(p);
                    return r?.Bound == true && DependencyRules.Lovers(r.tiantu, r.host);
                case "TWLK_Dep_HostAdaptation":
                    r = c.ForHost(p);
                    return r?.Bound == true && !DependencyRules.Apart(r);
                case "TWLK_Dep_Separation":
                    r = r ?? c.ForHost(p);
                    int stage = r == null ? -1 : DependencyRules.SeparationStage(r.separatedTicks);
                    return stage >= 0 && DependencyRules.Apart(r) &&
                        (p == r.tiantu || DependencyRules.HostMissesTiantu(r))
                        ? ThoughtState.ActiveAtStage(stage) : ThoughtState.Inactive;
                case "TWLK_Dep_HostSeparationRelief":
                    r = c.ForHost(p);
                    return DependencyRules.Apart(r) && DependencyRules.HostRelieved(r) &&
                        DependencyRules.HostBurdenRemaining(r) > 0f;
                case "TWLK_Dep_Settled":
                    r = r ?? c.ForHost(p);
                    return r?.Bound == true && r.affinity >= .75f && DependencyRules.Together(r.tiantu, r.host);
                case "TWLK_Dep_Unravelling": return r?.Decaying == true;
                case "TWLK_Dep_RecoveryThought": return r != null && r.recoveryUntil > DependencyComponent.Now;
                default: return false;
            }
        }
        public override float MoodMultiplier(Pawn p) => def.defName == "TWLK_Dep_HostSeparationRelief"
            ? DependencyRules.HostBurdenRemaining(DependencyApi.Component?.ForHost(p)) : base.MoodMultiplier(p);
        public override string PostProcessDescription(Pawn p, string description)
        {
            Pawn host = DependencyApi.GetHost(p);
            if (host != null && def.defName == "TWLK_Dep_Fulfilled")
                description = description.Replace("{HOST}", host.LabelShortCap);
            return base.PostProcessDescription(p, description);
        }
    }
}
