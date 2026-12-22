using System;
namespace TWLK {
 internal static partial class TWLK_AuthorWeaponContacts {
  // Dimensions refer to the full painted PNG, not the layer bounds.
  static bool Valid9A47CanonicalPaint(string id,PaintFrame frame,int q){
   double w,h;switch(id){
    case "TWLK_CommonLaser_1_Side":w=61.924242424242422d;h=28.955012398157987d;break;
    case "TWLK_CommonLaser_1":w=61.924242424242422d;h=26.215643747115827d;break;
    case "TWLK_CommonSight_Medium_1":w=110.90909090909091d;h=51.880326704545453d;break;
    case "TWLK_MLOKRailKnife":w=233.33931026238719d;h=40.788805211882135d;break;
    default:return false;
   }
   return Math.Abs((double)frame.Width-w*q)<=.001d*q&&Math.Abs((double)frame.Height-h*q)<=.001d*q;
  }
 }
}
