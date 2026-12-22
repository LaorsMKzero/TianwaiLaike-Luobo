using System;
using System.Collections.Generic;
using UnityEngine;
using Part = TWLK.TWLK_MilitiaPDW.Part;
namespace TWLK
{
 internal static class TWLK_TacticalAttachments
 {
  // Versioned pair in the existing wire field preserves public method signatures
  // and old saves. Constituents keep independent validation/research/material cost.
  const string Prefix="@tactical-pair-v1:";
  static readonly Dictionary<string,Part> Cache=new Dictionary<string,Part>();
  internal static bool TryPair(string value,out string top,out string side)
  {
   top=side=null;if(value==null||!value.StartsWith(Prefix,StringComparison.Ordinal))return false;
   var p=value.Substring(Prefix.Length).Split('|');if(p.Length!=2||string.IsNullOrEmpty(p[0])||string.IsNullOrEmpty(p[1]))return false;
   top=TWLK_CommonAttachmentRemoval.CanonicalId(p[0]);side=TWLK_CommonAttachmentRemoval.CanonicalId(p[1]);return true;
  }
  internal static bool IsPair(string value)=>TryPair(value,out _,out _);
  internal static string Primary(string value)=>TryPair(value,out var top,out _)?top:value;
  internal static string Secondary(string value)=>TryPair(value,out _,out var side)?side:null;
  static string Join(string top,string side)=>top==null?side:side==null?top:Prefix+top+"|"+side;
  internal static string CombineForRender(string top,string side)=>Join(top,side);
  // The only two-Special exception is the authored rangefinder plus a side laser.
  // Parsing a wire token is deliberately separate from permission to install it.
  static bool CanPair(string top,string side)=>TWLK_CommonAttachmentRemoval.CanonicalId(top)=="TWLK_Field_Rangefinder_I"&&
   TWLK_CommonParts.IsLaser(side)&&TWLK_CommonParts.IsSideLaser(side);
  internal static string CleanPair(string profile,string barrel,string value)
  {
   if(!TryPair(value,out var top,out var side))return value;
   var choices=TWLK_WeaponAttachmentProfiles.OptionsFor(profile,TWLK_BattleRifleAttachmentSlot.Special,barrel);
   top=TWLK_CommonParts.IsLaser(top)&&Array.IndexOf(choices,top)>=0?top:null;
   side=TWLK_CommonParts.IsLaser(side)&&Array.IndexOf(choices,side)>=0?side:null;
   // Keep a supported constituent when an old pair is no longer legal.
   // Both supported but mutually exclusive: retain the first (upper) member.
   return top!=null&&side!=null&&!CanPair(top,side)?top:Join(top,side);
  }
  internal static bool PairSupported(string profile,string barrel,string value)
  {
   if(!TryPair(value,out var top,out var side)||!CanPair(top,side))return false;
   var choices=TWLK_WeaponAttachmentProfiles.OptionsFor(profile,TWLK_BattleRifleAttachmentSlot.Special,barrel);
   return Array.IndexOf(choices,top)>=0&&Array.IndexOf(choices,side)>=0;
  }
  internal static bool TryCombinedPart(string value,out Part result)
  {
   result=null;if(!TryPair(value,out var top,out var side)||!CanPair(top,side))return false;
   if(Cache.TryGetValue(value,out result))return true;
   if(!TWLK_CommonParts.TryGet(top,out var a)||!TWLK_CommonParts.TryGet(side,out var b))return false;
   result=new Part(a.Texture,a.Research,a.Near*b.Near,a.Mid*b.Mid,a.Far*b.Far,a.Range+b.Range,a.Cooldown*b.Cooldown,a.Warmup*b.Warmup,a.Penetration*b.Penetration,a.Speed*b.Speed);
   if(Cache.Count<64)Cache[value]=result;return true;
  }
  internal static void NormalizeLegacy(ref string special,ref string railKnife)
  {
   if(TryPair(special,out var top,out var side))special=Join(top,side);
   if(!TWLK_RailKnifeMounts.IsKnife(special))return;railKnife=special;special=null;
  }
  internal static void Clean(string profile,ref string special,ref string railKnife)
  {
   NormalizeLegacy(ref special,ref railKnife);
   special=TWLK_CommonParts.Valid(profile,TWLK_BattleRifleAttachmentSlot.Special,special);
   if(!TWLK_RailKnifeMounts.IsKnife(railKnife)||Array.IndexOf(TWLK_CommonParts.OptionsFor(profile,TWLK_BattleRifleAttachmentSlot.Special),railKnife)<0)railKnife=null;
   if(railKnife!=null&&(Secondary(special)!=null||TWLK_CommonParts.IsSideLaser(special)))railKnife=null;
  }
  internal static bool PairValid(string profile,string barrel,string special,string railKnife)
  {
   NormalizeLegacy(ref special,ref railKnife);var choices=TWLK_WeaponAttachmentProfiles.OptionsFor(profile,TWLK_BattleRifleAttachmentSlot.Special,barrel);
   bool valid=IsPair(special)?PairSupported(profile,barrel,special):special==null||(TWLK_CommonParts.IsLaser(special)&&Array.IndexOf(choices,special)>=0);
   return valid&&(railKnife==null||(TWLK_RailKnifeMounts.IsKnife(railKnife)&&Array.IndexOf(choices,railKnife)>=0))&&!(railKnife!=null&&(Secondary(special)!=null||TWLK_CommonParts.IsSideLaser(special)));
  }
  internal static string ForRail(string special,string railKnife,bool side)
  {
   NormalizeLegacy(ref special,ref railKnife);if(side&&railKnife!=null)return railKnife;
   if(TryPair(special,out var top,out var lateral))return side?lateral:top;
   return TWLK_CommonParts.IsLaser(special)&&TWLK_CommonParts.IsSideLaser(special)==side?special:null;
  }
  internal static void SelectForRail(ref string special,ref string railKnife,bool side,string selected)
  {
   NormalizeLegacy(ref special,ref railKnife);string top=ForRail(special,null,false),lateral=ForRail(special,null,true);
   if(TWLK_RailKnifeMounts.IsKnife(selected)){if(side){railKnife=selected;special=top;}return;}
   if(selected==null){if(side){railKnife=null;lateral=null;}else top=null;special=Join(top,lateral);return;}
   if(!TWLK_CommonParts.IsLaser(selected))return;string laser=TWLK_CommonParts.LaserForRail(selected,side);
   if(!TWLK_CommonParts.IsLaser(laser)||TWLK_CommonParts.IsSideLaser(laser)!=side)return;
   // The newly selected member wins an upper/side laser conflict.
   // A rangefinder keeps the independent side laser; an upper laser keeps the knife.
   if(side){lateral=laser;railKnife=null;if(!CanPair(top,lateral))top=null;}
   else{top=laser;if(!CanPair(top,lateral))lateral=null;}
   special=Join(top,lateral);
  }
  internal static void MigrateVisual(string before,string after,TWLK_AttachmentVisualAdjustment state)
  {
   if(state==null)return;
   if(!IsPair(before)&&IsPair(after)&&TWLK_CommonParts.IsSideLaser(before)){Copy(state,TWLK_AdjustableAttachment.Laser,TWLK_AdjustableAttachment.SideLaser);state.Reset(TWLK_AdjustableAttachment.Laser);}
   else if(IsPair(before)&&!IsPair(after)){if(TWLK_CommonParts.IsSideLaser(after))Copy(state,TWLK_AdjustableAttachment.SideLaser,TWLK_AdjustableAttachment.Laser);state.Reset(TWLK_AdjustableAttachment.SideLaser);}
  }
  static void Copy(TWLK_AttachmentVisualAdjustment state,TWLK_AdjustableAttachment from,TWLK_AdjustableAttachment to)
  {state.Set(to,state.X(from),state.Y(from));state.SetRail(to,state.Rail(from));state.SetRailOffset(to,state.RailX(from),state.RailY(from));}
  internal static void CompositeSecondary(Color32[] pixels,string profile,string barrel,string side,TWLK_AttachmentVisualAdjustment state,int width,int height)
  {
   if(side==null)return;var slot=TWLK_AdjustableAttachment.SideLaser;
   TWLK_RailCompositor.Composite(pixels,width,height,profile,slot,state.EffectiveRail(profile,slot,barrel,side),barrel,side,state.RailX(slot),state.RailY(slot));
   string file=TWLK_WeaponAttachmentProfiles.TextureFileName(profile,side);
   var source=file!=null&&file.StartsWith("@",StringComparison.Ordinal)?TWLK_ExtensionRegistry.Source(profile,file,barrel):TWLK_BattleRifleAttachmentGraphics.TextureFor(profile,file,profile=="Autocannon"?barrel:TWLK_CommonAttachmentPaintFrame.RenderBarrel(profile,barrel));
   int x=state.X(slot)+TWLK_ExtensionRegistry.MountShiftX(profile,TWLK_AdjustableAttachment.Laser,barrel,true),y=state.EffectiveY(profile,slot,barrel,side);
   x=TWLK_AttachmentResolution.Pixels(x);y=TWLK_AttachmentResolution.Pixels(y);
   if(!TWLK_AttachmentDragPreview.CapturePart(side,source,x,y))TWLK_AttachmentPixels.Composite(pixels,width,height,source,y,x,true);
  }
 }
}
