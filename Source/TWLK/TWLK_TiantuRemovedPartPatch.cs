using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace TWLK
{
    public enum TiantuBodySide
    {
        None,
        Left,
        Right
    }

    public static class TWLK_TiantuPartRemovalGuard
    {
        [ThreadStatic]
        private static bool active;

        [ThreadStatic]
        private static bool suppressMissingPartOnMechanicalHediffRemoval;

        public static bool Active
        {
            get { return active; }
        }

        public static bool IsActive
        {
            get { return active; }
        }

        public static bool SuppressMissingPartOnMechanicalHediffRemoval
        {
            get { return suppressMissingPartOnMechanicalHediffRemoval; }
            set { suppressMissingPartOnMechanicalHediffRemoval = value; }
        }

        public static void Begin()
        {
            active = true;
            suppressMissingPartOnMechanicalHediffRemoval = true;
        }

        public static void End()
        {
            active = false;
            suppressMissingPartOnMechanicalHediffRemoval = false;
        }

        public static void Run(Action action)
        {
            bool oldActive = active;
            bool oldSuppress = suppressMissingPartOnMechanicalHediffRemoval;

            active = true;
            suppressMissingPartOnMechanicalHediffRemoval = true;

            try
            {
                if (action != null)
                {
                    action();
                }
            }
            finally
            {
                active = oldActive;
                suppressMissingPartOnMechanicalHediffRemoval = oldSuppress;
            }
        }
    }

    public static class TWLK_TiantuMissingPartUtility
    {
        [ThreadStatic]
        private static bool suppressMissingPartCreationDuringInit;

        public static bool CanCreateMissingPartNow(Pawn pawn)
        {
            if (pawn == null)
            {
                return false;
            }

            if (suppressMissingPartCreationDuringInit)
            {
                return false;
            }

            if (TWLK_TiantuPartRemovalGuard.Active)
            {
                return false;
            }

            if (TWLK_TiantuPartRemovalGuard.SuppressMissingPartOnMechanicalHediffRemoval)
            {
                return false;
            }

            return true;
        }

        public static bool IsTiantuPawn(Pawn pawn)
        {
            return TWLK_TiantuUtility.IsTiantuPawn(pawn);
        }
        public static bool IsTiantuBlueTargetPart(BodyPartRecord part)
        {
            if (part == null || part.def == null)
            {
                return false;
            }

            string defName = part.def.defName;
            if (defName.NullOrEmpty())
            {
                return false;
            }

            return defName.Contains("TWLK_TiantuArmModule")
                || defName.Contains("TWLK_TiantuHandModule")
                || defName.Contains("TWLK_TiantuLegModule")
                || defName.Contains("TWLK_TiantuFootModule")
                || defName.Contains("TWLK_TiantuEyeModule")
                || defName.Contains("TWLK_TiantuShoulderModule")
                || defName.Contains("Arm")
                || defName.Contains("Hand")
                || defName.Contains("Leg")
                || defName.Contains("Foot")
                || defName.Contains("Eye")
                || defName.Contains("Shoulder");
        }

        public static bool IsTargetBluePart(Hediff hediff)
        {
            if (hediff == null || hediff.def == null)
            {
                return false;
            }

            return IsTargetBluePartDefName(hediff.def.defName);
        }

        public static bool IsTargetBluePartDefName(string defName)
        {
            if (defName.NullOrEmpty())
            {
                return false;
            }

            return defName == "TWLK_CompositeBionicShell"
                || defName == "TWLK_PowerCore"
                || defName == "TWLK_AutonomousPersonalityCore"
                || defName == "TWLK_BionicPowerArm"
                || defName == "TWLK_BionicPowerHand"
                || defName == "TWLK_BionicPowerLeg"
                || defName == "TWLK_BionicPowerFoot"
                || defName.Contains("TWLK_BionicPower")
                || defName.Contains("TWLK_Tiantu")
                || defName.Contains("Tiantu")
                || defName.Contains("Tiantu")
                || defName.Contains("Blue");
        }

        public static bool IsMechanicalAddedPart(Hediff hediff)
        {
            if (hediff == null || hediff.def == null)
            {
                return false;
            }

            if (hediff is Hediff_AddedPart)
            {
                return true;
            }

            string defName = hediff.def.defName;
            if (defName.NullOrEmpty())
            {
                return false;
            }

            return IsTargetBluePartDefName(defName)
                || defName.Contains("Bionic")
                || defName.Contains("Power")
                || defName.Contains("Module")
                || defName.Contains("Mechanical");
        }

        public static void SuppressMissingPartCreationDuringInit(Action action)
        {
            bool oldValue = suppressMissingPartCreationDuringInit;
            bool oldSuppress = TWLK_TiantuPartRemovalGuard.SuppressMissingPartOnMechanicalHediffRemoval;

            suppressMissingPartCreationDuringInit = true;
            TWLK_TiantuPartRemovalGuard.SuppressMissingPartOnMechanicalHediffRemoval = true;

            try
            {
                if (action != null)
                {
                    action();
                }
            }
            finally
            {
                suppressMissingPartCreationDuringInit = oldValue;
                TWLK_TiantuPartRemovalGuard.SuppressMissingPartOnMechanicalHediffRemoval = oldSuppress;
            }
        }

        public static void RemoveMissingPartOnPart(Pawn pawn, BodyPartRecord part)
        {
            if (pawn == null || pawn.health == null || pawn.health.hediffSet == null || part == null)
            {
                return;
            }

            List<Hediff> toRemove = new List<Hediff>();
            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;

            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff hediff = hediffs[i];

                if (hediff == null || hediff.def == null)
                {
                    continue;
                }

                if (hediff.Part != part)
                {
                    continue;
                }

                if (hediff is Hediff_MissingPart || hediff.def == HediffDefOf.MissingBodyPart)
                {
                    toRemove.Add(hediff);
                }
            }

            for (int i = toRemove.Count - 1; i >= 0; i--)
            {
                try
                {
                    if (pawn.health.hediffSet.hediffs.Contains(toRemove[i]))
                    {
                        pawn.health.RemoveHediff(toRemove[i]);
                    }
                }
                catch
                {
                }
            }

            RefreshHealth(pawn);
        }

        public static void RefreshHealth(Pawn pawn)
        {
            if (pawn == null || pawn.health == null || pawn.health.hediffSet == null)
            {
                return;
            }

            pawn.health.hediffSet.DirtyCache();

            if (pawn.health.capacities != null)
            {
                pawn.health.capacities.Notify_CapacityLevelsDirty();
            }
        }

        public static string SafePartLabel(BodyPartRecord part)
        {
            if (part == null)
            {
                return "null";
            }

            if (!part.Label.NullOrEmpty())
            {
                return part.Label;
            }

            if (part.def != null && !part.def.defName.NullOrEmpty())
            {
                return part.def.defName;
            }

            return "unknown";
        }

        public static bool HasMissingPartHediff(Pawn pawn, BodyPartRecord part)
        {
            if (pawn == null || pawn.health == null || pawn.health.hediffSet == null || part == null)
            {
                return false;
            }

            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff hediff = hediffs[i];
                if (hediff != null && hediff.Part == part && (hediff is Hediff_MissingPart || hediff.def == HediffDefOf.MissingBodyPart))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool HasMechanicalPartOnPart(Pawn pawn, BodyPartRecord part)
        {
            if (pawn == null || pawn.health == null || pawn.health.hediffSet == null || part == null)
            {
                return false;
            }

            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff hediff = hediffs[i];

                if (hediff == null || hediff.def == null)
                {
                    continue;
                }

                if (hediff.Part != part)
                {
                    continue;
                }

                if (hediff is Hediff_MissingPart || hediff.def == HediffDefOf.MissingBodyPart)
                {
                    continue;
                }

                if (IsMechanicalAddedPart(hediff))
                {
                    return true;
                }
            }

            return false;
        }

        public static void ForceCreateMissingPart(Pawn pawn, BodyPartRecord part)
        {
            if (pawn == null || pawn.health == null || pawn.health.hediffSet == null || part == null)
            {
                return;
            }

            if (!CanCreateMissingPartNow(pawn))
            {
                return;
            }

            if (HasMissingPartHediff(pawn, part))
            {
                return;
            }

            if (HasMechanicalPartOnPart(pawn, part))
            {
                return;
            }

            Hediff missingPart = HediffMaker.MakeHediff(HediffDefOf.MissingBodyPart, pawn, part);
            pawn.health.AddHediff(missingPart, part);
            RefreshHealth(pawn);
        }

        public static void ForceCreateMissingPart(Pawn pawn, BodyPartRecord part, object source, object reason)
        {
            ForceCreateMissingPart(pawn, part);
        }

        public static string GetTargetTiantuPartDefName(Hediff hediff)
        {
            if (hediff == null)
            {
                return null;
            }

            if (hediff.Part != null && hediff.Part.def != null && !hediff.Part.def.defName.NullOrEmpty())
            {
                return hediff.Part.def.defName;
            }

            if (hediff.def != null)
            {
                return GetTargetTiantuPartDefName(hediff.def.defName);
            }

            return null;
        }

        public static string GetTargetTiantuPartDefName(string hediffDefName)
        {
            if (hediffDefName.NullOrEmpty())
            {
                return null;
            }

            if (hediffDefName.Contains("Hand"))
            {
                return "TWLK_TiantuHandModule";
            }

            if (hediffDefName.Contains("Foot"))
            {
                return "TWLK_TiantuFootModule";
            }

            if (hediffDefName.Contains("Arm"))
            {
                return "TWLK_TiantuArmModule";
            }

            if (hediffDefName.Contains("Leg"))
            {
                return "TWLK_TiantuLegModule";
            }

            if (hediffDefName.Contains("Eye"))
            {
                return "TWLK_TiantuEyeModule";
            }

            if (hediffDefName.Contains("Shoulder"))
            {
                return "TWLK_TiantuShoulderModule";
            }

            return hediffDefName;
        }

        public static TiantuBodySide DetectSide(BodyPartRecord part)
        {
            if (part == null)
            {
                return TiantuBodySide.None;
            }

            BodyPartRecord current = part;
            while (current?.parent != null)
            {
                List<BodyPartRecord> siblings = current.parent.parts;
                int sameDefCount = siblings.Count(sibling =>
                    sibling?.def?.defName == current.def?.defName);
                if (sameDefCount > 1)
                {
                    int occurrence = siblings
                        .Where(sibling => sibling?.def?.defName == current.def?.defName)
                        .ToList()
                        .IndexOf(current);
                    if (occurrence == 0)
                    {
                        return TiantuBodySide.Left;
                    }

                    if (occurrence == 1)
                    {
                        return TiantuBodySide.Right;
                    }
                }

                current = current.parent;
            }

            return TiantuBodySide.None;
        }

        public static BodyPartRecord FindBestTiantuPart(Pawn pawn, string targetPartDefName, TiantuBodySide side)
        {
            if (pawn == null || pawn.RaceProps == null || pawn.RaceProps.body == null || targetPartDefName.NullOrEmpty())
            {
                return null;
            }

            List<BodyPartRecord> allParts = pawn.RaceProps.body.AllParts;
            BodyPartRecord fallback = null;

            for (int i = 0; i < allParts.Count; i++)
            {
                BodyPartRecord part = allParts[i];

                if (part == null || part.def == null)
                {
                    continue;
                }

                string partDefName = part.def.defName;
                if (partDefName.NullOrEmpty())
                {
                    continue;
                }

                if (!PartDefNameMatches(partDefName, targetPartDefName))
                {
                    continue;
                }

                if (fallback == null)
                {
                    fallback = part;
                }

                if (side == TiantuBodySide.None || DetectSide(part) == side)
                {
                    return part;
                }
            }

            return fallback;
        }

        private static bool PartDefNameMatches(string actualPartDefName, string targetPartDefName)
        {
            if (actualPartDefName == targetPartDefName)
            {
                return true;
            }

            if (actualPartDefName.NullOrEmpty() || targetPartDefName.NullOrEmpty())
            {
                return false;
            }

            if (actualPartDefName.Contains(targetPartDefName) || targetPartDefName.Contains(actualPartDefName))
            {
                return true;
            }

            if (targetPartDefName.Contains("Hand") && actualPartDefName.Contains("Hand"))
            {
                return true;
            }

            if (targetPartDefName.Contains("Foot") && actualPartDefName.Contains("Foot"))
            {
                return true;
            }

            if (targetPartDefName.Contains("Arm") && actualPartDefName.Contains("Arm"))
            {
                return true;
            }

            if (targetPartDefName.Contains("Leg") && actualPartDefName.Contains("Leg"))
            {
                return true;
            }

            if (targetPartDefName.Contains("Eye") && actualPartDefName.Contains("Eye"))
            {
                return true;
            }

            if (targetPartDefName.Contains("Shoulder") && actualPartDefName.Contains("Shoulder"))
            {
                return true;
            }

            return false;
        }
    }
}
