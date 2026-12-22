using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Verse;
using Visual = TWLK.TWLK_AttachmentVisualAdjustment;

namespace TWLK.Skins15
{
    // Cosmetic data follows the existing instance, draft and preset lifecycle.
    public static class Picker
    {
        sealed class Option { public int Id, Variant; }
        static readonly ConditionalWeakTable<Visual,Option> choices = new ConditionalWeakTable<Visual,Option>();
        internal static int Read(Visual value) => value!=null && choices.TryGetValue(value,out var slot) ? slot.Id : 0;
        internal static void Write(Visual value,int id)
        {
            if(value==null || id==Read(value)) return;
            choices.GetOrCreateValue(value).Id=id;
            value.revision++;
        }
        internal static int Variant(Visual v) => v!=null && choices.TryGetValue(v,out var item) ? item.Variant : 0;
        static void SetVariant(Visual v,int id)
        {
            if(v==null || id==Variant(v))return;
            choices.GetOrCreateValue(v).Variant=id;
            v.revision++;
        }
        static void Copy(Visual __instance, Visual x)
        {
            Write(__instance,Read(x));
            SetVariant(__instance,Variant(x));
        }
        static void Clear(Visual __instance) => Copy(__instance,null);
        static void Serialize(Visual __instance)
        {
            int id=Read(__instance);
            Scribe_Values.Look(ref id,"twlkRearAppearance",0);
            if(Scribe.mode==LoadSaveMode.LoadingVars) Write(__instance,id>=1 && id<=4 ? id : 0);
            int variant=Variant(__instance);
            Scribe_Values.Look(ref variant,"twlkArtVariant",0);
            if(Scribe.mode==LoadSaveMode.LoadingVars) SetVariant(__instance,variant>=1 && variant<=4 ? variant : 0);
        }
        static void Stamp(Visual __instance,ref string __result)
        {
            int id=Read(__instance);
            if(id!=0) __result+="|rear:"+id;
            int variant=Variant(__instance);
            if(variant!=0) __result+="|art:"+variant;
        }
        internal static Type Host(string name)=>typeof(Visual).Assembly.GetType("TWLK.TWLK_"+name,true);
        static readonly Type View=Host("WeaponWorkbench"),Model=Host("WorkbenchModel");
        static readonly FieldInfo model=Field(View,"model"),draft=Field(Model,"Draft"),apply=Field(Model,"ApplyVisual"),
            profile=Field(Model,"Profile"),part=Field(Model,"Part"),identity=Field(View,"identity"),
            stage=Field(View,"stage"),selecting=Field(View,"pickerOpen"),saving=Field(View,"saveOpen"),
            controls=Field(View,"controls"),selected=Field(View,"hasSelection"),mode=Field(View,"pointerMode");
        static FieldInfo Field(Type type,string name)=>AccessTools.Field(type,name)??throw new MissingFieldException(type.Name,name);
        delegate void Caption(Rect r,string text,Color color,int size,TextAnchor align);
        static readonly Caption Label=(Caption)AccessTools.Method(Host("WorkbenchTheme"),"Label").CreateDelegate(typeof(Caption));
        static string[] Names
        {
            get
            {
                // RimWorld's language folders can include a native-language label.
                string folder = LanguageDatabase.activeLanguage?.folderName ?? "";
                if (folder.StartsWith("ChineseSimplified", StringComparison.OrdinalIgnoreCase)) return Hans;
                if (folder.StartsWith("ChineseTraditional", StringComparison.OrdinalIgnoreCase)) return Hant;
                return English;
            }
        }
        static readonly string[] Hans={"默认","改进型","战术形","机动形","稳定型","后部外观","只改变外观，选择后立即生效"};
        static readonly string[] Hant={"預設","改進型","戰術形","機動形","穩定型","後部外觀","僅改變外觀，選擇後立即生效"};
        static readonly string[] English={"Default","Improved","Tactical","Mobile","Stable","Rear style","Cosmetic only. Applies immediately."};
        static Paint.Row Row(object m) => Paint.Find((string)profile.GetValue(m),((Func<int,string>)part.GetValue(m))(0));
        public static int Current(object workbench) => Read((Visual)draft.GetValue(model.GetValue(workbench)));
        public static int CurrentVariant(object workbench) => Variant((Visual)draft.GetValue(model.GetValue(workbench)));
        internal static string OverrideLayer(string p,int id)
        {
            if(id!=1)return null;
            switch(p)
            {
                case "MilitiaRifle": return "TWLK_MilitiaRifle_MagHighCapacity";
                case "MilitiaPDW": return "TWLK_MilitiaPDW_MagHighCapacity";
                case "BattleRifle": return "TWLK_RifleAttachment_MagShort";
                case "TWLK_Field_M1911Dark":
                case "TWLK_Field_M1911Silver": return "cosmetic4";
                default: return null;
            }
        }
        static int Alternatives(string p, Paint.Row row)
        {
            if(row==null)return 0;
            if(p=="FreedomRookieRifle")return 2;
            string key=OverrideLayer(p,1);
            return key!=null && row.Layers.ContainsKey(key)?1:0;
        }
        public static bool ChooseVariant(object workbench,int id)
        {
            object m=model.GetValue(workbench);
            int n=Alternatives((string)profile.GetValue(m),Row(m));
            if(n==0 || id<0 || id>n || !(draft.GetValue(m) is Visual v) ||
               !(apply.GetValue(m) is Action commit))return false;
            SetVariant(v,id);
            commit();
            identity.SetValue(workbench,null);
            return true;
        }
        public static bool Choose(object workbench,int style)
        {
            object m=model.GetValue(workbench);
            var row=Row(m);
            if(row==null || !row.Has(style) || !row.Has(1)) return false;
            var v=(Visual)draft.GetValue(m);
            if(v==null || !(apply.GetValue(m) is Action commit))return false;
            Write(v,style);
            commit();
            identity.SetValue(workbench,null);
            return true;
        }
        static readonly string[] ExtraHans={"跟随配置","短款","长款","扩容款","外观款式","弹匣外观"};
        static readonly string[] ExtraHant={"跟隨配置","短款","長款","擴容款","外觀款式","彈匣外觀"};
        static readonly string[] ExtraEnglish={"Automatic","Short","Long","Large","Body style","Magazine style"};
        static void Show(object __instance)
        {
            if((bool)saving.GetValue(__instance)||(bool)selecting.GetValue(__instance)) return;
            var m=model.GetValue(__instance);
            if(!(draft.GetValue(m) is Visual v))return;
            var row=Row(m);
            if(row==null)return;
            var p=(string)profile.GetValue(m);
            int count=Alternatives(p,row);
            bool rear=row.Has(1);
            if(!rear && count==0)return;
            var s=(Rect)stage.GetValue(__instance);
            float w=Mathf.Min(Mathf.Clamp(s.width*.19f,140f,176f),s.width*.25f-6);
            var r=new Rect(s.x+s.width*.125f-w/2,s.y+s.height*.9f-55,w,110);
            if((bool)selected.GetValue(__instance)&&r.Overlaps((Rect)controls.GetValue(__instance)))return;
            var language=Names;
            if(count>0)
            {
                var extra=language==Hans?ExtraHans:language==Hant?ExtraHant:ExtraEnglish;
                int currentExtra=Variant(v);
                int index=count==2 || p=="BattleRifle" ? 1 : 3;
                string label=currentExtra==0 || currentExtra>count?extra[0]:extra[index+currentExtra-1];
                var area=rear?new Rect(r.x,r.y+56,w,54):r;
                if(Event.current.type==EventType.Repaint)
                {
                    Widgets.DrawBoxSolid(area,Mouse.IsOver(area)?new Color(.07f,.15f,.21f):new Color(.031f,.063f,.098f,.98f));
                    Label(new Rect(area.x+7,area.y+2,w-14,23),extra[count==2?4:5],new Color(.66f,.75f,.81f),15,TextAnchor.MiddleLeft);
                    Label(new Rect(area.x+3,area.y+(rear?24:36),w-6,27),label+" ▾",new Color(.79f,.91f,.91f),16,TextAnchor.MiddleCenter);
                }
                TooltipHandler.TipRegion(area,language[6]);
                if(GUI.enabled && (int)mode.GetValue(__instance)==0 && Widgets.ButtonInvisible(area,true))
                {
                    var menu=new List<FloatMenuOption>();
                    for(int n=0;n<=count;n++)
                    {
                        int value=n;
                        menu.Add(new FloatMenuOption(n==0?extra[0]:extra[index+n-1],()=>ChooseVariant(__instance,value)));
                    }
                    Find.WindowStack.Add(new FloatMenu(menu));
                    return;
                }
                if(!rear)return;
                r.height=54;
            }
            int current=Read(v);
            if(!row.Has(current))current=0;
            if(Event.current.type==EventType.Repaint)
            {
                Widgets.DrawBoxSolid(r,Mouse.IsOver(r)?new Color(.07f,.15f,.21f):new Color(.031f,.063f,.098f,.98f));
                var old=GUI.color;
                GUI.color=new Color(.25f,.34f,.42f,.65f);
                Widgets.DrawBox(r,1);
                GUI.color=old;
                Label(new Rect(r.x+7,r.y+2,w-14,23),language[5],new Color(.66f,.75f,.81f),15,TextAnchor.MiddleLeft);
                Label(new Rect(r.x+3,r.y+(count>0?24:34),w-6,27),language[current],new Color(.79f,.91f,.91f),17,TextAnchor.MiddleCenter);
                if(count==0)for(int i=0;i<5;i++)if(row.Has(i))
                    Widgets.DrawBoxSolid(new Rect(r.center.x+(i-2)*16-6,r.yMax-22,12,3),i==current?new Color(.49f,.86f,.8f):new Color(.23f,.32f,.4f));
            }
            TooltipHandler.TipRegion(r,language[6]);
            if(!GUI.enabled || (int)mode.GetValue(__instance)!=0 || !Widgets.ButtonInvisible(r,true))return;
            var options=new List<FloatMenuOption>();
            for(int i=0;i<=4;i++)if(row.Has(i)){
                int value=i;
                options.Add(new FloatMenuOption(language[i],()=>Choose(__instance,value)));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }
        internal static void Install(Harmony h)
        {
            void After(string method,string hook) => h.Patch(AccessTools.DeclaredMethod(typeof(Visual),method),
                postfix:new HarmonyMethod(typeof(Picker),hook));
            After("BuildKey",nameof(Stamp));
            After("CopyFrom",nameof(Copy));
            After("ResetAll",nameof(Clear));
            After("ExposeData",nameof(Serialize));
            h.Patch(AccessTools.DeclaredMethod(View,"HandlePointer"),prefix:new HarmonyMethod(typeof(Picker),nameof(Show)));
        }
    }
}
