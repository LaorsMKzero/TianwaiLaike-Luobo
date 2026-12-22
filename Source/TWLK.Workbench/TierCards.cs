using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace TWLK.Workbench
{
    // All window geometry, events, previews and state still belong to the original view.
    [StaticConstructorOnStartup]
    internal static class TierCards
    {
        private delegate bool TryTier(string id, out string group, out float value);
        private static readonly TryTier DisplayTier;
        // The same entry can be stock on one profile and an upgrade on another.
        private static readonly Dictionary<(string profile, int slot, string id), int> Levels =
            new Dictionary<(string, int, string), int>();
        // Keep the grade on the name, near the brightness of the native title.
        private static readonly Color[] Accent =
        {
            Color.clear,
            new Color32(122, 184, 147, 255),
            new Color32(116, 164, 214, 255),
            new Color32(175, 145, 205, 255),
            new Color32(210, 177, 110, 255),
            new Color32(214, 128, 128, 255)
        };

        static TierCards()
        {
            try
            {
                var types = typeof(Dialog_TWLK_BattleRifleModification).Assembly;
                var view = types.GetType("TWLK.TWLK_WeaponWorkbench", true);
                var browser = types.GetType("TWLK.TWLK_AttachmentBrowser", true);
                var harmony = new Harmony("laors.tianwailaike.workbench");
                // The local showcase build covered the honeycomb and changed initial mode.
                // Normal builds already have the dark stage and the original selection corners.
                if (AccessTools.DeclaredMethod(view, "DrawStageSelectionCorners") != null)
                {
                    harmony.Patch(AccessTools.DeclaredConstructor(view, new[]{types.GetType("TWLK.TWLK_WorkbenchModel", true)}),
                        postfix: Hook(nameof(DefaultStructure)));
                    foreach (var name in new[]{"DrawStage", "DrawPicker", "DrawPositionControls"})
                        harmony.Patch(AccessTools.DeclaredMethod(view, name), transpiler: Hook(nameof(DailyTheme)));
                }

                DisplayTier = (TryTier)AccessTools.Method(browser, "TryDisplayTier").CreateDelegate(typeof(TryTier));
                harmony.Patch(AccessTools.DeclaredMethod(view, "DrawSlot"), transpiler: Hook(nameof(CardColors)));
            }
            catch (Exception e)
            {
                Log.Error("[TWLK] Workbench card colors could not load. " + e);
            }
        }

        private static HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(TierCards), name);
        private static void DefaultStructure(ref bool ___structure) => ___structure = true;

        private static int Level(string id, string label, string profile, int slot)
        {
            // Fixed entries can have a label without an ID.
            if (string.IsNullOrEmpty(id)) return string.IsNullOrEmpty(label) ? -1 : 0;
            var key = (profile, slot, id);
            if (Levels.TryGetValue(key, out int found)) return found;
            int level = ResolveLevel(profile, slot, id);
            if (Levels.Count >= 512) Levels.Clear();
            return Levels[key] = level;
        }

        private static int ResolveLevel(string profile, int slot, string id)
        {
            if (slot == (int)TWLK_BattleRifleAttachmentSlot.Barrel)
                return id == TWLK_WeaponAttachmentProfiles.DefaultBarrel(profile) ? 0 : 3;

            if (slot == (int)TWLK_BattleRifleAttachmentSlot.Feed)
            {
                if (id == TWLK_WeaponAttachmentProfiles.DefaultFeed(profile)) return 0;
                // Use the four mechanical research nodes, independent of material cost.
                switch (TWLK_ResearchUnlocks.ResearchForAttachment(id))
                {
                    case TWLK_ResearchUnlocks.ModularParts: return 1;
                    case TWLK_ResearchUnlocks.MilitaryModular: return 2;
                    case TWLK_ResearchUnlocks.AdvancedModular: return 3;
                    case TWLK_ResearchUnlocks.ExperimentalWeapons: return 4;
                    default: return 0;
                }
            }

            return DisplayTier(id, out _, out float tier) && tier >= 1 && tier <= 5 && tier == (int)tier
                ? (int)tier : 0;
        }

        private static Color Background(Color native, int level)
        {
            if (level < 0) return Color.Lerp(native, new Color32(2, 6, 10, 255), .56f);
            if (level == 0) return native;
            return Color.Lerp(native, Accent[level], .04f);
        }

        private static Color Frame(Color native, int level) =>
            level < 0 ? new Color32(34, 48, 60, 220) :
            level == 0 ? native : Color.Lerp(native, Accent[level], .36f);

        private static Color Title(Color native, int level) =>
            level < 0 ? new Color32(99, 118, 133, 255) : native;

        private static Color Caption(Color native, int level) =>
            level <= 0 ? native : Accent[level];

        private static Color CardImage(bool structure) => structure ? Color.white : new Color(.65f, .68f, .7f);
        private static Color OptionImage(bool structure) => structure ? Color.white : new Color(.75f, .78f, .8f);

        private static CodeInstruction Method(string name) =>
            new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(TierCards), name));

        // Replace only the showcase tint applied at the thumbnail draw, leaving the thumbnail cache intact.
        private static void RestoreThumbnail(List<CodeInstruction> code, Type view, string tint)
        {
            var white = AccessTools.PropertyGetter(typeof(Color), nameof(Color.white));
            var set = AccessTools.PropertySetter(typeof(GUI), nameof(GUI.color));
            for (int i = 0; i + 1 < code.Count; i++)
            {
                if (!code[i].Calls(white) || !code[i+1].Calls(set)) continue;
                code[i].opcode = OpCodes.Ldarg_0;
                code[i].operand = null;
                code.Insert(i+1, new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(view, "structure")));
                code.Insert(i+2, Method(tint));
                return;
            }
        }

        private static IEnumerable<CodeInstruction> DailyTheme(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = new List<CodeInstruction>(instructions);
            var view = original.DeclaringType;
            if (original.Name == "DrawPicker")
                RestoreThumbnail(code, view, nameof(OptionImage));
            else if (original.Name == "DrawStage")
            {
                var white = AccessTools.PropertyGetter(typeof(Color), nameof(Color.white));
                var fill = AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawBoxSolid), new[]{typeof(Rect), typeof(Color)});
                var stage = AccessTools.Field(view, "stage");
                for (int i = 1; i+1 < code.Count; i++)
                    if (code[i-1].LoadsField(stage) && code[i].Calls(white) && code[i+1].Calls(fill))
                        code[i].operand = AccessTools.PropertyGetter(typeof(Color), nameof(Color.clear));
            }
            else
            {
                var dark = AccessTools.DeclaredMethod(view, "DrawStageSelectionCorners");
                var theme = view.Assembly.GetType("TWLK.TWLK_WorkbenchTheme", true);
                foreach (var op in code)
                    if (op.Calls(dark)) op.operand = AccessTools.DeclaredMethod(theme, "Corners");
            }
            return code;
        }

        // Keep the native drawing order. Only adjust the colors supplied to the slot's
        // background, border and two labels. In particular, do not tint the leader lines.
        private static IEnumerable<CodeInstruction> CardColors(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator, MethodBase original)
        {
            var code = new List<CodeInstruction>(instructions);
            var view = original.DeclaringType;
            var theme = view.Assembly.GetType("TWLK.TWLK_WorkbenchTheme", true);
            var fill = AccessTools.Method(typeof(Widgets), nameof(Widgets.DrawBoxSolid), new[]{typeof(Rect), typeof(Color)});
            var border = AccessTools.DeclaredMethod(theme, "Border");
            int background = code.FindIndex(op => op.Calls(fill));
            int frame = code.FindIndex(op => op.Calls(border));
            int title = code.FindIndex(op => op.LoadsField(AccessTools.Field(theme, "Ink")));
            int caption = code.FindIndex(op => op.LoadsField(AccessTools.Field(theme, "Quiet")));
            if (background < 0 || frame <= background || title <= frame || caption <= title)
            {
                Log.Error("[TWLK] Unknown workbench card layout. Keeping native colors.");
                return code;
            }
            var level = generator.DeclareLocal(typeof(int));
            void Tint(int at, string name) =>
                code.InsertRange(at, new[]{new CodeInstruction(OpCodes.Ldloc, level), Method(name)});

            Tint(caption + 1, nameof(Caption));
            Tint(title + 1, nameof(Title));
            Tint(frame, nameof(Frame));
            // Both states (picker open/closed) converge on the same call. Keep the
            // branch target on the first inserted instruction in both cases.
            var start = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[background]);
            var model = AccessTools.Field(view, "model");
            code.InsertRange(background, new[]{
                start, new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(view, "displayedIds")),
                new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldelem_Ref),
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(view, "labels")),
                new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldelem_Ref),
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, model),
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(model.FieldType, "Profile")),
                new CodeInstruction(OpCodes.Ldarg_1),
                Method(nameof(Level)), new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, level),
                Method(nameof(Background))
            });
            RestoreThumbnail(code, view, nameof(CardImage));
            return code;
        }
    }
}
