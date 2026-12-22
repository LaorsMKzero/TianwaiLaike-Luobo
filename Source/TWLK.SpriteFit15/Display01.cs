using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;
using Slot = TWLK.TWLK_AdjustableAttachment;
using Preview = TWLK.TWLK_AttachmentDragPreview;

namespace TWLK.SpriteFit15
{
    // All coordinates refer to the top-left of the original logical artboard.
    [StaticConstructorOnStartup]
    internal static class Display
    {
        const string Owner="laors.tianwailaike.sprite-fit15";
        sealed class Placement
        {
            internal readonly string Profile;
            internal readonly int Width, Height, X, Y, Top;
            internal Placement(string p,int w,int h,int x,int y,int top)
            {Profile=p; Width=w; Height=h; X=x; Y=y; Top=top;}
        }
        static readonly Dictionary<string,Placement> Table=new Dictionary<string,Placement>(StringComparer.Ordinal);
        static void Add(string p,string b,int w,int h,int x,int y,int top=0)
            =>Table.Add(b,new Placement(p,w,h,x,y,top));

        static FieldInfo Field(Type t,string n)=>AccessTools.Field(t,n)??throw new MissingFieldException(t.Name,n);
        static FieldInfo active,applied,skinFrame,profile,variant,density,canvasW,canvasH,sprites,slot,rail,
                         bounds,stamp,stampY,layer,pixels,width,height,shiftX,shiftY;
        static Display()
        {
            var harmony=new Harmony(Owner);
            try
            {
                Catalog();
                var cap=AccessTools.Inner(typeof(Preview),"Capture");
                var sprite=AccessTools.Inner(typeof(Preview),"Sprite");
                var paint=AccessTools.TypeByName("TWLK.Skins15.Paint");
                if (paint==null) return;
                skinFrame=Field(paint,"active"); applied=Field(skinFrame.FieldType,"Applied");
                active=Field(typeof(Preview),"Active");
                profile=Field(cap,"Profile"); variant=Field(cap,"Barrel"); density=Field(cap,"Resolution");
                canvasW=Field(cap,"CoreWidth"); canvasH=Field(cap,"Height"); sprites=Field(cap,"Sprites");
                bounds=Field(sprite,"Bounds"); slot=Field(sprite,"Slot"); rail=Field(sprite,"IsRail");
                shiftX=Field(sprite,"X"); shiftY=Field(sprite,"Y");
                stamp=Field(sprite,"Stamp"); stampY=Field(stamp.FieldType,"Bottom");
                layer=Field(sprite,"Layer"); pixels=Field(layer.FieldType,"Pixels");
                width=Field(layer.FieldType,"Width"); height=Field(layer.FieldType,"Height");
                var host=typeof(Preview).Assembly;
                var part=AccessTools.DeclaredMethod(typeof(Preview),"CapturePart",new[]{typeof(string),
                    host.GetType("TWLK.TWLK_SourceImage",true),typeof(int),typeof(int),typeof(bool)});
                var clear=AccessTools.DeclaredMethod(host.GetType("TWLK.TWLK_MuzzleAttachments",true),
                    "RemoveNativeDevice",new[]{typeof(Color32[]),typeof(string),typeof(string),typeof(string),typeof(int),typeof(int)});
                var front=AccessTools.DeclaredMethod(typeof(ConventionalGripFix.TWLK_ConventionalGripFix),
                    "TryStandingOffset",new[]{typeof(Thing),typeof(Rot4),typeof(float),typeof(Vector3).MakeByRefType()});
                if(part?.ReturnType!=typeof(bool)||clear?.ReturnType!=typeof(void)||front?.ReturnType!=typeof(bool))
                    throw new MissingMethodException("Sprite API mismatch");
                HarmonyMethod Hook(string name)=>new HarmonyMethod(typeof(Display),name);
                harmony.Patch(part,prefix:Hook(nameof(Start)),postfix:Hook(nameof(Finish)));
                harmony.Patch(clear,prefix:Hook(nameof(KeepPrepared)));
                harmony.Patch(front,postfix:Hook(nameof(South)));
                Log.Message("[TWLK.SpriteFit15] Active for "+Table.Count+" layouts");
            }
            catch(Exception e)
            {
                harmony.UnpatchAll(Owner);
                Log.Error("[TWLK.SpriteFit15] Registration failed "+e);
            }
        }

