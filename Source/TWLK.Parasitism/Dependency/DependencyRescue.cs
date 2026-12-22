using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TWLK.Parasitism
{
    public static class DependencyRescue
    {
        public static bool ValidPair(DependencyRecord r) => r?.Bound == true && r.dataLinkInitialized &&
            DataLinkUtility.Intact(r.host) && DependencyRules.EligibleSupportParticipant(r.tiantu);
        public static void Alarm(Pawn host, Thing attacker = null)
        {
            var r = DependencyApi.Component?.ForHost(host);
            if (r == null) return;
            if (DependencyComponent.Now >= r.rescueAlarmUntil)
                r.rescueThreat = null;
            if (attacker != null && attacker != host && attacker.HostileTo(r.tiantu)) r.rescueThreat = attacker;
            r.rescueAlarmUntil = DependencyComponent.Now + 1200;
            TryRespond(r, true);
        }
        private static bool SameHostJob(Pawn actor, Pawn host)
        {
            var j = actor.CurJob;
            if (j?.targetA.Pawn != host) return false;
            return (j.def == JobDefOf.Rescue && host.Downed && !host.InBed()) ||
                (j.def == JobDefOf.TendPatient && !host.InAggroMentalState && host.health.HasHediffsNeedingTend()) ||
                (j.def.defName == "TWLK_Dep_CalmHost" && host.InMentalState && !host.Downed);
        }
        public static bool TryRespond(DependencyRecord r, bool immediate = false)
        {
            if (r?.autoRescue != true || !ValidPair(r)) return false;
            Pawn actor = r.tiantu, host = r.host;
            if (!actor.Spawned || !host.Spawned || actor.Map != host.Map || actor.Downed || actor.InMentalState ||
                !DependencyRules.AwakeInWorld(actor) || actor.jobs == null) return false;
            if (SameHostJob(actor, host)) return true;
            if (!immediate && actor.CurJob?.loadID == r.rescueJobId && DependencyComponent.Now < r.rescueJobUntil)
                return true;
            bool alarm = DependencyComponent.Now < r.rescueAlarmUntil;
            bool injured = HealthAIUtility.ShouldBeTendedNowByPlayer(host);
            if (!host.Downed && !host.InMentalState && !host.IsBurning() && !injured && !alarm) return false;
            if (!actor.CanReach(host, PathEndMode.Touch, Danger.Deadly)) return false;
            Job response = null;
            if (host.IsBurning() && !actor.WorkTagIsDisabled(WorkTags.Firefighting))
            {
                var fire = host.GetAttachment(ThingDefOf.Fire);
                if (fire != null && actor.CanReserve(fire)) response = JobMaker.MakeJob(JobDefOf.BeatFire, fire);
            }
            if (response == null && host.Downed && !host.InBed() &&
                !actor.WorkTagIsDisabled(WorkTags.Caring) && actor.CanReserve(host))
            {
                var bed = RestUtility.FindBedFor(host, actor, false, false, host.GuestStatus);
                if (bed != null && host.CanReserve(bed))
                {
                    response = JobMaker.MakeJob(JobDefOf.Rescue, host, bed); response.count = 1;
                }
            }
            // Never attack the host, including a berserk or socially fighting host.
            if (response == null && host.InMentalState && !host.Downed &&
                !actor.WorkTagIsDisabled(WorkTags.Social) && actor.CanReserve(host))
                response = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("TWLK_Dep_CalmHost"), host);
            if (response == null && alarm && !host.Downed) response = Defend(actor, host, r.rescueThreat);
            if (response == null && injured && !host.InAggroMentalState &&
                !actor.WorkTagIsDisabled(WorkTags.Caring) && actor.CanReserve(host))
            {
                response = new WorkGiver_Tend().JobOnThing(actor, host, true);
                // The native driver supports field tending and keeps its medicine policy.
                if (response != null) response.draftedTend = !host.InBed();
            }
            if (response == null && alarm)
            {
                response = JobMaker.MakeJob(JobDefOf.Goto, host.Position);
                response.expiryInterval = 180;
            }
            if (response == null) return false;
            if (actor.CurJob?.def == response.def && actor.CurJob.targetA == response.targetA &&
                (response.def == JobDefOf.AttackStatic || response.def == JobDefOf.AttackMelee ||
                 response.def == JobDefOf.Goto || response.def == JobDefOf.BeatFire)) return true;
            response.checkOverrideOnExpire = true;
            if (!actor.jobs.TryTakeOrderedJob(response, JobTag.Misc)) return false;
            r.rescueJobId = actor.CurJob?.loadID ?? -1;
            r.rescueJobUntil = DependencyComponent.Now + 180;
            return true;
        }
        private static Job Defend(Pawn actor, Pawn host, Thing threat)
        {
            if (threat == null || threat == host || threat.Destroyed || !threat.Spawned || threat.Map != actor.Map ||
                !threat.HostileTo(actor) || (threat is Pawn p && (p.Dead || p.Downed))) return null;
            var verb = actor.TryGetAttackVerb(threat, false);
            if (verb == null || actor.WorkTagIsDisabled(WorkTags.Violent)) return null;
            Job job;
            if (verb.IsMeleeAttack)
            {
                if (!actor.CanReach(threat, PathEndMode.Touch, Danger.Deadly)) return null;
                job = JobMaker.MakeJob(JobDefOf.AttackMelee, threat);
            }
            else if (verb.CanHitTargetFrom(actor.Position, threat))
            {
                job = JobMaker.MakeJob(JobDefOf.AttackStatic, threat);
                job.maxNumStaticAttacks = 4; job.endIfCantShootTargetFromCurPos = true;
            }
            else
            {
                if (!CastPositionFinder.TryFindCastPosition(new CastPositionRequest {
                    caster = actor, target = threat, verb = verb,
                    maxRangeFromTarget = verb.verbProps.range, wantCoverFromTarget = true
                }, out var cell)) return null;
                job = JobMaker.MakeJob(JobDefOf.Goto, cell);
            }
            job.expiryInterval = 180;
            return job;
        }
    }

    public sealed class JobDriver_CalmHost : JobDriver
    {
        private Pawn Host => job.targetA.Pawn;
        private bool Valid
        {
            get
            {
                var r = DependencyApi.Component?.Find(pawn);
                return r?.autoRescue == true && r.host == Host && DependencyRescue.ValidPair(r);
            }
        }
        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            Valid && pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => !Valid || !Host.InMentalState || Host.Dead || Host.Downed || pawn.InMentalState);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            // The bound target gets 200% social effectiveness: half the ordinary contact time.
            var calm = Toils_General.WaitWith(TargetIndex.A, 600, true, false, false, TargetIndex.A, PathEndMode.Touch);
            calm.activeSkill = () => SkillDefOf.Social;
            yield return calm;
            yield return Toils_General.Do(() => {
                if (Valid && Host.InMentalState) Host.MentalState.RecoverFromState();
            });
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    public static class DependencyRescueGizmoPatch
    {
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, Pawn __instance)
        {
            if (__result != null) foreach (var gizmo in __result) yield return gizmo;
            var r = DependencyApi.Component?.Find(__instance);
            if (!DependencyRescue.ValidPair(r)) yield break;
            yield return new Command_Toggle {
                defaultLabel = "TWLK_Link_AutoRescue".Translate(),
                defaultDesc = "TWLK_Link_AutoRescueTip".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Icons/Medical/NoMeds", false) ?? ThingDefOf.MedicineIndustrial.uiIcon,
                isActive = () => r.autoRescue,
                toggleAction = () => { r.autoRescue = !r.autoRescue; if (r.autoRescue) DependencyRescue.TryRespond(r, true); }
            };
        }
    }
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.PostApplyDamage))]
    public static class DependencyHostAttackedPatch
    {
        public static void Postfix(Pawn __instance, DamageInfo dinfo)
        {
            if (!__instance.Dead && dinfo.Def.ExternalViolenceFor(__instance)) DependencyRescue.Alarm(__instance, dinfo.Instigator);
        }
    }
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Notify_Downed))]
    public static class DependencyHostDownedPatch
    {
        public static void Postfix(Pawn __instance) => DependencyRescue.Alarm(__instance);
    }
    [HarmonyPatch(typeof(MentalStateHandler), nameof(MentalStateHandler.TryStartMentalState))]
    public static class DependencyHostMentalStatePatch
    {
        public static void Postfix(bool __result, Pawn ___pawn)
        { if (__result) DependencyRescue.Alarm(___pawn); }
    }
    [HarmonyPatch(typeof(Verb), nameof(Verb.TryStartCastOn), new[] { typeof(LocalTargetInfo), typeof(LocalTargetInfo),
        typeof(bool), typeof(bool), typeof(bool), typeof(bool) })]
    public static class DependencyHostTargetedPatch
    {
        public static void Postfix(Verb __instance, LocalTargetInfo castTarg, bool __result)
        {
            if (!__result || __instance.verbProps?.violent != true) return;
            Pawn host = castTarg.Pawn;
            if (host != null && __instance.Caster != host && __instance.Caster?.HostileTo(host) == true)
                DependencyRescue.Alarm(host, __instance.Caster);
        }
    }
}
