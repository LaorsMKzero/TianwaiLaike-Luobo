using System.Runtime.CompilerServices;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace TWLK
{
    // Job itself owns the saved weapon target. The draft follows queued/current
    // jobs and is committed only after successful installation.
    internal static class TWLK_AttachmentInstallState
    {
        private static readonly ConditionalWeakTable<Job, TWLK_AttachmentVisualAdjustment> Drafts =
            new ConditionalWeakTable<Job, TWLK_AttachmentVisualAdjustment>();
        private static readonly ConditionalWeakTable<Job, TWLK_ModificationRequest> Requests =
            new ConditionalWeakTable<Job, TWLK_ModificationRequest>();

        internal static void SetRequest(Job job, Thing weapon, TWLK_ModificationRequest request, TWLK_AttachmentVisualAdjustment draft)
        {
            Set(job, weapon, draft);
            Requests.Remove(job);
            var savedRequest = request.Clone();
            if (savedRequest.NormalizeLegacyKnifeSlots() && Drafts.TryGetValue(job, out var savedDraft))
                savedDraft.MigrateLegacyKnife();
            Requests.Add(job, savedRequest);
            job.count = TWLK_ModificationRequest.JobMarker;
        }

        internal static TWLK_ModificationRequest RequestFor(Job job)
        {
            if (job != null && Requests.TryGetValue(job, out var request)) return request;
            return null;
        }

        internal static bool TryRifleLoadout(Job job, string profile, out TWLK_BattleRifleLoadout loadout)
        {
            var request = RequestFor(job);
            if (request != null) return request.TryRifle(profile, out loadout);
            loadout = job.count == TWLK_ModificationRequest.JobMarker ? null
                : TWLK_BattleRifleAttachmentUtility.DecodeLoadout(profile, job.count);
            TWLK_AttachmentSelection.Migrate(profile, loadout);
            return loadout != null;
        }

        internal static bool TryAutocannonLoadout(Job job, out TWLK_AutocannonLoadout loadout)
        {
            var request = RequestFor(job);
            if (request == null)
            {
                loadout = job.count == TWLK_ModificationRequest.JobMarker ? null
                    : TWLK_AutocannonAttachmentUtility.DecodeLoadout(job.count);
                TWLK_AttachmentSelection.Migrate(loadout);
                return loadout != null;
            }
            loadout = null;
            if (!request.TryRifle("Autocannon", out var rifle)) return false;
            loadout = new TWLK_AutocannonLoadout { barrel = rifle.barrel, feed = rifle.feed, sight = rifle.sight,
                grip = rifle.grip, special = rifle.special, muzzle = rifle.muzzle, railKnife = rifle.railKnife };
            return true;
        }

        internal static void Set(Job job, Thing weapon, TWLK_AttachmentVisualAdjustment draft)
        {
            job.targetB = weapon;
            Drafts.Remove(job);
            if (draft != null) Drafts.Add(job, draft.Clone());
        }

        internal static void Apply(Job job, TWLK_AttachmentVisualAdjustment destination)
        {
            if (Drafts.TryGetValue(job, out var draft)) destination.CopyFrom(draft);
        }

        internal static void Clear(Job job)
        {
            Drafts.Remove(job);
            Requests.Remove(job);
        }

        internal static void Copy(Job source, Job clone)
        {
            Drafts.Remove(clone);
            if (Drafts.TryGetValue(source, out var draft)) Drafts.Add(clone, draft.Clone());
            Requests.Remove(clone);
            if (Requests.TryGetValue(source, out var request)) Requests.Add(clone, request.Clone());
        }

        internal static void ExposeData(Job job)
        {
            if (job.count != TWLK_ModificationRequest.JobMarker && RequestFor(job) == null &&
                job.def?.driverClass != typeof(JobDriver_TWLK_InstallBattleRifleAttachment) &&
                job.def?.driverClass != typeof(JobDriver_TWLK_InstallAutocannonAttachment)) return;
            Drafts.TryGetValue(job, out var draft);
            Scribe_Deep.Look(ref draft, "TWLK_installAdjustment");
            Requests.TryGetValue(job, out var request);
            Scribe_Deep.Look(ref request, "TWLK_modificationRequest");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                if (request != null && request.NormalizeLegacyKnifeSlots() && draft != null)
                {
                    draft = draft.Clone();
                    draft.MigrateLegacyKnife();
                }
                Drafts.Remove(job);
                if (draft != null) Drafts.Add(job, draft);
                Requests.Remove(job);
                if (request != null) Requests.Add(job, request);
            }
        }
    }

    [HarmonyPatch(typeof(Job), nameof(Job.ExposeData))]
    public static class TWLK_Patch_AttachmentInstallJob_ExposeData
    {
        public static void Postfix(Job __instance) => TWLK_AttachmentInstallState.ExposeData(__instance);
    }

    [HarmonyPatch(typeof(Job), nameof(Job.Clear))]
    public static class TWLK_Patch_AttachmentInstallJob_Clear
    {
        public static void Prefix(Job __instance) => TWLK_AttachmentInstallState.Clear(__instance);
    }

    [HarmonyPatch(typeof(Job), nameof(Job.Clone))]
    public static class TWLK_Patch_AttachmentInstallJob_Clone
    {
        public static void Postfix(Job __instance, Job __result) => TWLK_AttachmentInstallState.Copy(__instance, __result);
    }
}
