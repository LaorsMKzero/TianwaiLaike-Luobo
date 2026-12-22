using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace TWLK
{
    public static partial class TWLK_TiantuHealthMigration
    {
        // Tick-time classifier: no LINQ, collection creation or AllAbilities
        // cache query. Temporary/orphan cast verbs identify their own Ability.
        private static bool HasForbiddenReference(Pawn pawn, Ability ability, Verb verb)
        {
            if (Forbidden(ability)) return true;
            if (verb == null) return false;
            if (verb is Verb_CastAbility cast && Forbidden(cast.Ability)) return true;
            List<Ability> permanent = pawn.abilities?.abilities;
            if (permanent == null || permanent.Count == 0) return false;
            for (int i = 0; i < permanent.Count; i++)
                if (Forbidden(permanent[i]) && permanent[i].verb == verb) return true;
            return false;
        }

        private static bool HasPendingForbiddenReferences(Pawn pawn)
        {
            Job current = pawn.CurJob;
            if (current != null && HasForbiddenReference(pawn, current.ability, current.verbToUse)) return true;
            JobQueue queue = pawn.jobs?.jobQueue;
            if (queue != null)
                for (int i = 0; i < queue.Count; i++)
                {
                    Job job = queue[i].job;
                    if (job != null && HasForbiddenReference(pawn, job.ability, job.verbToUse)) return true;
                }
            return pawn.stances?.curStance is Stance_Busy busy && HasForbiddenReference(pawn, null, busy.verb);
        }

        private static HashSet<Verb> OfficialVerbs(Pawn pawn)
        {
            return new HashSet<Verb>(pawn.abilities?.abilities.Where(Forbidden).Select(a => a.verb)
                ?? Enumerable.Empty<Verb>());
        }

        // Reference-only: no hediff/ability removal, need refresh, resources or
        // version write. Public native cleanup preserves the carried Thing.
        private static bool ClearForbiddenReferences(Pawn pawn, HashSet<Verb> known)
        {
            if (!UnityData.IsInMainThread || Scribe.mode != LoadSaveMode.Inactive)
                return false;
            Job current = pawn.CurJob;
            Job[] queued = pawn.jobs?.jobQueue?.Select(q => q.job).Where(j => j != null).ToArray() ?? new Job[0];
            Job[] cancel = queued.Where(j => RefersToTarget(j, known)).ToArray();
            bool cancelCurrent = RefersToTarget(current, known);
            bool cancelStance = pawn.stances?.curStance is Stance_Busy busy && ForbiddenVerb(busy.verb, known);
            if (!cancelCurrent && cancel.Length == 0 && !cancelStance) return true;
            if (!pawn.Spawned || pawn.jobs == null) return false;
            Thing carried = pawn.carryTracker?.CarriedThing;
            Job[] preserveQueued = queued.Except(cancel).ToArray();

            foreach (Job job in cancel)
                if (job != current)
                    pawn.jobs.EndCurrentOrQueuedJob(job, JobCondition.InterruptForced,
                        startNewJob: false, canReturnToPool: false);
            if (cancelCurrent)
            {
                // Suspendable jobs are temporarily enqueued by this native API;
                // exact extraction below removes only that same old job.
                pawn.jobs.SuspendCurrentJob(JobCondition.InterruptForced,
                    cancelBusyStances: cancelStance, carryThingAfterJobOverride: true);
                pawn.jobs.EndCurrentOrQueuedJob(current, JobCondition.InterruptForced,
                    startNewJob: false, canReturnToPool: false);
                int duplicateBudget = pawn.jobs.jobQueue.Count;
                while (pawn.jobs.jobQueue.Contains(current))
                {
                    if (duplicateBudget-- <= 0)
                        throw new InvalidOperationException("Forbidden duplicate-job cleanup exceeded its initial queue budget.");
                    int beforeCount = pawn.jobs.jobQueue.Count;
                    pawn.jobs.EndCurrentOrQueuedJob(current, JobCondition.InterruptForced,
                        startNewJob: false, canReturnToPool: false);
                    if (pawn.jobs.jobQueue.Count >= beforeCount)
                        throw new InvalidOperationException("Forbidden duplicate-job cleanup made no native queue progress.");
                }
            }
            if (pawn.stances?.curStance is Stance_Busy remaining && ForbiddenVerb(remaining.verb, known))
                pawn.stances.CancelBusyStanceHard();

            if (RefersToTarget(pawn.CurJob, known)
                || pawn.jobs.jobQueue.Any(q => RefersToTarget(q.job, known))
                || (pawn.stances?.curStance is Stance_Busy final && ForbiddenVerb(final.verb, known)))
                throw new InvalidOperationException("Forbidden cast reference survived native safety cleanup.");
            if ((!cancelCurrent && pawn.CurJob != current)
                || !pawn.jobs.jobQueue.Select(q => q.job).SequenceEqual(preserveQueued)
                || pawn.carryTracker?.CarriedThing != carried)
                throw new InvalidOperationException("Cast safety cleanup changed unrelated work or carried Thing.");
            Log.Message("[TWLK] Health migration reference safety pawn=" + pawn.ThingID +
                " canceledJobs=" + (cancel.Length + (cancelCurrent ? 1 : 0)) +
                " canceledStance=" + cancelStance + " carryPreserved=true markerUnchanged=true");
            return true;
        }

        private static void ReportSafetyFailure(Pawn pawn, Exception ex)
        {
            Game game = Current.Game;
            if (game == null) return;
            Pending pending = PendingByGame.GetValue(game, _ => new Pending());
            lock (pending.Gate)
                if (!pending.SafetyErrors.Add(pawn)) return;
            Log.Error("[TWLK] Forbidden cast entry held closed; reference safety incomplete pawn=" +
                pawn?.ThingID + " marker unchanged. " + ex);
        }

        // Called only by the completed-load callback. Unlike ordinary Drain,
        // ShouldWaitForEvent is intentionally not a guard: native async load
        // runs these callbacks before clearing its currentEvent, then forces a
        // tick. Scribe/maps are complete and this callback is on the main thread.
        internal static void LoadReferenceBarrier(Game owner)
        {
            if (owner != Current.Game || !UnityData.IsInMainThread || Scribe.mode != LoadSaveMode.Inactive
                || Current.ProgramState != ProgramState.Playing) return;
            if (!PendingByGame.TryGetValue(owner, out Pending pending)) return;
            Pawn[] pawns;
            lock (pending.Gate)
            {
                if (pending.LoadReferenceBarrierDone) return;
                pending.LoadReferenceBarrierDone = true;
                pawns = pending.Due.Keys.ToArray();
            }
            // A finite load-time reference pass, independent of8/frame HEALTH
            // work. No marker or health state is committed here.
            foreach (Pawn pawn in pawns)
            {
                if (pawn == null || pawn.Dead || pawn.Destroyed || !TWLK_TiantuPsychicPolicy.IsTiantu(pawn)) continue;
                if (!HasPendingForbiddenReferences(pawn)) continue;
                try { ClearForbiddenReferences(pawn, OfficialVerbs(pawn)); }
                catch (Exception ex) { ReportSafetyFailure(pawn, ex); }
            }
        }

        internal static bool BlockForbiddenDriver(JobDriver driver)
        {
            Pawn pawn = driver?.pawn;
            Job job = driver?.job;
            if (job == null || (job.ability == null && job.verbToUse == null)
                || !TWLK_TiantuPsychicPolicy.IsTiantu(pawn)) return false;
            if (!HasForbiddenReference(pawn, job.ability, job.verbToUse)) return false;
            // Always block this exact forbidden driver's original execution,
            // including orphan and temporary-source powers after version1.
            if (pawn.CurJob == job)
            {
                try { ClearForbiddenReferences(pawn, OfficialVerbs(pawn)); }
                catch (Exception ex) { ReportSafetyFailure(pawn, ex); }
            }
            return true;
        }

        internal static bool BlockForbiddenWarmup(Stance_Warmup warmup)
        {
            Pawn pawn = warmup?.stanceTracker?.pawn;
            Verb verb = warmup?.verb;
            if (verb == null || !TWLK_TiantuPsychicPolicy.IsTiantu(pawn)
                || !HasForbiddenReference(pawn, null, verb)) return false;
            try { ClearForbiddenReferences(pawn, OfficialVerbs(pawn)); }
            catch (Exception ex) { ReportSafetyFailure(pawn, ex); }
            return true;
        }

        internal static MethodInfo DriverTarget(string name, Type result, params Type[] args)
        {
            MethodInfo method = TWLK_PatchSafety.ExactMethod(typeof(JobDriver), name, result, args);
            if (method == null) throw new MissingMethodException("[TWLK] Exact forbidden-cast safety target changed: " + name);
            return method;
        }
    }

    [HarmonyPatch]
    public static class TWLK_HealthMigrationDriverTicks
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return TWLK_TiantuHealthMigration.DriverTarget(nameof(JobDriver.DriverTick), typeof(void));
            yield return TWLK_TiantuHealthMigration.DriverTarget(nameof(JobDriver.DriverTickInterval), typeof(void), typeof(int));
        }
        public static bool Prefix(JobDriver __instance) => !TWLK_TiantuHealthMigration.BlockForbiddenDriver(__instance);
    }

    [HarmonyPatch]
    public static class TWLK_HealthMigrationFirstToilGuard
    {
        public static MethodBase TargetMethod() => TWLK_TiantuHealthMigration.DriverTarget("CheckCurrentToilEndOrFail", typeof(bool));
        public static bool Prefix(JobDriver __instance, ref bool __result)
        {
            if (!TWLK_TiantuHealthMigration.BlockForbiddenDriver(__instance)) return true;
            __result = true; return false;
        }
    }

    [HarmonyPatch(typeof(Stance_Warmup), nameof(Stance_Warmup.StanceTick))]
    public static class TWLK_HealthMigrationWarmupGuard
    {
        public static bool Prefix(Stance_Warmup __instance) => !TWLK_TiantuHealthMigration.BlockForbiddenWarmup(__instance);
    }
}
