using System;
using UnityEngine;
using Verse;
using Verse.AI;
using RimWorld;
namespace TWLK
{
    public partial class Dialog_TWLK_BattleRifleModification
    {
        private TWLK_WeaponWorkbench workbenchView;
        private TWLK_WeaponWorkbench CreateWorkbench()
        {
            var model = new TWLK_WorkbenchModel();
            model.Owner = this;
            model.Profile = profile;
            model.HasStock = WorkbenchSlotVisible(7);
            model.Weapon = rifle.parent;
            model.Draft = visualDraft;
            model.Refresh = () => { RefreshDraft(); model.StockStats=stockStats; model.InstalledStats=installedStats; model.DraftStats=draftStats; model.Cost=costText; model.CanApply=hasChange&&unlocked&&hasMaterials; };
            model.Part = index => WorkbenchPart(index, false);
            model.InstalledPart = index => WorkbenchPart(index, true);
            model.Options = (index, side) => {
                selectedSlot=(TWLK_BattleRifleAttachmentSlot)index;laserSideRail=side;
                if(!WorkbenchSlotVisible(index==6?7:index==4&&side?6:index))return TWLK_CommonAttachmentRemoval.EmptyOptions;
                if(factorySlots.Contains(selectedSlot))return slotOptions[selectedSlot];
                if(index==4)return TWLK_CommonParts.OptionsForRail(profile,loadout.barrel,side);
                if(index==5)return TWLK_NewMuzzleParts.OptionsFor(profile,loadout.barrel,loadout.grip,loadout.special);
                return AllOptionsFor(selectedSlot);
            };
            model.Choose = (index, side, id) => { selectedSlot=(TWLK_BattleRifleAttachmentSlot)index;laserSideRail=side;SetSelectedAttachment(id); };
            model.SlotVisible = WorkbenchSlotVisible;
            model.Factory = index => factorySlots.Contains((TWLK_BattleRifleAttachmentSlot)index);
            model.FactoryLabel = index => FactoryAttachmentLabel((TWLK_BattleRifleAttachmentSlot)index);
            model.CreatePreview = (slot,state) => TWLK_BattleRifleAttachmentGraphics.CreateDragPreview(profile, loadout, slot, state);
            if(TWLK_AuthorWeaponArt.Target(profile)||TWLK_ModularArt.Styles(profile,loadout.barrel)>0)model.CompletePreview=CompletePreviewForWorkbench;
            model.ApplyVisual = () => { rifle.visualAdjustment.CopyFrom(visualDraft); previewResolved=false; };
            model.Apply = WorkbenchApply;
            model.Reset = () => {
                loadout.barrel = currentLoadout.barrel;
                loadout.feed = currentLoadout.feed;
                loadout.sight = currentLoadout.sight;
                loadout.grip = currentLoadout.grip;
                loadout.special = currentLoadout.special;
                loadout.railKnife = currentLoadout.railKnife;
                loadout.stock = currentLoadout.stock;
                loadout.muzzle = currentLoadout.muzzle;
                visualDraft.CopyFrom(rifle.visualAdjustment);
                laserSideRail = TWLK_CommonParts.IsSideLaser(loadout.special);
                attachmentBrowser.ResetScroll();


            };
            model.Save = name => {presetNameBuffer=name;SavePreset(TWLK_WeaponLoadoutPresetUtility.GroupForProfile(profile));};
            model.Load = () => TWLK_WeaponLoadoutPresetUtility.OpenSelectionMenu(TWLK_WeaponLoadoutPresetUtility.GroupForProfile(profile),false,ApplyPreset);
            model.Delete = () => TWLK_WeaponLoadoutPresetUtility.OpenSelectionMenu(TWLK_WeaponLoadoutPresetUtility.GroupForProfile(profile),true,DeletePreset);
            model.Mode = statMode;
            var props = rifleProps;
            if(props?.compatibleAmmoDefs != null)foreach(var ammo in props.compatibleAmmoDefs)
            {var projectile=props.ammoCaliber?.ProjectileFor(ammo);if(projectile?.projectile!=null){model.BaseArmorPenetration=projectile.projectile.GetArmorPenetration((Thing)null,null);break;}}
            return new TWLK_WeaponWorkbench(model);
        }
        private Texture2D CompletePreviewForWorkbench(int density)
            => TWLK_BattleRifleAttachmentGraphics.PreviewTextureForCanvasDisplay(profile,loadout,visualDraft,density);

        private string WorkbenchPart(int index,bool current)
        {
            var item=current?currentLoadout:loadout;
            switch(index){case 0:return item.barrel;case 1:return item.feed;case 2:return item.sight;case 3:return item.grip;case 4:return item.special;case 5:return item.muzzle;case 7:return item.stock;default:return item.railKnife;}
        }
        private void WorkbenchApply()
        {
            RefreshDraft();
                if (!hasChange)
                {
                    Messages.Message(
                        TWLK_Translation.Get("TWLK_Message_ModificationUnchanged"),
                        MessageTypeDefOf.RejectInput,
                        historical: false);
                    return;
                }

                if (!AttachmentsUnlocked())
                {
                    Messages.Message(
                        TWLK_Translation.Get("TWLK_Message_ModificationLocked"),
                        MessageTypeDefOf.RejectInput,
                        historical: false);
                    return;
                }

                if (!TWLK_AttachmentEconomy.HasMaterials(
                        pawn.Map, draftCost, out string missing))
                {
                    Messages.Message(
                        TWLK_Translation.Format("TWLK_Message_ModificationFailed", missing),
                        MessageTypeDefOf.RejectInput,
                        historical: false);
                    return;
                }

                Job job = JobMaker.MakeJob(
                    TWLK_BattleRifleJobDefOf.TWLK_InstallBattleRifleAttachment,
                    workbench);
                job.playerForced = true;
                TWLK_ModificationRequest.ForRifle(profile, loadout).BindTo(job, rifle.parent, visualDraft);
                if (pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc))
                {
                    Close();
                }

        }
        public override void PostClose()
        {workbenchView?.Dispose();workbenchView=null;base.PostClose();}

        // Barrel slot policy helpers; appended to preserve existing generated member names.
        private bool WorkbenchSlotVisible(int index)
        {
            switch(index)
            {
                case 7:return TWLK_WeaponAttachmentProfiles.SlotEnabled(profile, TWLK_BattleRifleAttachmentSlot.Stock);
                case 2:return !TWLK_ExtensionRegistry.SlotDisabled(profile,TWLK_AdjustableAttachment.Sight,loadout.barrel);
                case 3:return !TWLK_ExtensionRegistry.SlotDisabled(profile,TWLK_AdjustableAttachment.Grip,loadout.barrel);
                case 4:return !TWLK_ExtensionRegistry.SlotDisabled(profile,TWLK_AdjustableAttachment.Laser,loadout.barrel);
                case 5:return !TWLK_ExtensionRegistry.SlotDisabled(profile,TWLK_AdjustableAttachment.Muzzle,loadout.barrel);
                case 6:return !TWLK_ExtensionRegistry.SlotDisabled(profile,TWLK_AdjustableAttachment.SideLaser,loadout.barrel)
                    || !TWLK_ExtensionRegistry.SlotDisabled(profile,TWLK_AdjustableAttachment.Knife,loadout.barrel);
                default:return true;
            }
        }
    }
}
