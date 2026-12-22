using System;
using UnityEngine;
using System.Collections.Generic;
namespace TWLK { public sealed partial class TWLK_AttachmentDragPreview {
        internal long WorkbenchBytes()
        {
            long pixels=(Body==null?0:(long)Body.width*Body.height)+(Foreground==null?0:(long)Foreground.width*Foreground.height);
            foreach(var sprite in sprites)if(sprite.Texture!=null)pixels+=(long)sprite.Texture.width*sprite.Texture.height;
            return pixels*12; // readable source CPU/GPU plus the structure GPU texture
        }
        internal void DrawWorkbenchLayers(Rect image, TWLK_AttachmentVisualAdjustment state, Func<Texture2D, Texture2D> mapped)
        {
            for(int pass=0;pass<2;pass++)
            for (int i = 0; i < sprites.Count; i++)
            {
                Sprite sprite = sprites[i];
                if (sprite.IsRail==(pass==0) && (!sprite.Behind||sprite.RenderOverRails) && sprite.Texture != null)
                {
                    Rect pixels = sprite.At(state);
                    float left = Mathf.Max(0f, pixels.xMin), top = Mathf.Max(0f, pixels.yMin);
                    float right = Mathf.Min(Width, pixels.xMax), bottom = Mathf.Min(Height, pixels.yMax);
                    if (right > left && bottom > top)
                    {
                        Rect screen = new Rect(image.x + left * image.width / Width,
                            image.y + top * image.height / Height,
                            (right - left) * image.width / Width, (bottom - top) * image.height / Height);
                        Rect uv = new Rect((left - pixels.x) / pixels.width, 1f - (bottom - pixels.y) / pixels.height,
                            (right - left) / pixels.width, (bottom - top) / pixels.height);
                        GUI.DrawTextureWithTexCoords(screen, mapped(sprite.Texture), uv, true);
                    }
                }
                if (pass==1 && i + 1 == foregroundAfter && Foreground != null) GUI.DrawTexture(image, mapped(Foreground));
            }
        }

