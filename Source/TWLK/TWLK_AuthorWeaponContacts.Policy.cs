using System;
namespace TWLK {
 internal static partial class TWLK_AuthorWeaponContacts {
  internal static bool Target9A47(string profile,string barrel)=>profile=="CombatMG"&&
   (barrel=="TWLK_MGAttachment_DefaultBarrel"||barrel=="TWLK_MGAttachment_ShortBarrel"||barrel=="TWLK_MGAttachment_LongBarrel");
  internal static bool Disabled9A47(string profile,TWLK_AdjustableAttachment slot,string barrel)=>
   Target9A47(profile,barrel)&&(slot==TWLK_AdjustableAttachment.Grip||
    barrel=="TWLK_MGAttachment_ShortBarrel"&&slot==TWLK_AdjustableAttachment.Laser);
  internal static bool DisabledAuthor(string profile,TWLK_AdjustableAttachment slot,string barrel)=>
   // The wooden foregrip or the trigger guard occupies the short front.
   slot==TWLK_AdjustableAttachment.Grip &&
   ((profile=="VolunteerRookiePDW" && barrel=="TWLK_VolunteerRookiePDW_Short") ||
    (profile=="MilitiaRifle" && barrel=="TWLK_MilitiaRifle_Short"));
  static bool Source9A47(string key)=>
   key.EndsWith("/Things/Item/Equipment/WeaponRanged/CombatMG/new-sights/mid1.png",StringComparison.OrdinalIgnoreCase)
   ||key.EndsWith("/Things/Item/Equipment/WeaponRanged/CombatMG/new-parts/laser1.png",StringComparison.OrdinalIgnoreCase)
   ||key.EndsWith("/Things/Item/Equipment/WeaponRanged/CombatMG/new-parts/laser1-side.png",StringComparison.OrdinalIgnoreCase)
   ||key.EndsWith("/Things/Item/Equipment/WeaponRanged/RailKnife20261016/CombatMG.png",StringComparison.OrdinalIgnoreCase);
  static bool Valid9A47Paint(TWLK_AttachmentDragPreview.Capture c,string id,PaintFrame frame,int q){
   if(!Target9A47(c.Profile,c.Barrel))return true;
   if(c.Height!=1024*q||frame.Mirror)return false;
   if(frame.Canonical)return Valid9A47CanonicalPaint(id,frame,q);
   float w,h;switch(id){
    case "TWLK_CommonSight_Medium_1":w=111.0f;h=52.0f;break;
    case "TWLK_CommonLaser_1":w=62.0f;h=26.0f;break;
    case "TWLK_CommonLaser_1_Side":w=62.0f;h=29.0f;break;
    case "TWLK_MLOKRailKnife":w=233.278107f;h=41.5535714f;break;
    default:return false;
   }
   return Math.Abs(frame.Width-w*q)<=.001f*q&&Math.Abs(frame.Height-h*q)<=.001f*q;
  }
 }
}
