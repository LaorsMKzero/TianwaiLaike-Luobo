using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using HarmonyLib;
using Verse;

namespace TWLK
{
    // InitLoading has loaded the complete document and set LoadingVars before
    // returning. Mutate only that in-memory document, before deep deserialization.
    [HarmonyPatch(typeof(ScribeLoader), nameof(ScribeLoader.InitLoading), new Type[] { typeof(string) })]
    internal static class TWLK_RetiredTiantuPodSaveCleanup
    {
        private const string Thing = "TWLK_DormantTiantu";
        private const string Recipe = "TWLK_MakeDormantTiantu";
        private const string Job = "TWLK_ActivateDormantTiantu";

        private static void Postfix(ScribeLoader __instance)
        {
            if (Scribe.mode == LoadSaveMode.LoadingVars) Clean(__instance.curXmlParent);
        }

        internal static int Clean(XmlNode root)
        {
            if (root == null || root.Name != "savegame") return 0;
            string xml = root.InnerXml;
            if (xml.IndexOf(Thing, StringComparison.Ordinal) < 0 &&
                xml.IndexOf(Recipe, StringComparison.Ordinal) < 0 &&
                xml.IndexOf(Job, StringComparison.Ordinal) < 0) return 0;

            var refs = new HashSet<string>(StringComparer.Ordinal);
            var removed = new HashSet<XmlNode>();
            var all = Elements(root).ToList();
            int changed = 0;

            // Discover bills first: their reference also identifies UFTs whose
            // own recipe field was absent in an older save.
            foreach (XmlNode node in all.Where(n => Text(n, "recipe") == Recipe && Text(n, "id") == null))
            {
                string load = Text(node, "loadID");
                if (load != null) refs.Add("Bill_" + Recipe + "_" + load);
                Drop(node, removed, ref changed);
            }
            foreach (XmlNode node in all)
            {
                bool oldThing = Text(node, "def") == Thing;
                bool unfinished = Text(node, "id") != null &&
                    (Text(node, "recipe") == Recipe || Matches(Text(node, "bill"), refs) || Matches(Text(node, "boundBill"), refs));
                if (!oldThing && !unfinished) continue;
                // Ingredients deep-saved inside a discarded UFT are discarded
                // with it. Record their IDs too so no dangling ref is left.
                foreach (XmlNode item in Elements(node))
                {
                    string id = Text(item, "id");
                    if (id != null) refs.Add("Thing_" + id);
                }
                Drop(node, removed, ref changed);
            }

            foreach (XmlNode node in all.Where(IsJob))
            {
                if (!Attached(node, root) || (Text(node, "def") != Job && !HasRetiredLeaf(node, refs))) continue;
                string id = Text(node, "loadID");
                if (id != null) refs.Add("Job_" + id);
                if (node.Name == "curJob")
                {
                    XmlNode driver = node.ParentNode?["curDriver"];
                    if (driver != null) NullDeep(driver, ref changed);
                    NullDeep(node, ref changed);
                }
                else if (node.Name == "job" && node.ParentNode?.Name == "li")
                    Drop(node.ParentNode, removed, ref changed);
                else Drop(node, removed, ref changed);
            }

            // Scribe dictionaries serialize parallel keys/values arrays. Drop
            // both entries at the same index before generic list cleanup.
            foreach (XmlNode node in all)
            {
                if (!Attached(node, root)) continue;
                XmlNode keys = node["keys"], values = node["values"];
                if (keys == null || values == null) continue;
                var k = ChildElements(keys).ToList();
                var v = ChildElements(values).ToList();
                if (k.Count != v.Count) continue; // Do not repair unrelated malformed dictionaries.
                for (int i = k.Count - 1; i >= 0; --i)
                    if (HasRetiredLeaf(k[i], refs) || HasRetiredLeaf(v[i], refs))
                    { Drop(k[i], removed, ref changed); Drop(v[i], removed, ref changed); }
            }

            // Reservations and designations are records, not optional refs.
            foreach (XmlNode node in all.Where(n => n.Name == "li"))
            {
                if (!Attached(node, root) || !HasRetiredLeaf(node, refs)) continue;
                string parent = node.ParentNode?.Name ?? "";
                if (parent.IndexOf("reservation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    parent.IndexOf("designation", StringComparison.OrdinalIgnoreCase) >= 0)
                    Drop(node, removed, ref changed);
            }
            foreach (XmlNode node in all)
            {
                if (!Attached(node, root) || ChildElements(node).Any() || !Matches(node.InnerText, refs)) continue;
                if (node.Name == "li") Drop(node, removed, ref changed);
                else { node.InnerText = "null"; ++changed; }
            }
            return changed;
        }

        private static bool IsJob(XmlNode n)
        {
            string cls = n.Attributes?["Class"]?.Value ?? "";
            return Text(n, "def") != null &&
                (n.Name == "curJob" || n.Name == "job" || cls == "Job" || cls == "Verse.AI.Job" || Text(n, "def") == Job);
        }
        private static bool Matches(string value, HashSet<string> refs)
        {
            if (value == null) return false;
            if (value == Thing || value == Recipe || value == Job || refs.Contains(value)) return true;
            // Native reference IDs encode the retired Def name. This also
            // clears stale references if their deep object was already absent.
            return Numbered(value, "Thing_" + Thing) || Numbered(value, "Bill_" + Recipe + "_");
        }
        private static bool Numbered(string value, string prefix)
        {
            if (!value.StartsWith(prefix, StringComparison.Ordinal) || value.Length == prefix.Length) return false;
            for (int i = prefix.Length; i < value.Length; ++i) if (value[i] < '0' || value[i] > '9') return false;
            return true;
        }
        private static bool HasRetiredLeaf(XmlNode n, HashSet<string> refs) =>
            Elements(n).Any(e => !ChildElements(e).Any() && Matches(e.InnerText, refs));
        private static string Text(XmlNode n, string field) => n[field]?.InnerText;
        private static IEnumerable<XmlNode> ChildElements(XmlNode n) => n.ChildNodes.Cast<XmlNode>().Where(c => c.NodeType == XmlNodeType.Element);
        private static IEnumerable<XmlNode> Elements(XmlNode n)
        {
            yield return n;
            foreach (XmlNode child in ChildElements(n)) foreach (XmlNode e in Elements(child)) yield return e;
        }
        private static bool Attached(XmlNode n, XmlNode root)
        {
            for (XmlNode p = n; p != null; p = p.ParentNode) if (ReferenceEquals(p, root)) return true;
            return false;
        }
        private static void Drop(XmlNode n, HashSet<XmlNode> removed, ref int changed)
        {
            if (n.ParentNode == null || !removed.Add(n)) return;
            n.ParentNode.RemoveChild(n); ++changed;
        }
        private static void NullDeep(XmlNode n, ref int changed)
        {
            n.RemoveAll();
            var attribute = n.OwnerDocument.CreateAttribute("IsNull");
            attribute.Value = "True"; n.Attributes.Append(attribute); ++changed;
        }
    }
}
