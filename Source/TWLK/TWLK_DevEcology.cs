using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using Verse;

namespace TWLK
{
    // Settings-level package membership; no Def-name or label heuristics.
    internal static class TWLK_DevEcology
    {
        internal const string PackageId = "laors.tianwailaike.luobo";
        private static readonly HashSet<string> automatic = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> research = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> recipes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static int modCount = -1, revision;
        private static string appliedResearch, appliedRecipes;
        internal static int Revision { get { Ensure(); return revision; } }
        internal static void Invalidate() { modCount = -1; }

        private static void Ensure()
        {
            var mods = LoadedModManager.RunningModsListForReading;
            string r = TWLK_Mod.Settings?.researchEcology ?? string.Empty;
            string p = TWLK_Mod.Settings?.recipeEcology ?? string.Empty;
            if (modCount == mods.Count && r == appliedResearch && p == appliedRecipes) return;
            automatic.Clear();
            automatic.Add(PackageId);
            foreach (ModContentPack mod in mods)
            {
                ModMetaData meta = mod.ModMetaData;
                if (meta == null) continue;
                bool depends = false;
                if (meta.Dependencies != null)
                    foreach (ModDependency dependency in meta.Dependencies)
                        if (string.Equals(dependency?.packageId, PackageId, StringComparison.OrdinalIgnoreCase)) { depends = true; break; }
                if (!depends && meta.LoadAfter != null)
                    foreach (string id in meta.LoadAfter)
                        if (string.Equals(id, PackageId, StringComparison.OrdinalIgnoreCase)) { depends = true; break; }
                // Some native metadata readers expose empty dependency lists even
                // though the installed About.xml contains the generic declaration.
                // Read that declaration once per ecology revision as a fallback.
                if (depends || DeclaresCore(mod)) automatic.Add(mod.PackageId);
            }
            Fill(research, r);
            Fill(recipes, p);
            appliedResearch = r; appliedRecipes = p; modCount = mods.Count;
            revision++;
        }

        private static bool DeclaresCore(ModContentPack mod)
        {
            string path = GenFile.ResolveCaseInsensitiveFilePath(mod.RootDir, "About/About.xml");
            if (!File.Exists(path)) return false;
            try
            {
                var doc = new XmlDocument { XmlResolver = null };
                doc.Load(path);
                foreach (XmlNode node in doc.SelectNodes("/ModMetaData/modDependencies/li/packageId | /ModMetaData/loadAfter/li"))
                    if (string.Equals(node.InnerText.Trim(), PackageId, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch (IOException) { }
            catch (XmlException) { }
            return false;
        }

        private static void Fill(HashSet<string> target, string text)
        {
            target.Clear(); target.UnionWith(automatic);
            var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string id = line.Trim();
                bool exclude = id.StartsWith("-", StringComparison.Ordinal);
                if (exclude || id.StartsWith("+", StringComparison.Ordinal)) id = id.Substring(1).Trim();
                if (id.Length == 0) continue;
                if (exclude) excluded.Add(id); else target.Add(id);
            }
            target.ExceptWith(excluded);
        }

        internal static bool InResearch(Def def)
        { Ensure(); return def?.modContentPack != null && research.Contains(def.modContentPack.PackageId); }
        internal static bool InRecipes(Def def)
            => def?.modContentPack != null && InRecipePackage(def.modContentPack.PackageId);
        internal static bool InRecipePackage(string id)
        { Ensure(); return id != null && recipes.Contains(id); }
    }
}