        static void Catalog()
        {
            Add("MilitiaPDW","TWLK_MilitiaPDW_Short",1024,1024,763,512);
            Add("MilitiaPDW","TWLK_MilitiaPDW_Standard",1024,1024,883,512);
            Add("MilitiaPDW","TWLK_MilitiaPDW_Long",1024,1024,1003,512);
            Add("MilitiaRifle","TWLK_MilitiaRifle_Standard",1024,1024,764,511);
            Add("MilitiaRifle","TWLK_MilitiaRifle_Short",1024,1024,690,511);
            Add("MilitiaRifle","TWLK_MilitiaRifle_Long",1024,1024,869,511);
            Add("TWLK_Field_Griffiths","TWLK_FieldFactory_Griffiths_Barrel",640,492,525,200);
            Add("TWLK_Field_Griffiths","TWLK_FieldBarrel_Griffiths_Short",640,492,472,200);
            Add("TWLK_Field_Griffiths","TWLK_FieldBarrel_Griffiths_Long",640,492,605,200);
            Add("TWLK_Field_Lebel","TWLK_FieldFactory_Lebel_Barrel",640,364,517,160);
            Add("TWLK_Field_Lebel","TWLK_FieldBarrel_Lebel_Short",640,364,407,160);
            Add("TWLK_Field_M1911Dark","TWLK_FieldBarrel_M1911Dark_Short",640,620,527,200);
            Add("TWLK_Field_Onyx","TWLK_FieldFactory_Onyx_Barrel",640,456,480,188);
            Add("TWLK_Field_Onyx","TWLK_FieldBarrel_Onyx_Short",640,456,419,188);
            Add("TWLK_Field_Onyx","TWLK_FieldBarrel_Onyx_Long",640,456,560,187);
            Add("TWLK_Field_RhinoRevolver","TWLK_FieldBarrel_RhinoRevolver_Long",640,492,557,229,202);
            Add("TWLK_Field_TopFedHeavyRifle","TWLK_FieldFactory_TopFedHeavyRifle_Barrel",1152,632,0,0,316);
            Add("VolunteerStandardRifle","TWLK_VolunteerStandardRifle_Standard",2064,1184,1666,480);
            Add("VolunteerStandardRifle","TWLK_VolunteerStandardRifle_Short",2064,1184,1599,480);
            Add("VolunteerStandardRifle","TWLK_VolunteerStandardRifle_Long",2064,1184,2074,490);
            Add("FreedomRookiePDW","TWLK_FreedomRookiePDW_Long",1844,1312,2006,484);
            Add("ExtremeAdvancedRifle","TWLK_ExtremeAdvancedRifle_Short",1924,1136,1214,433);
        }
        struct State
        {
            internal object Capture;
            internal IList List;
            internal int Count,Q;
            internal Placement Rule;
        }
        static bool TryRule(object c,out Placement p,out int q)
        {
            q=0;p=null;
            if(c==null || !(variant.GetValue(c) is string id) || !Table.TryGetValue(id,out p) ||
                (string)profile.GetValue(c)!=p.Profile)return false;
            var frame=skinFrame.GetValue(null);
            if(frame==null||!(bool)applied.GetValue(frame))return false;
            q=(int)density.GetValue(c);
            return q>=1 && q<=4 && (int)canvasW.GetValue(c)==p.Width*q && (int)canvasH.GetValue(c)==p.Height*q;
        }
        static bool KeepPrepared(string profile,string barrel,string muzzle)
        {
            // The cosmetic front already contains the transparent cut from its own raster.
            return string.IsNullOrEmpty(muzzle)||barrel==null||!Table.ContainsKey(barrel)||
                !TryRule(active.GetValue(null),out var p,out _) || p.Profile!=profile || p.X<=0;
        }
        static void Start(bool behind,out State __state)
        {
            __state=default;
            if(behind)return;
            var c=active.GetValue(null);
            if(!TryRule(c,out var p,out int q))return;
            var list=(IList)sprites.GetValue(c);
            __state=new State{Capture=c,List=list,Count=list.Count,Q=q,Rule=p};
        }

        static void Finish(State __state)
        {
            var s=__state;
            if(s.List==null || s.List.Count!=s.Count+1 || !ReferenceEquals(active.GetValue(null),s.Capture))return;
            object item=s.List[s.Count];
            Slot ch=(Slot)slot.GetValue(item);
            if((bool)rail.GetValue(item)|| (ch!=Slot.Muzzle && ch!=Slot.Sight))return;
            var p=s.Rule;
            if((ch==Slot.Sight?p.Top:p.X)<=0)return;
            var data=layer.GetValue(item);
            if(data==null)return;
            int w=(int)width.GetValue(data),h=(int)height.GetValue(data);
            var rgba=(Color32[])pixels.GetValue(data);
            if(w<=0||h<=0||rgba==null||(long)w*h>rgba.Length)return;
            var r=(Rect)bounds.GetValue(item);
            if(ch==Slot.Muzzle)
            {
                int x=0;
                for(;x<w;x++)
                {
                    int hits=0;
                    for(int y=0;y<h;y++)if(rgba[y*w+x].a>=128 && ++hits>=s.Q)break;
                    if(hits>=s.Q)break;
                }
                if(x>=w)return;
                r.x=(p.X+(int)shiftX.GetValue(item))*s.Q-x;
                r.y=Mathf.Round((p.Y+(int)shiftY.GetValue(item))*s.Q-r.height*.5f);
            }
            else
            {
                int bottom=0;
                while(bottom<h)
                {
                    int count=0;
                    for(int i=0;i<w;i++)if(rgba[bottom*w+i].a>=160)count++;
                    if(count>=2*s.Q)break;
                    bottom++;
                }
                if(bottom>=h)return;
                float y0=(p.Top+(int)shiftY.GetValue(item))*s.Q;
                for(int i=s.Count-1;i>=0;i--)
                {
                    object b=s.List[i];
                    if(!(bool)rail.GetValue(b)||(Slot)slot.GetValue(b)!=ch)continue;
                    var rect=(Rect)bounds.GetValue(b);
                    int dy=Mathf.RoundToInt((p.Top+(int)shiftY.GetValue(b))*s.Q-rect.yMax);
                    var st=stamp.GetValue(b);
                    stampY.SetValue(st,(int)stampY.GetValue(st)-dy);
                    stamp.SetValue(b,st);
                    rect.y+=dy;
                    bounds.SetValue(b,rect);
                    y0-=Mathf.Round(rect.height*.56f);
                    break;
                }
                r.y=y0-r.height+bottom;
            }
            bounds.SetValue(item,r);
        }

        static void South(Thing weapon,Rot4 facing,ref Vector3 offset,bool __result)
        {
            if(__result && facing==Rot4.South && weapon?.def?.defName=="TWLK_Reserved_Weapon_TopFedHeavyRifle")
            {
                offset.x-=.115f;
                offset.z-=.17f;
            }
        }
    }
}
