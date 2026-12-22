using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Verse;
using Slot = TWLK.TWLK_AdjustableAttachment;

namespace TWLK.SpriteOverlay08
{
    // Only transient 2-D sprites. Keep the source definitions and per-instance choices intact.
    [StaticConstructorOnStartup]
    internal static class SpriteOverlay
    {
        const string Standard = "TWLK_AutocannonAttachment_DefaultBarrel";
        const string Original = "laors.tianwailaike.sprite-polish";
        static readonly Type Preview = typeof(TWLK_AttachmentDragPreview);
        static readonly Type Capture = AccessTools.Inner(Preview, "Capture");
        static readonly Type Sprite = AccessTools.Inner(Preview, "Sprite");
        static readonly Type Source = Preview.Assembly.GetType("TWLK.TWLK_SourceImage", true);
        static readonly FieldInfo Active = AccessTools.Field(Preview, "Active");
        static readonly FieldInfo Profile = AccessTools.Field(Capture, "Profile");
        static readonly FieldInfo Variant = AccessTools.Field(Capture, "Barrel");
        static readonly FieldInfo Selection = AccessTools.Field(Capture, "Grip");
        static readonly FieldInfo Density = AccessTools.Field(Capture, "Resolution");
        static readonly FieldInfo Sprites = AccessTools.Field(Capture, "Sprites");
        static readonly FieldInfo Frame = AccessTools.Field(Sprite, "Bounds");
        static readonly FieldInfo OriginalX = AccessTools.Field(Sprite, "X");
        static readonly FieldInfo Channel = AccessTools.Field(Sprite, "Slot");
        static readonly FieldInfo Stamp = AccessTools.Field(Sprite, "Stamp");
        static readonly FieldInfo StampX = AccessTools.Field(Stamp.FieldType, "Left");
        static readonly FieldInfo StampFlag = AccessTools.Field(Sprite, "IsRail");
        static readonly FieldInfo SourceLayer = AccessTools.Field(Source, "Layer");
        static readonly FieldInfo Q = AccessTools.Field(Source, "PixelResolution");
        static readonly FieldInfo Native = AccessTools.Field(Source, "NativeResolution");
        static readonly FieldInfo Pixels = AccessTools.Field(SourceLayer.FieldType, "Pixels");
        static readonly FieldInfo LayerW = AccessTools.Field(SourceLayer.FieldType, "Width");
        static readonly FieldInfo LayerH = AccessTools.Field(SourceLayer.FieldType, "Height");
        static readonly MethodInfo Copy = AccessTools.Method(typeof(object), "MemberwiseClone");
        static readonly MethodInfo Resize = AccessTools.Method(Preview.Assembly.GetType("TWLK.TWLK_AttachmentResolution",true),"Resize");
        static readonly ConditionalWeakTable<object, object> Alternate = new ConditionalWeakTable<object, object>();
        static readonly ConditionalWeakTable<object, Translations> Transforms = new ConditionalWeakTable<object, Translations>();
        sealed class Translations { internal int first, second; }
        static HarmonyMethod After(string method) =>
            new HarmonyMethod(typeof(SpriteOverlay), method){ after = new[]{Original} };

        static SpriteOverlay()
        {
            var h = new Harmony("laors.tianwailaike.sprite-display08");
            var registry = Preview.Assembly.GetType("TWLK.TWLK_ExtensionRegistry", true);
            var before = new HarmonyMethod(typeof(SpriteOverlay), nameof(CountBefore)) { priority = Priority.First };
            h.Patch(AccessTools.Method(Preview,"CaptureRail"), prefix:before, postfix:After(nameof(MoveBackdrop)));
            h.Patch(AccessTools.Method(Preview,"CapturePart"), prefix:before, postfix:After(nameof(MoveForeground)));
            h.Patch(AccessTools.Method(registry,"Source"), postfix:After(nameof(SelectImage)));
            Log.Message("[TWLK] Sprite display 08 ready");
        }

