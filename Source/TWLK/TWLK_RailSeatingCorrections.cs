using UnityEngine;

namespace TWLK
{
    // Authored corrections from the full platform/barrel rail review. These are
    // default mount translations, never edits to saved player offsets or art.
    internal static class TWLK_RailSeatingCorrections
    {
        internal static Vector2Int Shift(string profile,TWLK_AdjustableAttachment slot,string barrel,TWLK_RailChoice rail)
        {
            // Match the modular body's actual mounting surfaces. Native author
            // sights use the sites in TWLK_AuthorWeaponArt, add-on rails use these offsets.
            if(slot==TWLK_AdjustableAttachment.Grip)
            {
                if(profile=="ExtremeStandardRifle" && rail==TWLK_RailChoice.Native)
                    return barrel=="TWLK_ExtremeStandardRifle_Short" ? new Vector2Int(-85,-24) : new Vector2Int(0,-23);
                if(profile=="TWLK_Field_Onyx" && (rail==TWLK_RailChoice.Rail4 || rail==TWLK_RailChoice.Rail1))
                {
                    if(barrel=="TWLK_FieldBarrel_Onyx_Short")return new Vector2Int(-9,-26);
                    if(barrel=="TWLK_FieldBarrel_Onyx_Long")return new Vector2Int(-37,-23);
                    return new Vector2Int(-45,-21);
                }
                if(profile=="ExtremeRookieRifle" && (rail==TWLK_RailChoice.Rail4 || rail==TWLK_RailChoice.Rail1))
                    return new Vector2Int(barrel=="TWLK_ExtremeRookieRifle_Standard"?21:0,-8);
            }
            if(slot==TWLK_AdjustableAttachment.Sight && rail!=TWLK_RailChoice.Native)
            {
                if(profile=="ExtremeRookieRifle")return new Vector2Int(0,-43);
                if(profile=="A55")return new Vector2Int(0,-24);
            }
            if(TWLK_AuthorWeaponArt.Target(profile))return Vector2Int.zero;
            if(rail==TWLK_RailChoice.Native||rail==TWLK_RailChoice.Rail2)return Vector2Int.zero;
            bool shortBarrel=barrel!=null&&(barrel.EndsWith("_Short")||barrel.EndsWith("UltraShortBarrel"));
            bool longBarrel=barrel!=null&&barrel.EndsWith("_Long");
            bool cantilever=rail==TWLK_RailChoice.Rail5;
            if(slot==TWLK_AdjustableAttachment.Laser)
            {
                if(profile=="TWLK_Field_SG552Rifle"&&shortBarrel&&rail==TWLK_RailChoice.Rail1)return new Vector2Int(12,0);
                if(profile=="A55")return new Vector2Int(cantilever?-90:-60,0);
                if(profile=="BattleRifle")return shortBarrel?new Vector2Int(cantilever?-45:-25,3):cantilever?new Vector2Int(-30,-1):Vector2Int.zero;
                if(profile=="ExtremeAdvancedPDW"&&cantilever)return new Vector2Int(-70,-2);
                if(profile=="ExtremeRookiePDW")return new Vector2Int(cantilever?-80:-35,cantilever?2:3);
                if(profile=="ExtremeStandardRifle")return new Vector2Int(cantilever?-180:-45,cantilever?-1:1);
                if(profile=="FreedomRookiePDW")return new Vector2Int(cantilever?-75:-40,cantilever?-3:-4);
                if(profile=="FreedomRookieRifle")return new Vector2Int(cantilever?-125:-60,cantilever?5:6);
                if(profile=="FreedomStandardPDW")return new Vector2Int(cantilever?-165:-110,cantilever?4:5);
                if(profile=="FreedomStandardRifle")return new Vector2Int(cantilever?-110:-50,1);
                if(profile=="MilitiaRifle")return new Vector2Int(cantilever?-85:-30,cantilever?-10:-3);
                if(profile=="VolunteerStandardRifle"&&cantilever)return new Vector2Int(-55,2);
            }
            if(profile=="ExtremeAdvancedRifle"&&slot==TWLK_AdjustableAttachment.Sight)
                return new Vector2Int(19,rail==TWLK_RailChoice.Rail1?22:rail==TWLK_RailChoice.Rail5?70:13);
            if(profile=="BattleRifle"&&slot==TWLK_AdjustableAttachment.Grip&&shortBarrel)return new Vector2Int(-32,0);
            if(profile=="VolunteerAdvancedRifle"&&slot==TWLK_AdjustableAttachment.Laser)return new Vector2Int(rail==TWLK_RailChoice.Rail5?-155:-90,-6);
            if(profile=="VolunteerRookieRifle"&&slot==TWLK_AdjustableAttachment.Laser)return new Vector2Int(rail==TWLK_RailChoice.Rail5?-230:-160,-27);
            if(profile=="VolunteerStandardRifle"&&slot==TWLK_AdjustableAttachment.Sight)return new Vector2Int(48,-4);
            if(profile=="TWLK_Field_AntiqueRevolver"&&slot==TWLK_AdjustableAttachment.Sight)return new Vector2Int(0,7);
            if(profile=="TWLK_Field_Lebel")
            {
                if(slot==TWLK_AdjustableAttachment.Sight)return new Vector2Int(0,shortBarrel?3:5);
                if(slot==TWLK_AdjustableAttachment.Grip&&longBarrel)return new Vector2Int(0,-3);
            }
            if(profile=="TWLK_Field_MauserRifle"&&slot==TWLK_AdjustableAttachment.Sight)return new Vector2Int(0,shortBarrel?4:longBarrel?3:6);
            if((profile=="TWLK_Field_M1911Dark"||profile=="TWLK_Field_M1911Silver")&&slot==TWLK_AdjustableAttachment.Sight&&(shortBarrel||longBarrel))return new Vector2Int(0,3);
            return Vector2Int.zero;
        }
        internal static void Geometry(string profile,TWLK_AdjustableAttachment slot,TWLK_RailChoice rail,ref int x,ref int y,ref int width,ref int height)
        {
            if(TWLK_AuthorWeaponArt.Target(profile))return;
            float scale=SupportScale(profile,slot,rail);
            if(scale!=1f){int w=Mathf.RoundToInt(width*scale),h=Mathf.RoundToInt(height*scale);x+=(width-w)/2;y+=height-h;width=w;height=h;}
            // OICs2200 has a 200-unit native bridge, not a full-length receiver rail.
            // All optional upper supports use one proportional size standard here.
            if(profile!="ExtremeAdvancedRifle"||slot!=TWLK_AdjustableAttachment.Sight)return;
            if(rail==TWLK_RailChoice.Rail1){x=930;y=321;width=200;height=27;}
            else if(rail==TWLK_RailChoice.Rail4){x=930;y=334;width=200;height=14;}
            else if(rail==TWLK_RailChoice.Rail5){x=845;y=250;width=285;height=98;}
        }
        internal static float SupportScale(string profile,TWLK_AdjustableAttachment slot,TWLK_RailChoice rail)
        {
            if(TWLK_AuthorWeaponArt.Target(profile))return 1f;
            if(rail!=TWLK_RailChoice.Rail5||(slot!=TWLK_AdjustableAttachment.Sight&&slot!=TWLK_AdjustableAttachment.Laser))return 1f;
            switch(profile){case "MilitiaRifle":return .35f;case "VolunteerRookieRifle":return .5f;case "A55":case "ExtremeRookiePDW":case "ExtremeStandardRifle":case "FreedomAdvancedRifle":case "FreedomRookiePDW":case "FreedomRookieRifle":case "FreedomStandardPDW":case "FreedomStandardRifle":case "MilitiaRifle2":case "TWLK_Field_SG552Rifle":return .6f;default:return 1f;}
        }
    }
}
