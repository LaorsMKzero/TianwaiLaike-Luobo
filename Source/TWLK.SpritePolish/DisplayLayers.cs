using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;
using Slot = TWLK.TWLK_AdjustableAttachment;
using Style = TWLK.TWLK_RailChoice;

namespace TWLK.SpritePolish
{
    // Alter transient 2D sprites only. Bounds are top-left and scaled by the capture density.
    [StaticConstructorOnStartup]
    internal static class DisplayLayers
    {
        static readonly Type Preview = typeof(TWLK_AttachmentDragPreview);
        static readonly Type Capture = AccessTools.Inner(Preview, "Capture");
        static readonly Type Sprite = AccessTools.Inner(Preview, "Sprite");
        static readonly FieldInfo Active = AccessTools.Field(Preview,"Active");
        static readonly FieldInfo Profile = AccessTools.Field(Capture,"Profile");
        static readonly FieldInfo Variant = AccessTools.Field(Capture,"Barrel");
        static readonly FieldInfo State = AccessTools.Field(Capture,"State");
        static readonly FieldInfo Density = AccessTools.Field(Capture,"Resolution");
        static readonly FieldInfo Sprites = AccessTools.Field(Capture,"Sprites");
        static readonly FieldInfo Bounds = AccessTools.Field(Sprite,"Bounds");
        static readonly FieldInfo IsSupport = AccessTools.Field(Sprite,"IsRail");
        static readonly FieldInfo Channel = AccessTools.Field(Sprite,"Slot");
        static readonly FieldInfo Layer = AccessTools.Field(Sprite,"Layer");
        static readonly FieldInfo Pixels = AccessTools.Field(Layer.FieldType,"Pixels");
        static readonly FieldInfo W = AccessTools.Field(Layer.FieldType,"Width");
        static readonly FieldInfo H = AccessTools.Field(Layer.FieldType,"Height");
        static readonly MethodInfo Copy = AccessTools.Method(typeof(object),"MemberwiseClone");
        const string A = "MilitiaRifle2", T = "FreedomAdvancedPDW", M = "CombatMG";
        const string Regular = "TWLK_MGAttachment_DefaultBarrel", Compact = "TWLK_MGAttachment_ShortBarrel",
                     Tall = "TWLK_MGAttachment_LongBarrel";

        static DisplayLayers()
        {
            var harmony = new Harmony("laors.tianwailaike.sprite-polish");
            var registry = Preview.Assembly.GetType("TWLK.TWLK_ExtensionRegistry",true);

            harmony.Patch(AccessTools.Method(registry,"Source"),prefix:Hook(nameof(UseOriginal)));
            harmony.Patch(AccessTools.Method(Preview,"CaptureRail"),prefix:Hook(nameof(Support)));
            harmony.Patch(AccessTools.Method(Preview,"CapturePart"),postfix:Hook(nameof(Adjust)));

            var png=Preview.Assembly.GetType("TWLK.TWLK_PngSource",true);
            harmony.Patch(AccessTools.Method(png,"TryLoad"),postfix:Hook(nameof(PaperDetail)));
            Log.Message("[TWLK] SpritePolish loaded");
        }

        // Restore the missing dark band at decode time, before the normal
        // outline pass. The underlying PNG and other paths are unchanged.
        static void PaperDetail(string path,int width,int height, Color32[] pixels, bool __result)
        {
            if(!__result || width!=1013 || height!=1013 || pixels==null || pixels.Length!=width*height ||
                !path.Replace('\\','/').EndsWith("/AuthorArtExpansion20261212/CombatMG/TWLK_MGAttachment_ShortBarrel-iron.png",StringComparison.OrdinalIgnoreCase)) return;
            int baseRow = height-1-482;
            // Skip a future drawing if it already has ink in this space.
            for(int x=488;x<547;x++)
                if(pixels[(baseRow+4)*width+x].a>32 || pixels[(baseRow-6)*width+x].a<224)return;
            for(int x=487;x<548;x++)
            {
                int u=x-487;
                int crest=(u%10<8 && u<58) ? 7:4;
                for(int dy=-7;dy<=crest;dy++)
                {
                    int ix=(baseRow+dy)*width+x;
                    byte grey= (byte)(dy>=2 || u==0 || u>=59 || dy==-7 ? 15 :
                        dy>=-1 ? (u%10<8 && u<58 ? 70 : 17) :
                        dy==-2 ? 23 : dy==-3 ? 64 : 43);
                    if(dy>2 && pixels[ix].a>192) continue;
                    pixels[ix]=new Color32(grey,grey,(byte)(grey+2),255);
                }
            }
        }
        static HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(DisplayLayers),name);
        static bool IsM(string key) => key==Regular || key==Compact || key==Tall;
        static bool IsA(string key) => key=="TWLK_MilitiaRifle2_Standard" || key=="TWLK_MilitiaRifle2_Short" || key=="TWLK_MilitiaRifle2_Long";
        static bool IsT(string key) => key=="TWLK_FreedomAdvancedPDW_Standard" || key=="TWLK_UniqueBarrel_TXII_Compact" || key=="TWLK_UniqueBarrel_TXII_Cooled";