        // The old overlay may suppress drawing. Only process new sprites and never a previous item.
        static void CountBefore(out int __state)
        {
            var c = Active.GetValue(null);
            __state = c != null && Target(c) ? ((IList)Sprites.GetValue(c)).Count : -1;
        }
        static bool Target(object c)
        {
            var key = (string)Variant.GetValue(c);
            if ((string)Profile.GetValue(c) == "Autocannon")
                return key == Standard && !string.IsNullOrEmpty((string)Selection.GetValue(c));
            return (string)Profile.GetValue(c) == "FreedomAdvancedPDW" &&
                (key=="TWLK_FreedomAdvancedPDW_Standard" || key=="TWLK_UniqueBarrel_TXII_Compact" || key=="TWLK_UniqueBarrel_TXII_Cooled");
        }
        static object NewSprite(object c, int index, bool backdrop)
        {
            var list = (IList)Sprites.GetValue(c);
            if (list.Count != index+1) return null;
            var s = list[index];
            return (bool)StampFlag.GetValue(s) == backdrop ? s : null;
        }
        static int Group(object c, object item)
        {
            var slot = (Slot)Channel.GetValue(item);
            if ((string)Variant.GetValue(c)==Standard) return slot==Slot.Grip ? 1 : 0;
            if (slot==Slot.Knife) return 1;
            if (slot==Slot.SideLaser) return 2;
            return 0;
        }
        static void MoveBackdrop(int __state, string special)
        {
            if (__state < 0) return;
            var c = Active.GetValue(null);
            if (c==null) return;
            var s = NewSprite(c,__state,true);
            if (s==null) return;
            int group = Group(c,s);
            if (group==0 && (Slot)Channel.GetValue(s)==Slot.Laser && special!=null &&
                special.EndsWith("_Side",StringComparison.Ordinal) && (string)Variant.GetValue(c)!=Standard) group=2;
            if (group==0) return;
            int q = (int)Density.GetValue(c);
            var r = (Rect)Frame.GetValue(s);
            bool alt = (string)Variant.GetValue(c)==Standard;
            if (q<1 || q>4 || Mathf.Abs(r.width - q*(alt?73:238))>.5f) return;
            int x = ((alt ? 421 : 915) + (int)OriginalX.GetValue(s))*q;
            int dx = x - Mathf.RoundToInt(r.x);
            var record = Transforms.GetValue(c,_=>new Translations());
            if (group==1) record.first=dx; else record.second=dx;
            r.x += dx;
            Frame.SetValue(s,r);
            object stamp = Stamp.GetValue(s);
            StampX.SetValue(stamp,(int)StampX.GetValue(stamp)+dx);
            Stamp.SetValue(s,stamp);
        }
        static void MoveForeground(int __state, string id, bool behind)
        {
            if (__state < 0 || behind) return;
            var c=Active.GetValue(null);
            if (c==null || !Transforms.TryGetValue(c,out var record)) return;
            var s=NewSprite(c,__state,false);
            if (s==null) return;
            int group=Group(c,s);
            if (group==0 && (Slot)Channel.GetValue(s)==Slot.Laser && id!=null && id.EndsWith("_Side",StringComparison.Ordinal)) group=2;
            if (group==0) return;
            var r=(Rect)Frame.GetValue(s);
            r.x += group==1 ? record.first : record.second;
            Frame.SetValue(s,r);
        }

        static void SelectImage(string profile,string token,string barrel,ref object __result)
        {
            if (__result==null || profile!="Autocannon" || barrel!=Standard || token!="@attachment:"+Standard) return;
            var c=Active.GetValue(null);
            if (c==null || (string)Variant.GetValue(c)!=Standard || !Target(c)) return;
            __result=Alternate.GetValue(__result, CleanImage);
        }
        // Work in the original sampling grid. Never write through a shared cached layer.
        static object CleanImage(object src)
        {
            int q=(int)Q.GetValue(src);
            if (q<1 || q>4) return src;
            var logical=q==1?src:Native.GetValue(src);
            if (logical==null || (int)Q.GetValue(logical)!=1) return src;
            var layer=SourceLayer.GetValue(logical);
            if (layer==null || (int)LayerW.GetValue(layer)!=973 || (int)LayerH.GetValue(layer)!=137) return src;
            var original=(Color32[])Pixels.GetValue(layer);
            if (original==null || original.Length!=973*137) return src;
            // This correction only belongs to the current 990 x 412 drawing.
            int At(int x,int y)=>(199-y)*973+(x-9);
            if (original[At(489,126)].a<160 || original[At(548,137)].a<160 ||
                original[At(477,130)].a>20 || original[At(473,121)].a<180) return src;
            var clean=(Color32[])original.Clone();
            for(int y=117;y<123;y++) Array.Copy(original,At(454,y),clean,At(481,y),25);
            for(int y=123;y<175;y++) Array.Clear(clean,At(480,y),177);
            var adjusted=Copy.Invoke(layer,null);
            Pixels.SetValue(adjusted,clean);
            var image=Copy.Invoke(logical,null);
            SourceLayer.SetValue(image,adjusted);
            Native.SetValue(image,null);
            if (q==1) return image;
            var sampled=Resize.Invoke(null,new object[]{image,(float)q});
            Native.SetValue(sampled,image);
            return sampled;
        }
    }
}