        readonly Dictionary<string,Vector2> workbenchFixedAnchors=new Dictionary<string,Vector2>();
        readonly Dictionary<TWLK_AdjustableAttachment,Vector2> workbenchPartAnchors=new Dictionary<TWLK_AdjustableAttachment,Vector2>();
        internal bool TryWorkbenchAnchor(string id,bool fixedPart,TWLK_AdjustableAttachment slot,
            TWLK_AttachmentVisualAdjustment state,out Vector2 point)
        {
            point=Vector2.zero;
            if(string.IsNullOrEmpty(id))
            {
                if(slot!=TWLK_AdjustableAttachment.Muzzle||!hasWorkbenchMuzzle)return false;
                point=workbenchMuzzle;return point.x>=0&&point.y>=0&&point.x<Width&&point.y<Height;
            }
            if(fixedPart)return workbenchFixedAnchors.TryGetValue(id,out point)&&point.x>=0&&point.y>=0&&point.x<Width&&point.y<Height;
            if(!workbenchPartAnchors.TryGetValue(slot,out var local))return false;
            foreach(var sprite in sprites)if(!sprite.IsRail&&sprite.Slot==slot)
            {
                Rect bounds=sprite.At(state);point=bounds.position+new Vector2(local.x*bounds.width,local.y*bounds.height);
                return point.x>=0&&point.y>=0&&point.x<Width&&point.y<Height;
            }
            return false;
        }
        static Vector2 WorkbenchOpaquePoint(TWLK_AttachmentPixels.Layer layer)
        {
            int w=layer.Width,h=layer.Height,cx=w/2,cy=h/2;
            if(layer.Pixels[cy*w+cx].a>16)return new Vector2(cx+.5f,h-cy-.5f);
            int chosen=-1;float best=float.MaxValue;
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            {
                if(layer.Pixels[y*w+x].a<=16)continue;
                float dx=x+.5f-w*.5f,dy=y+.5f-h*.5f,d=dx*dx+dy*dy;
                if(d<best){best=d;chosen=y*w+x;}
            }
            return chosen<0?new Vector2(-1,-1):new Vector2(chosen%w+.5f,h-chosen/w-.5f);
        }
        static bool WorkbenchVisibleAnchor(Texture2D body,Sprite sprite,int padding,int density,bool rear,out Vector2 point)
        {
            point=Vector2.zero;var layer=sprite.Layer;
            int originX=Mathf.RoundToInt(sprite.Bounds.x)+padding,originY=body.height-Mathf.RoundToInt(sprite.Bounds.y)-layer.Height;
            int left=Mathf.Max(0,originX),bottom=Mathf.Max(0,originY),right=Mathf.Min(body.width,originX+layer.Width),top=Mathf.Min(body.height,originY+layer.Height);
            if(right<=left||top<=bottom)return false;
            var visible=body.GetPixels(left,bottom,right-left,top-bottom);float best=float.MaxValue;bool found=false;
            int visibleLeft=right,visibleRight=left,visibleBottom=top,visibleTop=bottom;
            for(int pass=0;pass<2;pass++)
            {
                for(int y=bottom;y<top;y++)for(int x=left;x<right;x++)
                {
                    int sx=x-originX,sy=y-originY;Color32 source=layer.Pixels[sy*layer.Width+sx];
                    if(source.a<200)continue;Color32 actual=visible[(y-bottom)*(right-left)+x-left];
                    if(actual.a<200||Math.Abs(source.r-actual.r)>2||Math.Abs(source.g-actual.g)>2||Math.Abs(source.b-actual.b)>2)continue;
                    if(pass==0){visibleLeft=Math.Min(visibleLeft,x);visibleRight=Math.Max(visibleRight,x);visibleBottom=Math.Min(visibleBottom,y);visibleTop=Math.Max(visibleTop,y);found=true;continue;}
                    float targetX=rear?visibleLeft+Mathf.Min(12f*density,(visibleRight-visibleLeft)*.06f):(visibleLeft+visibleRight)*.5f;
                    float dx=x-targetX,dy=y-(visibleBottom+visibleTop)*.5f,d=dx*dx+dy*dy;
                    if(d<best){best=d;point=new Vector2((x+.5f)/density,(body.height-y-.5f)/density);}
                }
                if(!found)return false;
            }
            return found;
        }
        Vector2 workbenchMuzzle;bool hasWorkbenchMuzzle;
        static bool WorkbenchNativeMuzzle(string profile,string barrel,out Vector2 point)
        {
            // Use the authored native endpoints used by the firing geometry,
            // without applying offsets belonging to a removed muzzle device.
            if(TWLK_MuzzleAttachments.TryPoint(profile,barrel,null,out point))return true;
            var extension=TWLK_ExtensionRegistry.WeaponProfile(profile);
            if(extension!=null)
            {
                if(extension.muzzleX<0||extension.muzzleY<0)return false;
                point=new Vector2(extension.muzzleX/extension.canvasWidth*1024f,extension.muzzleY/extension.canvasHeight*1024f);return true;
            }
            switch(profile)
            {
                case "Autocannon":
                    point=barrel==TWLK_AutocannonAttachmentUtility.ShortBarrelDefName?new Vector2(814,529):
                        barrel==TWLK_AutocannonAttachmentUtility.LongBarrelDefName?new Vector2(980,529):
                        barrel==TWLK_AutocannonAttachmentUtility.RapidFireBarrelDefName?new Vector2(913,530):new Vector2(899,529);return true;
                case TWLK_WeaponAttachmentProfiles.BattleRifle:
                    point=barrel==TWLK_BattleRifleAttachmentUtility.UltraShortBarrelDefName?new Vector2(766,585):
                        barrel==TWLK_BattleRifleAttachmentUtility.LongBarrelDefName?new Vector2(938,583):
                        barrel==TWLK_BattleRifleAttachmentUtility.SuppressorBarrelDefName?new Vector2(924,585):new Vector2(816,583);return true;
                case TWLK_WeaponAttachmentProfiles.A55:point=new Vector2(998,523);return true;
                case TWLK_WeaponAttachmentProfiles.AK55:point=new Vector2(1018,583);return true;
                case TWLK_WeaponAttachmentProfiles.CombatMG:
                    point=barrel==TWLK_WeaponAttachmentProfiles.MG_ShortBarrel?new Vector2(852,517):
                        barrel==TWLK_WeaponAttachmentProfiles.MG_LongBarrel?new Vector2(973,516):
                        barrel==TWLK_WeaponAttachmentProfiles.MG_Suppressor?new Vector2(915,520):new Vector2(917,514);return true;
                case TWLK_WeaponAttachmentProfiles.ExtremeRookiePDW:
                case TWLK_WeaponAttachmentProfiles.ExtremeRookieRifle:
                    return TWLK_ExtremeRookieAttachments.TryCanvasPoint(profile,barrel,false,out point);
                case TWLK_MilitiaPDW.Profile:
                    point=new Vector2(150f+(1564f+(TWLK_MilitiaPDW.TryGet(barrel,out var part)?part.MuzzlePixels:0f))*.48f,510.48f);return true;
                default:
                    return TWLK_ExtremeServiceAttachments.TryCanvasPoint(profile,barrel,false,out point)
                        ||TWLK_FreedomAttachments.TryCanvasPoint(profile,barrel,false,out point)
                        ||TWLK_VolunteerAttachments.TryCanvasPoint(profile,barrel,false,out point)
                        ||TWLK_MilitiaRifles.TryCanvasPoint(profile,barrel,false,out point);
            }
        }
}}
