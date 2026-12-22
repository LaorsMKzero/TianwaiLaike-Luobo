using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using RimWorld;
using Verse;

namespace TWLK
{
    // New initialization only. Reapply HAR's explicit data after native removal
    // of transient genes has reversed their passion modifiers. No skill reroll.
    internal static class TWLK_BackgroundPassionRestoration
    {
        private static readonly Lazy<HarSchema> Schema = new Lazy<HarSchema>(() => new HarSchema());
        private static int failureLogged;

        internal static void Apply(Pawn pawn)
        {
            try
            {
                if (pawn?.story == null || pawn.skills == null)
                    throw new InvalidOperationException("New Tiantu passion restoration requires native story and skill trackers.");
                List<Assignment> ordered = Schema.Value.Collect(pawn);
                // Every API shape, declaration and SkillRecord was validated
                // before the first write. HAR uses ordered exact assignments.
                foreach (Assignment item in ordered) item.Skill.passion = item.Passion;
            }
            catch (Exception ex)
            {
                if (Interlocked.Exchange(ref failureLogged, 1) == 0)
                    Log.Error("[TWLK] Cannot restore explicit HAR passions after fixed-gene initialization; " +
                        "initialization is incomplete, not silently accepted. pawn=" + pawn?.ThingID + " " + ex);
                throw;
            }
        }

        private sealed class Assignment
        {
            internal SkillRecord Skill;
            internal Passion Passion;
        }

        private sealed class HarSchema
        {
            private readonly Type backstoryType, alienRaceType;
            private readonly FieldInfo storyPassions, raceSettings, generalSettings, racePassions;

            internal HarSchema()
            {
                backstoryType = AccessTools.TypeByName("AlienRace.AlienBackstoryDef");
                alienRaceType = AccessTools.TypeByName("AlienRace.ThingDef_AlienRace");
                if (backstoryType == null || alienRaceType == null
                    || !typeof(BackstoryDef).IsAssignableFrom(backstoryType)
                    || !typeof(ThingDef).IsAssignableFrom(alienRaceType)
                    || backstoryType.Assembly != alienRaceType.Assembly
                    || backstoryType.Assembly.GetName().Name != "AlienRace")
                    throw new MissingMemberException("Actual HAR backstory/race public types unavailable or changed.");
                Assembly har = backstoryType.Assembly;
                storyPassions = PublicField(backstoryType, "passions", har, typeof(List<SkillGain>));
                raceSettings = PublicField(alienRaceType, "alienRace", har);
                generalSettings = PublicField(raceSettings.FieldType, "generalSettings", har);
                racePassions = PublicField(generalSettings.FieldType, "passions", har, typeof(List<SkillGain>));
            }

            private static FieldInfo PublicField(Type owner, string name, Assembly assembly, Type exactType = null)
            {
                FieldInfo field = owner.GetField(name, BindingFlags.Public | BindingFlags.Instance);
                if (field == null || field.IsStatic || field.DeclaringType.Assembly != assembly
                    || (exactType != null && field.FieldType != exactType))
                    throw new MissingFieldException("Actual HAR public field shape changed: " + owner.FullName + "." + name);
                return field;
            }

            internal List<Assignment> Collect(Pawn pawn)
            {
                var ordered = new List<Assignment>();
                // Mirror the native HAR postfix exactly: race declarations are
                // appended inside EACH AlienBackstory iteration, not globally.
                foreach (BackstoryDef story in pawn.story.AllBackstories)
                {
                    if (!backstoryType.IsInstanceOfType(story)) continue;
                    Append(pawn, storyPassions.GetValue(story) as List<SkillGain>, ordered);
                    if (!alienRaceType.IsInstanceOfType(pawn.def)) continue;
                    object settings = raceSettings.GetValue(pawn.def);
                    object general = settings == null ? null : generalSettings.GetValue(settings);
                    if (general == null) throw new MissingMemberException("Actual HAR race general settings are null.");
                    Append(pawn, racePassions.GetValue(general) as List<SkillGain>, ordered);
                }
                return ordered;
            }

            private static void Append(Pawn pawn, List<SkillGain> declarations, List<Assignment> ordered)
            {
                if (declarations == null) throw new MissingMemberException("Actual HAR explicit passion list is null.");
                foreach (SkillGain entry in declarations)
                {
                    if (entry.skill == null
                        || !ReferenceEquals(DefDatabase<SkillDef>.GetNamedSilentFail(entry.skill.defName), entry.skill))
                        throw new InvalidOperationException("Unregistered skill or invalid explicit HAR passion declaration.");
                    SkillRecord skill = pawn.skills.GetSkill(entry.skill);
                    if (skill == null) throw new InvalidOperationException("Explicit HAR passion has no native SkillRecord.");
                    ordered.Add(new Assignment { Skill = skill, Passion = unchecked((Passion)(byte)entry.amount) });
                }
            }
        }
    }
}