        static void UseOriginal(string profile,string token,string barrel,ref bool withoutIron)
        {
            if (profile==M && withoutIron && IsM(barrel) && token=="@attachment:"+barrel)
                withoutIron=false;
        }
        static int SideShift(string key)
        {
            switch(key)
            {
                case "TWLK_UniqueBarrel_TXII_Cooled": return 510;
                case "TWLK_FreedomAdvancedPDW_Standard": return 321;
                case "TWLK_UniqueBarrel_TXII_Compact": return 98;
                default: return 0;
            }
        }
        static bool Support(string profile, string barrel, Slot slot, Style rail, ref int right, ref int down, ref bool __result)
        {
            if (Active.GetValue(null)==null) return true;
            if (profile==M && IsM(barrel))
            {
                // The supplied artwork already includes the grey stripe. Do not duplicate it.
                if (rail==Style.Rail2 && (slot==Slot.Knife || slot==Slot.SideLaser || slot==Slot.Laser))
                {
                    __result=true;
                    return false;
                }
                if (slot==Slot.Sight) down-=2;
            }
            if(profile==T && IsT(barrel) && rail==Style.Rail2)
                right-=SideShift(barrel);
            return true;
        }
        static void Adjust(string id, bool behind, bool __result)
        {
            if (!__result || behind || string.IsNullOrEmpty(id)) return;
            object c=Active.GetValue(null);
            if (c==null) return;
            string p=(string)Profile.GetValue(c), key=(string)Variant.GetValue(c);
            if (!(p==A && IsA(key) || p==T && IsT(key) || p==M && IsM(key))) return;
            var list=(IList)Sprites.GetValue(c);
            if (list.Count==0) return;
            var item=list[list.Count-1];
            if ((bool)IsSupport.GetValue(item)) return;
            var slot=(Slot)Channel.GetValue(item);
            var state=(TWLK_AttachmentVisualAdjustment)State.GetValue(c);
            int q=(int)Density.GetValue(c);
            if (state==null || q<1) return;
            var r=(Rect)Bounds.GetValue(item);
            if (p==T)
            {
                if (slot==Slot.Knife || slot==Slot.SideLaser || slot==Slot.Laser && id.EndsWith("_Side",StringComparison.Ordinal))
                    r.x-=SideShift(key)*q;
                else return;
            }
            else if (p==M)
            {
                if (slot==Slot.Sight)
                {
                    var support=FindSupport(list,slot);
                    if (support==null) return;
                    var top=(Rect)Bounds.GetValue(support);
                    CenterOnInk(item,ref r,top,state,slot,q);
                }
                else if(slot==Slot.Knife || slot==Slot.SideLaser || slot==Slot.Laser && id.EndsWith("_Side",StringComparison.Ordinal))
                {
                    float cx=key==Compact?486:key==Regular?556:590;
                    float cy=key==Compact?530:531;
                    r.x=Mathf.Round((cx+state.X(slot))*q-r.width*(slot==Slot.Knife?.13f:.50f));
                    r.y=Mathf.Round((cy+state.Y(slot))*q-r.height*.50f);
                }
                else return;
            }
            else if(slot==Slot.Grip && (id=="TWLK_CommonGrip_2" || id=="TWLK_CommonGrip_5"))
            {
                object support=FindSupport(list,slot);
                if(support==null)return;
                var bottom=(Rect)Bounds.GetValue(support);
                int offset=state.Y(slot)-state.RailY(slot);
                r.y=Mathf.Round(bottom.y+bottom.height*.55f+offset*q)-FirstVisibleRow(item)-q;
            }
            else if(slot==Slot.Sight && id=="TWLK_CommonSight_Medium_5")
            {
                InkGap(item);
                return;
            }
            else if(slot==Slot.Muzzle && id=="TWLK_Muzzle_Suppressor_2")
            {
                CleanRow(item,q);
                return;
            }
            else return;
            Bounds.SetValue(item,r);
        }

