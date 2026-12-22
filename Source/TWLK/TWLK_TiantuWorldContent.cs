using HarmonyLib;
using RimWorld;

namespace TWLK
{
    // raidsForbidden removes random raid candidates. Native quests and queued
    // incidents can supply a faction directly, so reject that path as well.
    [HarmonyPatch(typeof(IncidentWorker_RaidEnemy), "TryResolveRaidFaction")]
    internal static class TWLK_TiantuEnemyRaidsDisabled
    {
        private static bool Prefix(IncidentParms parms, ref bool __result)
        {
            FactionDef factionDef = parms?.faction?.def;
            if (factionDef == null || factionDef.categoryTag != "TWLK_Tiantu" ||
                !factionDef.raidsForbidden)
            {
                return true;
            }

            __result = false;
            return false;
        }
    }

    // Apply the volunteer faction's starting alliance only when the native relation
    // is first created. Diplomacy and saved goodwill remain entirely native after that.
    [HarmonyPatch(typeof(Faction), nameof(Faction.TryMakeInitialRelationsWith))]
    internal static class TWLK_TiantuInitialRelations
    {
        private static void Prefix(Faction __instance, Faction other, out bool __state)
        {
            __state = other != null && other != __instance &&
                __instance.RelationWith(other, true) == null;
        }

        private static void Postfix(Faction __instance, Faction other, bool __state)
        {
            if (!__state || other == null) return;
            Faction volunteer = __instance.def.defName == "TWLK_VolunteerFaction" ? __instance :
                other.def.defName == "TWLK_VolunteerFaction" ? other : null;
            Faction player = __instance.IsPlayer ? __instance : other.IsPlayer ? other : null;
            if (volunteer == null || player == null || volunteer == player) return;
            // Native SetRelation mirrors kind but not baseGoodwill in RimWorld 1.6.
            // Initial creation has already made both relation objects; initialize both.
            FactionRelation outward = volunteer.RelationWith(player, true);
            FactionRelation inward = player.RelationWith(volunteer, true);
            if (outward == null || inward == null) return;
            outward.baseGoodwill = inward.baseGoodwill = 75;
            outward.kind = inward.kind = FactionRelationKind.Ally;
        }
    }
}
