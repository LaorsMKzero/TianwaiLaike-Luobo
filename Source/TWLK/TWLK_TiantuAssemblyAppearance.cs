using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Ui = TWLK.TWLK_AssemblyWorkbenchTheme;

namespace TWLK
{
    public sealed class TWLK_AssemblyAppearanceSelection : IExposable
    {
        public HairDef hair;
        public TWLK_TiantuFaceDef face;
        public TWLK_TiantuBodyAppearanceDef body;
        public TWLK_TiantuAddonAppearanceDef ears, tail, antenna;
        public string eyes, mouth;
        public Color hairColor = Color.white;
        public TattooDef tattoo;
        public TWLK_TiantuCosmeticColors colors;
        public void ExposeData()
        {
            Scribe_Defs.Look(ref hair, "hair"); Scribe_Defs.Look(ref face, "face");
            Scribe_Defs.Look(ref body, "body"); Scribe_Defs.Look(ref ears, "ears");
            Scribe_Defs.Look(ref tail, "tail"); Scribe_Defs.Look(ref antenna, "antenna");
            Scribe_Values.Look(ref eyes, "eyes", TWLK_TiantuEyeStyles.Default);
            Scribe_Values.Look(ref mouth, "mouth"); Scribe_Values.Look(ref hairColor, "hairColor", Color.white);
            Scribe_Defs.Look(ref tattoo, "bodyTattoo");
            Scribe_Deep.Look(ref colors, "colors");
        }
        public static TWLK_AssemblyAppearanceSelection From(Pawn pawn)
        {
            var c = pawn.GetComp<Comp_TWLK_Tiantu>();
            return new TWLK_AssemblyAppearanceSelection { hair = pawn.story.hairDef, face = c.face,
                body = c.bodyAppearance, ears = c.earAppearance, tail = c.tailAppearance,
                antenna = c.antennaAppearance, eyes = c.eyeStyle, mouth = c.mouthStyle,
                hairColor = pawn.story.HairColor,
                tattoo = ModsConfig.IdeologyActive ? pawn.style?.BodyTattoo : null,
                colors = TWLK_TiantuCosmetics.Get(pawn)?.Copy() ?? new TWLK_TiantuCosmeticColors() };
        }
        public TWLK_AssemblyAppearanceSelection Copy()
        {
            var result = (TWLK_AssemblyAppearanceSelection)MemberwiseClone();
            result.colors = colors?.Copy();
            return result;
        }
        public bool Valid(TWLK_TiantuAppearanceDef pool)
        {
            return pool != null && hair != null && pool.hairChoices.Contains(hair) &&
                face != null && pool.faceChoices.Contains(face) &&
                (body == null || pool.bodyChoices.Contains(body)) &&
                (ears == null || pool.earChoices.Contains(ears)) &&
                (tail == null || pool.tailChoices.Contains(tail)) &&
                (antenna == null || pool.antennaChoices.Contains(antenna)) &&
                (tattoo == null || tattoo == TattooDefOf.NoTattoo_Body ||
                 tattoo.tattooType == TattooType.Body && TWLK_TiantuTattooSet.Own(tattoo));
        }
        public void Apply(Pawn pawn)
        {
            if (!TWLK_TiantuUtility.IsTiantuPawn(pawn)) throw new InvalidOperationException("Appearance selection requires a Tiantu.");
            var c = pawn.GetComp<Comp_TWLK_Tiantu>(); var pool = TWLK_TiantuProfiles.Appearance(pawn);
            if (c == null || !Valid(pool)) throw new InvalidOperationException("Invalid Tiantu appearance selection.");
            if (hair != null && pool.hairChoices.Contains(hair)) pawn.story.hairDef = hair;
            if (face != null && pool.faceChoices.Contains(face)) c.face = face;
            if (body != null && pool.bodyChoices.Contains(body)) c.bodyAppearance = body;
            if (ears != null && pool.earChoices.Contains(ears)) c.earAppearance = ears;
            if (tail != null && pool.tailChoices.Contains(tail)) c.tailAppearance = tail;
            if (antenna != null && pool.antennaChoices.Contains(antenna)) c.antennaAppearance = antenna;
            c.eyeStyle = TWLK_TiantuEyeStyles.Normalize(eyes);
            c.mouthStyle = TWLK_TiantuMouthStyles.Normalize(mouth, c.face);
            pawn.story.HairColor = TWLK_TiantuEyeColor.Sanitize(hairColor);
            if (ModsConfig.IdeologyActive && tattoo != null && pawn.style != null)
            {
                pawn.style.BodyTattoo = tattoo;
                pawn.style.nextBodyTatooDef = null;
            }
            if (colors != null) TWLK_TiantuCosmetics.Set(pawn, colors);
            pawn.Drawer.renderer.SetAllGraphicsDirty(); PortraitsCache.SetDirty(pawn);
        }
    }

