using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Category captions only. The game owns all backgrounds, nodes and lines.
    public sealed class TWLK_ResearchLaneDef : Def
    {
        public List<ResearchProjectDef> projects;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (projects == null || projects.Count == 0) yield return "Research category has no projects.";
            else
            {
                var seen = new HashSet<ResearchProjectDef>();
                foreach (ResearchProjectDef project in projects)
                    if (project == null || project.tab?.defName != "TWLK_Tiantu" ||
                        TWLK_ResearchProgression.IsRetired(project.defName) || !seen.Add(project))
                        yield return "Research category contains an invalid, retired or duplicate project.";
            }
        }
    }

}
