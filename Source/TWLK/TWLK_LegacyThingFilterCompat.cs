using System;
using System.Reflection;
using System.Xml;
using HarmonyLib;
using Verse;

namespace TWLK
{
    internal static class TWLK_LegacyThingFilterCompat
    {
        internal static void ApplyPatch(Harmony harmony)
        {
            MethodInfo target = TWLK_PatchSafety.ExactMethod(typeof(ThingFilter),
                nameof(ThingFilter.ExposeData), typeof(void), Type.EmptyTypes);
            if (target == null)
                throw new MissingMethodException(typeof(ThingFilter).FullName, nameof(ThingFilter.ExposeData));
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(TWLK_LegacyThingFilterCompat), nameof(BeforeExposeData)));
        }

        private static void BeforeExposeData()
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars)
                RemoveRetiredApparelFilterEntries(Scribe.loader?.curXmlParent);
        }

        // Only obsolete filter entries are removed; this does not migrate item instances.
        internal static int RemoveRetiredApparelFilterEntries(XmlNode filterNode)
        {
            XmlNode allowedDefs = filterNode?["allowedDefs"];
            if (allowedDefs == null)
                return 0;

            int removed = 0;
            for (int i = allowedDefs.ChildNodes.Count - 1; i >= 0; i--)
            {
                XmlNode entry = allowedDefs.ChildNodes[i];
                if (entry.Name == "li" && entry.InnerText == "TWLK_Apparel_PoweredExoskeleton")
                {
                    allowedDefs.RemoveChild(entry);
                    removed++;
                }
            }
            return removed;
        }
    }
}
