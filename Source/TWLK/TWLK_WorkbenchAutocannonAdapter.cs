using System;
using UnityEngine;
using Verse;
using Verse.AI;
using RimWorld;
namespace TWLK
{
    public partial class Dialog_TWLK_AutocannonModification
    {
        private TWLK_WeaponWorkbench workbenchView;
        private TWLK_WeaponWorkbench CreateWorkbench()
        {
            var model = new TWLK_WorkbenchModel();
            model.Owner = this;
            model.Profile = "Autocannon";
            model.Weapon = cannon.parent;
            model.Draft = visualDraft;
            model.Refresh = () => { RefreshDraft(); model.StockStats=stockStats; model.InstalledStats=installedStats; model.DraftStats=draftStats; model.Cost=costText; model.CanApply=hasChange&&unlocked&&hasMaterials; };
            model.Part = index => WorkbenchPart(index, false);
            model.InstalledPart = index => WorkbenchPart(index, true);
            model.Options = (index, side) => {
                selectedSlot=(TWLK_AutocannonAttachmentSlot)index;laserSideRail=side;
                if(index==4)return TWLK_CommonParts.OptionsForRail("Autocannon",loadout.barrel,side);
                if(index==5)return TWLK_NewMuzzleParts.OptionsFor("Autocannon",loadout.barrel,loadout.grip,loadout.special);
                return AllOptionsFor(selectedSlot);
            };
            model.Choose = (index, side, id) => { selectedSlot=(TWLK_AutocannonAttachmentSlot)index;laserSideRail=side;SetSelectedAttachment(id); };
            model.Factory = index => false;
            model.FactoryLabel = index => string.Empty;
            model.CreatePreview = (slot,state) => TWLK_AutocannonAttachmentGraphics.CreateDragPreview(loadout, slot, state);
            model.CompletePreview = density => TWLK_AutocannonAuthorArt.HasCore(loadout.barrel)
                ? TWLK_AutocannonAttachmentGraphics.PreviewTextureForCanvasDisplay(loadout, visualDraft, density)
                : null;
            model.ApplyVisual = () => { cannon.visualAdjustment.CopyFrom(visualDraft); previewResolved=false; };
            model.Apply = WorkbenchApply;
            model.Reset = () => {
                loadout.barrel = currentLoadout.barrel;
                loadout.feed = currentLoadout.feed;
                loadout.sight = currentLoadout.sight;
                loadout.grip = currentLoadout.grip;
                loadout.special = currentLoadout.special;
                loadout.railKnife = currentLoadout.railKnife;
                loadout.muzzle = currentLoadout.muzzle;
                visualDraft.CopyFrom(cannon.visualAdjustment);
                laserSideRail = TWLK_CommonParts.IsSideLaser(loadout.special);
                attachmentBrowser.ResetScroll();


            };
            model.Save = name => {presetNameBuffer=name;SavePreset(TWLK_WeaponLoadoutPresetUtility.AutocannonGroup);};
            model.Load = () => TWLK_WeaponLoadoutPresetUtility.OpenSelectionMenu(TWLK_WeaponLoadoutPresetUtility.AutocannonGroup,false,ApplyPreset);
            model.Delete = () => TWLK_WeaponLoadoutPresetUtility.OpenSelectionMenu(TWLK_WeaponLoadoutPresetUtility.AutocannonGroup,true,DeletePreset);
            model.Mode = statMode;
            var props = (cannon.props as CompProperties_TWLK_Autocannon);
            if(props?.compatibleAmmoDefs != null)foreach(var ammo in props.compatibleAmmoDefs)
            {var projectile=props.ammoCaliber?.ProjectileFor(ammo);if(projectile?.projectile!=null){model.BaseArmorPenetration=projectile.projectile.GetArmorPenetration((Thing)null,null);break;}}
            return new TWLK_WeaponWorkbench(model);
        }
        private string WorkbenchPart(int index,bool current)
        {
            var item=current?currentLoadout:loadout;
            switch(index){case 0:return item.barrel;case 1:return item.feed;case 2:return item.sight;case 3:return item.grip;case 4:return item.special;case 5:return item.muzzle;default:return item.railKnife;}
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
                    TWLK_AttachmentJobDefOf.TWLK_InstallAutocannonAttachment,
                    workbench);
                job.playerForced = true;
                TWLK_ModificationRequest.ForAutocannon(loadout).BindTo(job, cannon.parent, visualDraft);
                if (pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc))
                {
                    Close();
                }

        }
        public override void PostClose()
        {workbenchView?.Dispose();workbenchView=null;base.PostClose();}
    }
}