        static object FindSupport(IList list,Slot slot)
        {
            for(int i=list.Count-1;i>=0;i--)
                if ((bool)IsSupport.GetValue(list[i]) && (Slot)Channel.GetValue(list[i])==slot)
                    return list[i];
            return null;
        }

        static int FirstVisibleRow(object sprite)
        {
            var layer=Layer.GetValue(sprite);
            var data=(Color32[])Pixels.GetValue(layer);
            int w=(int)W.GetValue(layer),h=(int)H.GetValue(layer);
            for(int row=h-1;row>=0;row--)
                for(int x=0;x<w;x++) if(data[row*w+x].a>=192) return h-1-row;
            return 0;
        }

        static void CenterOnInk(object sprite, ref Rect r, Rect strip, TWLK_AttachmentVisualAdjustment state, Slot slot, int q)
        {
            var layer=Layer.GetValue(sprite);
            var data=(Color32[])Pixels.GetValue(layer);
            int w=(int)W.GetValue(layer),h=(int)H.GetValue(layer);
            int yMin=h,xMin=w,xMax=-1;
            for(int y=0;y<Math.Min(h,5*q);y++)
            {
                for(int x=0;x<w;x++)
                    if(data[y*w+x].a>=160)
                    {
                        yMin=Math.Min(yMin,y); xMin=Math.Min(xMin,x); xMax=Math.Max(xMax,x);
                    }
                if(y>=yMin+2*q)break;
            }
            if(xMax<xMin)return;
            r.x=Mathf.Round(strip.center.x-(xMin+xMax+1)*.5f+(state.X(slot)-state.RailX(slot))*q);
            r.y=Mathf.Round(strip.y+strip.height*.4f-(h-yMin)+(state.Y(slot)-state.RailY(slot))*q);
        }

        // The long straight edge contains isolated near-threshold pixels.
        // Normalize fringe coverage on a copy, leaving shared source pixels untouched.
        static void CleanRow(object sprite,int q)
        {
            var layer=Layer.GetValue(sprite);
            var data=(Color32[])Pixels.GetValue(layer);
            int w=(int)W.GetValue(layer),h=(int)H.GetValue(layer);
            if (w<32 || h<10)return;
            Color32[] clean=null;
            for(int y=h-1;y>h*3/4;y--)
            for(int x=w*42/100;x<w*95/100;x++)
            {
                int i=y*w+x;
                if(data[i].a<70 || data[i].a>190 || data[i-w].a<220 || y==h-1 || data[i+w].a>16)continue;
                int lo=Math.Max(0,x-8*q),hi=Math.Min(w-1,x+8*q),above=0,below=0;
                for(int j=lo;j<=hi;j++)
                {
                    int value=data[y*w+j].a;
                    if(value>=128)above++;else below++;
                }
                if ((data[i].a>=128 && below>above)||(data[i].a<128 && above>below))
                {
                    if(clean==null)clean=(Color32[])data.Clone();
                    clean[i].a=(byte)(above>below?132:123);
                }
            }
            if(clean==null)return;
            var clone=Copy.Invoke(layer,null);
            Pixels.SetValue(clone,clean);
            Layer.SetValue(sprite,clone);
        }
        // Retain open spaces underneath the artwork. Only extend black ink
        // into the transparent fringe of the isolated overhang.
        static void InkGap(object item)
        {
            object layer=Layer.GetValue(item);
            int w=(int)W.GetValue(layer),h=(int)H.GetValue(layer);
            if(w<40 || h<12)return;
            var src=(Color32[])Pixels.GetValue(layer);
            var dst=(Color32[])src.Clone();
            int first=(int)(w*.55f), end=(int)(w*.96f);
            int depth=Math.Max(1,Mathf.RoundToInt(h*.06f));
            for(int x=first;x<end;x++)
            {
                int y=0;
                while(y<h/3 && src[y*w+x].a<128)y++;
                if(y>=h/3 || y<depth)continue;
                // Ignore an isolated fringe notch along a horizontal run. Preserve corners.
                if(x>first && x+1<end && y>depth && src[(y-1)*w+x-1].a>=128 && src[(y-1)*w+x+1].a>=128)
                    --y;
                for(int j=y;j>=y-depth;j--)
                {
                    int ix=j*w+x;
                    var c=src[ix];
                    float a=c.a/255f;
                    dst[ix]=new Color32((byte)(c.r*a),(byte)(c.g*a),(byte)(c.b*a),255);
                }
            }
            object clone=Copy.Invoke(layer,null);
            Pixels.SetValue(clone,dst);
            Layer.SetValue(item,clone);
        }
    }
}