    public sealed partial class Comp_TWLK_TiantuAssemblyFacility
    {
        public TWLK_AssemblyAppearanceSelection AppearanceSelection;
        public bool AppearancePlanValid => !UseCustomAppearance ||
            AppearanceSelection?.Valid(DefDatabase<TWLK_TiantuAppearanceDef>.GetNamed("TWLK_TiantuRandomAppearance")) == true;
        public void ExposeAppearance() => Scribe_Deep.Look(ref AppearanceSelection, "TWLK_processAppearance");
        private Pawn CreateMaterialPawn() => TWLK_AssemblyPawnFactory.Create(Faction.OfPlayer);
        private void ApplySelectedAppearance(Pawn pawn)
        {
            if (!UseCustomAppearance) return;
            if (AppearanceSelection == null) throw new InvalidOperationException("Custom appearance is missing.");
            AppearanceSelection.Apply(pawn);
        }
    }

    internal static class TWLK_AssemblyPawnFactory
    {
        public static Pawn Create(Faction faction)
        {
            var kind = DefDatabase<PawnKindDef>.GetNamed("TWLK_TiantuColonist");
            Pawn pawn = TWLK_TiantuGeneration.GeneratePawn(new PawnGenerationRequest(kind, faction: null,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false,
                allowAddictions: false, forceNoGear: true), TWLK_TiantuGenerationOrigin.Factory);
            if (faction != null) pawn.SetFaction(faction);
            TWLK_TiantuProfiles.InitializeNewPawn(pawn);
            return pawn;
        }
    }

