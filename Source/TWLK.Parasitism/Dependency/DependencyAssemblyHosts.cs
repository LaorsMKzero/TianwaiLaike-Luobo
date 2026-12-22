using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace TWLK.Parasitism
{
    // Once the chamber takes ownership, the pawn is already suspended.
    // Settle while the original pawn is still on the map or in a carrier.
    [HarmonyPatch(typeof(Comp_TWLK_TiantuAssemblyFacility), nameof(Comp_TWLK_TiantuAssemblyFacility.TryAcceptEnteringPawn))]
    internal static class DependencyRebindAdmissionPatch
    {
        private static bool Prefix(Comp_TWLK_TiantuAssemblyFacility __instance, Pawn pawn, ref bool __result)
        {
            if (pawn == null || !__instance.IsRebindProject || __instance.SelectedRebindPawn != pawn) return true;
            if (DependencyApi.Component?.CheckRebindDeadline(pawn) == true) return true;
            __result = false;
            return false;
        }
    }

    // The manufacturing owner still handles escrow, reservations, admission and release.
    // These bridges expand only the binding route; human conversion keeps its own policy.
    [HarmonyPatch(typeof(Comp_TWLK_TiantuAssemblyFacility), nameof(Comp_TWLK_TiantuAssemblyFacility.CanSelectDonor))]
    public static class DependencyAssemblyHostSelectionPatch
    {
        private static readonly MethodInfo ReservedElsewhere = AccessTools.Method(
            typeof(Comp_TWLK_TiantuAssemblyFacility), "ReservedElsewhere");
        public static bool Prefix(Comp_TWLK_TiantuAssemblyFacility __instance, Pawn pawn,
            bool ___committed, ref bool __result)
        {
            if (!__instance.IsBindingProject) return true;
            __result = __instance.IsCollecting && !___committed && __instance.Donor == null &&
                pawn != null && !pawn.Dead && !pawn.Destroyed &&
                TWLK_AssemblyHostBinding.Bind != null && TWLK_AssemblyHostBinding.HostBlockedReason != null &&
                TWLK_AssemblyHostBinding.HostBlockedReason(pawn) == null &&
                !(bool)ReservedElsewhere.Invoke(__instance, new object[] { pawn });
            return false;
        }
    }

    [HarmonyPatch]
    public static class DependencyAssemblyHostMenuPatch
    {
        public static MethodBase TargetMethod() => AccessTools.Method(typeof(Dialog_TWLK_AssemblyFacility), "PickDonor");
        public static bool Prefix(Dialog_TWLK_AssemblyFacility __instance)
        {
            var facility = __instance.Facility;
            var process = facility?.Assembly;
            if (process?.IsBindingProject != true || facility.Map == null) return true;
            var options = facility.Map.mapPawns.AllPawnsSpawned.Where(process.CanSelectDonor)
                .OrderBy(p => p.LabelShortCap).Select(p => new FloatMenuOption(
                    p.LabelShortCap + (p.Downed ? "TWLK_ProcessDowned".Translate() : ""), () => {
                        if (!process.OrderDonorEntry(p))
                            Messages.Message("TWLK_ProcessHostUnavailable".Translate(), MessageTypeDefOf.RejectInput, false);
                    })).ToList();
            if (options.Count == 0) options.Add(new FloatMenuOption("TWLK_ProcessHostUnavailable".Translate(), null));
            Find.WindowStack.Add(new FloatMenu(options));
            return false;
        }
    }

    [HarmonyPatch(typeof(Comp_TWLK_TiantuAssemblyFacility), nameof(Comp_TWLK_TiantuAssemblyFacility.OrderDonorEntry))]
    public static class DependencyAssemblyHostEntryPatch
    {
        public static bool Prefix(Comp_TWLK_TiantuAssemblyFacility __instance, Pawn pawn, ref bool __result)
        {
            if (__instance.IsRebindProject && __instance.SelectedRebindPawn == pawn)
            {
                __result = pawn != null && __instance.OrderRebindEntry(pawn);
                return false;
            }
            if (!__instance.IsBindingProject || pawn == null || pawn.IsColonistPlayerControlled) return true;
            __result = pawn.Spawned && pawn.Map == __instance.parent.Map && !pawn.InAggroMentalState &&
                __instance.CanSelectDonor(pawn);
            // Uncontrolled hosts enter through the existing carrier job, never a player order on a captive.
            if (__result) __instance.SelectedDonor = pawn;
            return false;
        }
    }

    [HarmonyPatch]
    public static class DependencyAssemblyHostCarryPatch
    {
        public static MethodBase TargetMethod() => AccessTools.Method(typeof(WorkGiver_TWLK_AssemblySupply), "FindJob");
        public static bool Prefix(Pawn pawn, Thing t, ref Job __result)
        {
            var assembly = t?.TryGetComp<Comp_TWLK_TiantuAssemblyFacility>();
            bool rebind = assembly?.IsRebindProject == true;
            Pawn host = rebind ? assembly.SelectedRebindPawn ?? assembly.SelectedDonor : assembly?.SelectedDonor;
            if (assembly?.IsBindingProject != true || host == null ||
                (!rebind && host.IsColonistPlayerControlled) || rebind && host.IsColonistPlayerControlled && !host.Downed) return true;
            if (!assembly.IsCollecting || !host.Spawned || host.Map != pawn.Map || host.InAggroMentalState ||
                t.IsForbidden(pawn) || !assembly.CanAcceptEnteringPawn(host) ||
                !pawn.CanReserveAndReach(t, PathEndMode.InteractionCell, Danger.Some) ||
                !pawn.CanReserveAndReach(host, PathEndMode.OnCell, Danger.Some)) return true;
            __result = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("TWLK_AssemblyCarryDonor"), host, t);
            __result.count = 1;
            return false;
        }
    }
}
