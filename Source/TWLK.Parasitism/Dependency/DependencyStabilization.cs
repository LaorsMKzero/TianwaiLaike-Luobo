using System.Collections.Generic;
using RimWorld;
using Verse;

namespace TWLK.Parasitism
{
    public sealed class RecipeDef_StabilizeCore : RecipeDef
    {
        public override System.Collections.Generic.IEnumerable<StatDrawEntry> SpecialDisplayStats(StatRequest req)
        {
            foreach (var entry in base.SpecialDisplayStats(req)) yield return entry;
            yield return new StatDrawEntry(StatCategoryDefOf.Basics, "TWLK_Dep_StabilizeDuration".Translate(),
                "TWLK_Dep_StabilizeDurationValue".Translate(), "TWLK_Dep_StabilizeDetails".Translate(), 3000);
        }
    }
    // A native medical bill, not a new active ability or self-operated rescue.
    public sealed class Recipe_StabilizePersonalityCore : Recipe_Surgery
    {
        public const string DefName = "TWLK_Dep_StabilizeCore";

        public override bool AvailableOnNow(Thing thing, BodyPartRecord part = null) =>
            thing is Pawn pawn && base.AvailableOnNow(thing, part) &&
            DependencyApi.Component?.CanStabilize(pawn) == true;

        public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(Pawn pawn, RecipeDef recipe)
        {
            if (DependencyApi.Component?.CanStabilize(pawn) != true) yield break;
            BodyPartRecord brain = pawn.health?.hediffSet.GetBrain();
            if (brain != null) yield return brain;
        }

        public override void ApplyOnPawn(Pawn pawn, BodyPartRecord part, Pawn billDoer,
            List<Thing> ingredients, Bill bill)
        {
            if (billDoer == null || billDoer == pawn || pawn?.health?.hediffSet.GetBrain() != part) return;
            // Revalidate the actual completion time: a bill queued before expiry grants no grace period.
            DependencyApi.Component?.Stabilize(pawn, billDoer);
        }
    }
}
