using System;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace TWLK
{
    public sealed partial class Dialog_TWLK_MeleeModification
    {
        private TWLK_WeaponWorkbench workbenchView;
        private TWLK_WorkbenchModel workbenchModel;
        private string refreshedMeleeKey;
        private TWLK_AttachmentEconomy.Cost workbenchCost;
        private float nextMeleeStatsRefresh;
        private TWLK_WeaponWorkbench CreateWorkbench()
        {
            refreshedMeleeKey=null;
            var model = new TWLK_WorkbenchModel { Owner=this, Profile=comp.Profile, Weapon=comp.parent,
                Melee=true, Draft=new TWLK_AttachmentVisualAdjustment() };
            workbenchModel=model;
            model.Part = i => i==3?draft.grip:i==4?draft.special:null;
            model.InstalledPart = i => i==3?comp.gripAttachment:i==4?comp.headAttachment:null;
            model.Factory = i => i!=3&&i!=4;
            model.FactoryLabel = i => "";
            model.Options = (i,side) => i==3||i==4?TWLK_WeaponAttachmentProfiles.OptionsFor(comp.Profile,(TWLK_BattleRifleAttachmentSlot)i):Array.Empty<string>();
            model.Choose = (i,side,id) => {
                if((i!=3&&i!=4)||Array.IndexOf(model.Options(i,false),id)<0)return;
                if(id!=null&&!TWLK_ResearchProgression.IsLoadoutPartAvailable(comp.Profile,id))return;
                if(i==3)draft.grip=id;else draft.special=id;
            };
            model.CreatePreview=(selected,state)=>TWLK_BattleRifleAttachmentGraphics.CreateDragPreview(comp.Profile,draft,selected,state);
            model.ApplyVisual=()=>{};
            model.Refresh=RefreshWorkbench;
            model.Reset=()=>{draft=comp.Loadout;};
            model.Apply=ApplyWorkbench;
            model.Save=name=>Current.Game.GetComponent<TWLK_GameComponent>().SaveWeaponLoadoutPreset(comp.Profile,name,null,null,null,draft.grip,draft.special);
            model.Load=()=>TWLK_WeaponLoadoutPresetUtility.OpenSelectionMenu(comp.Profile,false,p=>draft=new TWLK_BattleRifleLoadout{grip=p.grip,special=p.special});
            return new TWLK_WeaponWorkbench(model);
        }
        private void RefreshWorkbench()
        {
            string key=draft.grip+"|"+draft.special+"|"+comp.gripAttachment+"|"+comp.headAttachment;
            bool changed=key!=refreshedMeleeKey;
            if(changed||Time.realtimeSinceStartup>=nextMeleeStatsRefresh)
            {
                nextMeleeStatsRefresh=Time.realtimeSinceStartup+.5f;
                refreshedMeleeKey=key;
                workbenchModel.DraftMeleeStats=MeleeStatsFor(draft);
                workbenchModel.InstalledMeleeStats=MeleeStatsFor(comp.Loadout);
                workbenchModel.StockMeleeStats=MeleeStatsFor(new TWLK_BattleRifleLoadout());
            }
            if(changed)
            {
                workbenchCost=JobDriver_TWLK_InstallMeleeAttachment.Cost(comp.Loadout,draft);
                workbenchModel.Cost=TWLK_AttachmentEconomy.FormatCost(workbenchCost);
            }
            bool legal=Array.IndexOf(TWLK_WeaponAttachmentProfiles.OptionsFor(comp.Profile,TWLK_BattleRifleAttachmentSlot.Grip),draft.grip)>=0&&
                Array.IndexOf(TWLK_WeaponAttachmentProfiles.OptionsFor(comp.Profile,TWLK_BattleRifleAttachmentSlot.Special),draft.special)>=0;
            bool contextValid=pawn?.Map!=null&&pawn.jobs!=null&&pawn.Spawned&&bench!=null&&!bench.Destroyed&&bench.Spawned&&bench.Map==pawn.Map&&pawn.equipment?.Primary==comp.parent;
            workbenchModel.CanApply=contextValid&&legal&&(draft.grip!=comp.gripAttachment||draft.special!=comp.headAttachment)&&
                TWLK_ResearchProgression.IsLoadoutPartAvailable(comp.Profile,draft.grip)&&TWLK_ResearchProgression.IsLoadoutPartAvailable(comp.Profile,draft.special)&&
                TWLK_AttachmentEconomy.HasMaterials(pawn.Map,workbenchCost,out _);
        }
        private Vector3 MeleeStatsFor(TWLK_BattleRifleLoadout loadout)
        {
            Comp_TWLK_MeleeModular.Factors(loadout,out float damage,out float cooldown,out float penetration);
            // Preview copies only. Never change the actual weapon, its tools or
            // the actor while comparing an unapplied draft with installed/stock.
            var clone=AccessTools.Method(typeof(object),"MemberwiseClone");
            var tools=comp.parent.def.tools?.Select(tool=>{
                var copy=(Tool)clone.Invoke(tool,null);
                copy.power*=damage;copy.cooldownTime*=cooldown;copy.armorPenetration*=penetration;
                return copy;
            }).ToList();
            Vector3 sum=Vector3.zero;float total=0f;
            foreach(var attack in VerbUtility.GetAllVerbProperties(comp.parent.def.Verbs,tools))
            {
                var properties=attack.verbProps;if(!properties.IsMeleeAttack)continue;
                float weight=properties.AdjustedMeleeSelectionWeight(attack.tool,pawn,comp.parent,null,false);
                if(!(weight>0f)||float.IsNaN(weight)||float.IsInfinity(weight))continue;
                sum+=new Vector3(properties.AdjustedMeleeDamageAmount(attack.tool,pawn,comp.parent,null),
                    properties.AdjustedCooldown(attack.tool,pawn,comp.parent),
                    properties.AdjustedArmorPenetration(attack.tool,pawn,comp.parent,null))*weight;
                total+=weight;
            }
            return total>0f?sum/total:Vector3.zero;
        }
        private void ApplyWorkbench()
        {
            RefreshWorkbench();if(!workbenchModel.CanApply)return;
            Job job=JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("TWLK_InstallMeleeAttachment"),bench);
            job.playerForced=true;
            TWLK_ModificationRequest.ForRifle(comp.Profile,draft).BindTo(job,comp.parent);
            if(pawn.jobs.TryTakeOrderedJob(job,JobTag.Misc))Close();
        }
        public override void PostClose()
        {
            workbenchView?.Dispose();workbenchView=null;workbenchModel=null;base.PostClose();
        }
    }
}
