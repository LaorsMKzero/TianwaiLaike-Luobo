using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TWLK
{
    public sealed class CompProperties_TWLK_MeleeModular : CompProperties
    {
        public string attachmentProfile;
        public CompProperties_TWLK_MeleeModular() { compClass = typeof(Comp_TWLK_MeleeModular); }
        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (!TWLK_WeaponAttachmentProfiles.IsKnownProfile(attachmentProfile)) yield return "Unknown melee attachment profile: " + attachmentProfile;
        }
    }

    // Only the tool copies belonging to this exact weapon instance are changed.
    // VerbTracker keeps the same copies so a reconfiguration never changes verb IDs.
    public sealed class Comp_TWLK_MeleeModular : ThingComp, ITWLK_DynamicWeaponGraphic
    {
        public string gripAttachment, headAttachment;
        public string Profile => ((CompProperties_TWLK_MeleeModular)props).attachmentProfile;
        public string Key => Profile + "|" + gripAttachment + "|" + headAttachment + TWLK_VanillaTextureOutline.CacheKey;
        private string graphicKey;
        private Graphic groundGraphic, heldGraphic;
        private List<Tool> sourceTools, instanceTools;
        private static readonly MethodInfo CloneTool = AccessTools.Method(typeof(object), "MemberwiseClone");
        public TWLK_BattleRifleLoadout Loadout => new TWLK_BattleRifleLoadout { grip = gripAttachment, special = headAttachment };

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref gripAttachment, "TWLK_meleeGrip");
            Scribe_Values.Look(ref headAttachment, "TWLK_meleeHead");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                gripAttachment = TWLK_CommonAttachmentRemoval.CanonicalId(gripAttachment);
                headAttachment = TWLK_CommonAttachmentRemoval.CanonicalId(headAttachment);
                gripAttachment = Legal(TWLK_BattleRifleAttachmentSlot.Grip, gripAttachment) ? gripAttachment : null;
                headAttachment = Legal(TWLK_BattleRifleAttachmentSlot.Special, headAttachment) ? headAttachment : null;
            }
        }
        private bool Legal(TWLK_BattleRifleAttachmentSlot slot, string id) => Array.IndexOf(TWLK_WeaponAttachmentProfiles.OptionsFor(Profile, slot), id) >= 0;
        public bool Apply(TWLK_BattleRifleLoadout next)
        {
            if (next == null || next.barrel != null || next.feed != null || next.sight != null || next.muzzle != null || next.railKnife != null ||
                !Legal(TWLK_BattleRifleAttachmentSlot.Grip, next.grip) || !Legal(TWLK_BattleRifleAttachmentSlot.Special, next.special) ||
                !TWLK_ResearchProgression.IsLoadoutPartAvailable(Profile, next.grip) || !TWLK_ResearchProgression.IsLoadoutPartAvailable(Profile, next.special)) return false;
            gripAttachment = next.grip; headAttachment = next.special;
            if (sourceTools != null) ToolsFor(sourceTools);
            return true;
        }
        public List<Tool> ToolsFor(List<Tool> original)
        {
            if (original == null) return original;
            if (!ReferenceEquals(sourceTools, original) || instanceTools == null || instanceTools.Count != original.Count)
            {
                sourceTools = original;
                instanceTools = original.Select(t => (Tool)CloneTool.Invoke(t, null)).ToList();
            }
            Factors(Loadout, out float damage, out float cooldown, out float penetration);
            for (int i = 0; i < instanceTools.Count; i++)
            {
                instanceTools[i].power = original[i].power * damage;
                instanceTools[i].cooldownTime = original[i].cooldownTime * cooldown;
                instanceTools[i].armorPenetration = original[i].armorPenetration * penetration;
            }
            return instanceTools;
        }
        public static void Factors(TWLK_BattleRifleLoadout loadout, out float damage, out float cooldown, out float penetration)
        {
            damage = cooldown = penetration = 1;
            foreach (string id in new[] { loadout.grip, loadout.special })
            {
                var part = TWLK_ExtensionRegistry.Attachment(id);
                if (part == null) continue;
                damage *= part.meleeDamage; cooldown *= part.meleeCooldown; penetration *= part.meleePenetration;
            }
        }
        public Graphic DynamicGraphic
        {
            get
            {
                bool equipped = TWLK_ModularWeaponGraphicContext.DrawingEquipment;
                if (graphicKey != Key) { groundGraphic = heldGraphic = null; graphicKey = Key; }
                Graphic remembered = equipped ? heldGraphic : groundGraphic;
                if (remembered != null) return remembered;
                var texture = TWLK_BattleRifleAttachmentGraphics.CreateAdjustedTexture(Profile, null, null, null,
                    gripAttachment, headAttachment, null, false);
                if (texture == null) return null;
                var size = equipped ? parent.def.graphicData.drawSize : TWLK_ModularWeaponGraphicContext.GroundDrawSizeFor(parent.def);
                Graphic graphic = TWLK_ResourceCaches.CreateGraphic(texture, ShaderDatabase.Cutout, size, Color.white, Color.white);
                if (equipped) heldGraphic = graphic; else groundGraphic = graphic;
                return graphic;
            }
        }
        public Texture2D CreateIcon() => TWLK_BattleRifleAttachmentGraphics.CreateAdjustedTexture(Profile, null, null, null,
            gripAttachment, headAttachment, null, false, forIcon: true);
        public override string CompInspectStringExtra() => TWLK_Translation.Get("TWLK_Melee_Grip") + ": " + TWLK_WeaponAttachmentProfiles.AttachmentLabel(Profile, gripAttachment) + "\n" +
            TWLK_Translation.Get("TWLK_Melee_Head") + ": " + TWLK_WeaponAttachmentProfiles.AttachmentLabel(Profile, headAttachment);
    }

    [HarmonyPatch(typeof(CompEquippable), nameof(CompEquippable.Tools), MethodType.Getter)]
    internal static class TWLK_Patch_MeleeModularTools
    {
        private static void Postfix(CompEquippable __instance, ref List<Tool> __result)
        {
            var comp = __instance.parent.GetComp<Comp_TWLK_MeleeModular>();
            if (comp != null) __result = comp.ToolsFor(__result);
        }
    }

    public sealed class JobDriver_TWLK_InstallMeleeAttachment : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => pawn.equipment?.Primary != job.targetB.Thing || pawn.equipment?.Primary?.GetComp<Comp_TWLK_MeleeModular>() == null);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
            Toil wait = Toils_General.Wait(180); wait.WithProgressBarToilDelay(TargetIndex.A); yield return wait;
            yield return Toils_General.Do(() =>
            {
                var comp = pawn.equipment?.Primary?.GetComp<Comp_TWLK_MeleeModular>();
                if (comp == null || !TWLK_AttachmentInstallState.TryRifleLoadout(job, comp.Profile, out var next)) { EndJobWith(JobCondition.Incompletable); return; }
                var cost = Cost(comp.Loadout, next);
                if (!TWLK_AttachmentEconomy.TryApplyWithMaterials(pawn.Map, cost, () => comp.Apply(next), out _)) EndJobWith(JobCondition.Incompletable);
            });
        }
        internal static TWLK_AttachmentEconomy.Cost Cost(TWLK_BattleRifleLoadout current, TWLK_BattleRifleLoadout next)
        {
            var result = new TWLK_AttachmentEconomy.Cost();
            TWLK_AttachmentEconomy.AccumulateSlotChange(ref result, current.grip, next.grip);
            TWLK_AttachmentEconomy.AccumulateSlotChange(ref result, current.special, next.special);
            return result;
        }
    }

    public sealed partial class Dialog_TWLK_MeleeModification : Window
    {
        private readonly Pawn pawn;
        private readonly Thing bench;
        private readonly Comp_TWLK_MeleeModular comp;
        private TWLK_BattleRifleLoadout draft;
        private readonly TWLK_AttachmentBrowser browser = new TWLK_AttachmentBrowser();
        private TWLK_BattleRifleAttachmentSlot slot = TWLK_BattleRifleAttachmentSlot.Grip;
        private string presetName = "";
        public override Vector2 InitialSize => new Vector2(1450, 800);
        public Dialog_TWLK_MeleeModification(Pawn pawn, Thing bench, Comp_TWLK_MeleeModular comp)
        {
            this.pawn = pawn; this.bench = bench; this.comp = comp; draft = comp.Loadout;
            forcePause = true; doCloseX = true; absorbInputAroundWindow = true;
        }
        public override void DoWindowContents(Rect rect)
        {
            if (workbenchView == null) workbenchView = CreateWorkbench();
            workbenchView.Draw(rect);
        }
    }
}