    public sealed class Dialog_TWLK_AssemblyAppearance : Window
    {
        private readonly Comp_TWLK_TiantuAssemblyFacility facility;
        private readonly Pawn preview;
        private TWLK_AssemblyAppearanceSelection selection;
        private Rot4 facing = Rot4.South;
        private Vector2 formScroll;
        private int page;
        private float formHeight = 700;
        public override Vector2 InitialSize => new Vector2(Mathf.Min(1100, UI.screenWidth - 20), Mathf.Min(820, UI.screenHeight - 20));
        public Dialog_TWLK_AssemblyAppearance(Comp_TWLK_TiantuAssemblyFacility facility)
        {
            this.facility = facility; forcePause = true; doCloseX = true; absorbInputAroundWindow = true;
            preview = TWLK_AssemblyPawnFactory.Create(null);
            var previous = facility.AppearanceSelection;
            selection = previous?.Valid(TWLK_TiantuProfiles.Appearance(preview)) == true
                ? previous.Copy() : TWLK_AssemblyAppearanceSelection.From(preview);
            if (previous != null && !previous.Valid(TWLK_TiantuProfiles.Appearance(preview)))
                Messages.Message("TWLK_ProcessChooseAppearance".Translate(), MessageTypeDefOf.RejectInput, false);
            selection.Apply(preview);
        }
        public override void DoWindowContents(Rect r)
        {
            background.Draw(r);
            Rect content = r.ContractedBy(10);
            Ui.DrawHeader(new Rect(content.x, content.y, content.width, 44), "TWLK_ProcessAppearance".Translate(), string.Empty);
            Ui.Paragraph(new Rect(content.x + 12, content.y + 54, content.width - 24, 48), "TWLK_ProcessAppearanceCost".Translate(), Ui.TextDimColor);
            Rect picture = new Rect(content.x, content.y + 110, Mathf.Min(340, content.width * .34f), content.height - 172);
            Ui.DrawPanel(picture); Ui.DrawCorners(picture, Ui.AccentColor);
            var texture = PortraitsCache.Get(preview, new Vector2(310, 500), facing,
                cameraZoom: 1f, supersample: true, compensateForUIScale: false, renderHeadgear: false, renderClothes: false);
            if (texture != null) GUI.DrawTexture(picture.ContractedBy(10), texture, ScaleMode.ScaleToFit, true);
            if (Ui.Button(new Rect(picture.x, content.yMax - 38, 150, 38), "TWLK_ProcessRotate".Translate(), false)) facing.Rotate(RotationDirection.Clockwise);
            var pool = TWLK_TiantuProfiles.Appearance(preview);
            Rect form = new Rect(picture.xMax + 12, picture.y, content.xMax - picture.xMax - 12, picture.height);
            Ui.DrawPanel(form);
            Rect tabs = new Rect(form.x + 12, form.y + 8, form.width - 24, 44);
            for (int i = 0; i < 3; i++)
                if (Ui.Button(Ui.TabRect(tabs, i, 3), ("TWLK_ProcessAppearancePage" + i).Translate(), page == i))
                { page = i; formScroll = Vector2.zero; formHeight = 900; }
            Rect formView = new Rect(0, 0, form.width - 40, formHeight);
            Rect scroll = new Rect(form.x + 12, form.y + 64, form.width - 24, form.height - 76);
            Widgets.BeginScrollView(scroll, ref formScroll, formView);
            float x = 0, y = 0, w = formView.width;
            if (page == 0)
            {
            DefChoice(ref y, w, "TWLK_ProcessBody", selection.body, pool.bodyChoices, d => selection.body = d);
            Choice(ref y, x, w, "TWLK_ProcessHair", selection.hair?.LabelCap ?? "", () =>
                Find.WindowStack.Add(new FloatMenu(pool.hairChoices.Select(d => new FloatMenuOption(d.LabelCap, () => { selection.hair = d; Refresh(); })).ToList())));
            Choice(ref y, x, w, "TWLK_ProcessFace", selection.face?.LabelCap ?? "", () =>
                Find.WindowStack.Add(new FloatMenu(pool.faceChoices.Select(d => new FloatMenuOption(d.LabelCap, () => { selection.face = d; selection.mouth = TWLK_TiantuMouthStyles.Normalize(selection.mouth, d); Refresh(); })).ToList())));
            bool eyeChoices = TWLK_TiantuEyeStyles.Enabled(selection.face);
            Choice(ref y, x, w, "TWLK_ProcessEyes", eyeChoices ? TWLK_TiantuEyeStyles.Name(selection.eyes) : "TWLK_ProcessFaceLinked".Translate(), () =>
            {
                if (!TWLK_TiantuEyeStyles.Enabled(selection.face)) return;
                Find.WindowStack.Add(new FloatMenu(TWLK_TiantuEyeStyles.Styles.Select(id => new FloatMenuOption(TWLK_TiantuEyeStyles.Name(id), () => { selection.eyes = id; Refresh(); })).ToList()));
            }, eyeChoices);
            bool mouthChoices = TWLK_TiantuMouthStyles.Enabled(selection.face);
            Choice(ref y, x, w, "TWLK_ProcessMouth", mouthChoices ? MouthName(selection.mouth) : "TWLK_ProcessFaceLinked".Translate(), () =>
                Find.WindowStack.Add(new FloatMenu(TWLK_TiantuMouthStyles.Styles.Select(id => new FloatMenuOption(MouthName(id), () => { selection.mouth = id; Refresh(); })).ToList())), mouthChoices);
            Choice(ref y, x, w, "TWLK_ProcessNoseBrows", "TWLK_ProcessFaceLinked".Translate(), null, false);
            }
            else if (page == 1)
            {
            Choice(ref y, x, w, "TWLK_ProcessEars", PartName(selection.ears), () =>
                Find.WindowStack.Add(new FloatMenu(pool.earChoices.Select(d => new FloatMenuOption(PartName(d), () => { selection.ears = d; Refresh(); })).ToList())));
            DefChoice(ref y, w, "TWLK_ProcessTail", selection.tail, pool.tailChoices, d => selection.tail = d);
            DefChoice(ref y, w, "TWLK_ProcessAntenna", selection.antenna, pool.antennaChoices, d => selection.antenna = d);
            Choice(ref y, x, w, "TWLK_ProcessTattoo", ModsConfig.IdeologyActive ? selection.tattoo?.LabelCap ?? "TWLK_ProcessNoTattoo".Translate() : "TWLK_ProcessRequiresIdeology".Translate(), () =>
            {
                var options = new List<FloatMenuOption> { new FloatMenuOption("TWLK_ProcessNoTattoo".Translate(), () => { selection.tattoo = TattooDefOf.NoTattoo_Body; Refresh(); }) };
                options.AddRange(DefDatabase<TattooDef>.AllDefsListForReading.Where(TWLK_TiantuTattooSet.Own).Select(d =>
                    new FloatMenuOption(d.LabelCap, () => { selection.tattoo = d; Refresh(); })));
                Find.WindowStack.Add(new FloatMenu(options));
            }, ModsConfig.IdeologyActive);
            }
            else
            {
            Ui.Label(new Rect(x, y + 6, 120, 28), "TWLK_ProcessHairColor".Translate(), Ui.TextDimColor); y += 42;
            for (int i = 0; i < pool.hairColorChoices.Count; i++)
            {
                Color color = pool.hairColorChoices[i]; float step = Mathf.Min(35, w / 12); Rect swatch = new Rect(x + (i % 12) * step, y + (i / 12) * 35, step - 5, 28);
                Widgets.DrawBoxSolid(swatch, color); if (color == selection.hairColor) { GUI.color = Ui.AccentColor; Widgets.DrawBox(swatch.ExpandedBy(2)); GUI.color = Color.white; }
                if (Widgets.ButtonInvisible(swatch)) { selection.hairColor = color; Refresh(); }
            }
            y += Mathf.Ceil(pool.hairColorChoices.Count / 12f) * 35 + 13;
            Color next = selection.hairColor;
            next.r = Widgets.HorizontalSlider(new Rect(x, y, w, 24), next.r, 0, 1, label: "R"); y += 30;
            next.g = Widgets.HorizontalSlider(new Rect(x, y, w, 24), next.g, 0, 1, label: "G"); y += 30;
            next.b = Widgets.HorizontalSlider(new Rect(x, y, w, 24), next.b, 0, 1, label: "B");
            if (next != selection.hairColor) { selection.hairColor = next; Refresh(); }
            y += 38;
            if (selection.colors == null) selection.colors = new TWLK_TiantuCosmeticColors();
            Ui.Paragraph(new Rect(0, y, w, 56), "TWLK_ProcessTintNote".Translate(), Ui.TextDimColor); y += 62;
            ColorChoice(ref y, w, "TWLK_ProcessSkinTint", ref selection.colors.skin);
            ColorChoice(ref y, w, "TWLK_ProcessEyeTint", ref selection.colors.eyes);
            ColorChoice(ref y, w, "TWLK_ProcessBrowTint", ref selection.colors.brows);
            ColorChoice(ref y, w, "TWLK_ProcessEarTint", ref selection.colors.ears);
            ColorChoice(ref y, w, "TWLK_ProcessTailTint", ref selection.colors.tail);
            ColorChoice(ref y, w, "TWLK_ProcessAntennaTint", ref selection.colors.antenna);
            }
            formHeight = y + 20;
            Widgets.EndScrollView();
            if (Ui.Button(new Rect(content.xMax - 280, content.yMax - 38, 130, 38), "CancelButton".Translate(), false)) Close();
            if (Ui.DrawActionButton(new Rect(content.xMax - 138, content.yMax - 38, 138, 38), "AcceptButton".Translate(), true))
            { if (!facility.IsActive && facility.Stage != TiantuAssemblyStage.Completed) facility.AppearanceSelection = selection.Copy(); Close(); }
        }
        private static string MouthName(string id) => ("TWLK_ProcessMouth_" + id).Translate();
        private static string PartName(Def def)
        { if (def == null) return ""; string key = "TWLK_ProcessPart_" + def.defName; return Translator.CanTranslate(key) ? key.Translate().ToString() : def.LabelCap.ToString(); }
        private void Refresh() => selection.Apply(preview);
        private void DefChoice<T>(ref float y, float w, string key, T value, List<T> choices, Action<T> setter) where T : Def
        {
            Choice(ref y, 0, w, key, value?.LabelCap ?? "", () => Find.WindowStack.Add(new FloatMenu(choices.Select(d =>
                new FloatMenuOption(d.LabelCap, () => { setter(d); Refresh(); })).ToList())), choices.Count > 1);
        }
        private void ColorChoice(ref float y, float w, string key, ref Color color)
        {
            Ui.Label(new Rect(0, y, w - 96, 30), key.Translate(), Ui.TextDimColor);
            Widgets.DrawBoxSolid(new Rect(w - 88, y, 28, 28), color);
            bool reset = Ui.Button(new Rect(w - 54, y, 54, 28), "TWLK_ProcessOriginalColor".Translate(), false); y += 34;
            Color next = reset ? Color.white : color;
            next.r = Widgets.HorizontalSlider(new Rect(0, y, w, 24), next.r, 0, 1, label: "R"); y += 28;
            next.g = Widgets.HorizontalSlider(new Rect(0, y, w, 24), next.g, 0, 1, label: "G"); y += 28;
            next.b = Widgets.HorizontalSlider(new Rect(0, y, w, 24), next.b, 0, 1, label: "B"); y += 36;
            if (color != next) { color = next; Refresh(); }
        }
        private static void Choice(ref float y, float x, float w, string key, string value, Action action, bool enabled = true)
        { Ui.Label(new Rect(x, y + 3, 92, 28), key.Translate(), Ui.TextDimColor); if (Ui.Button(new Rect(x + 98, y, w - 98, 34), value, false, enabled)) action?.Invoke(); y += 44; }
        public override void PostClose()
        {
            background.Dispose();
            // This unspawned UI pawn was never added to a map or world-pawn list.
            if (preview != null && !preview.Destroyed) preview.Destroy(DestroyMode.Vanish);
            base.PostClose();
        }
        private readonly TWLK_WorkbenchHex background = new TWLK_WorkbenchHex();

    }
}
