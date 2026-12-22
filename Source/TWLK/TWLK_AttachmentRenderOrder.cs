using System;
using System.Collections.Generic;
using UnityEngine;

namespace TWLK
{
    // Collect only movable layers during ordinary CPU composition. The body and
    // sockets keep their authored order; all support rails precede accessories.
    internal sealed class TWLK_AttachmentRenderOrder : IDisposable
    {
        readonly TWLK_AttachmentDragPreview.Capture capture;
        bool completed;
        TWLK_AttachmentRenderOrder(TWLK_AttachmentDragPreview.Capture capture)
        { this.capture=capture;TWLK_AttachmentDragPreview.Active=capture; }
        internal static TWLK_AttachmentRenderOrder Begin(string profile,string barrel,string sight,string grip,
            string special,string muzzle,TWLK_AttachmentVisualAdjustment state)
        {
            if(TWLK_AttachmentDragPreview.Active!=null)return null;
            return new TWLK_AttachmentRenderOrder(new TWLK_AttachmentDragPreview.Capture{
                Profile=profile,Barrel=barrel,Sight=sight,Grip=grip,
                Special=TWLK_TacticalAttachments.Primary(special),SideLaser=TWLK_TacticalAttachments.Secondary(special),
                Muzzle=muzzle,State=state,Selected=(TWLK_AdjustableAttachment)(-1),CpuOnly=true});
        }
        internal static bool Visible(Color32 source,Color32 body)=>source.a>=192&&body.a>=192&&
            Math.Abs(source.r-body.r)<=2&&Math.Abs(source.g-body.g)<=2&&Math.Abs(source.b-body.b)<=2;
        static Color32 Over(Color32 s,Color32 d)
        {
            if(s.a==255||d.a==0)return s;if(s.a==0)return d;
            float a=s.a/255f,b=(1f-a)*d.a/255f,total=a+b;
            return new Color32((byte)Mathf.RoundToInt((s.r*a+d.r*b)/total),
                (byte)Mathf.RoundToInt((s.g*a+d.g*b)/total),(byte)Mathf.RoundToInt((s.b*a+d.b*b)/total),(byte)Mathf.RoundToInt(total*255));
        }
        internal void Flush(Color32[] pixels,int width,int height)
        {
            int pad=(width-capture.CoreWidth)/2;
            Dictionary<int,Color32> visibleBehind=null;
            bool hasRails=capture.Sprites.Exists(s=>s.IsRail);
            if(hasRails)foreach(var s in capture.Sprites)if(s.Behind&&capture.Sprites.Exists(rail=>rail.IsRail&&rail.Bounds.Overlaps(s.Bounds)))
            {
                int left=Mathf.RoundToInt(s.Bounds.x)+pad,top=Mathf.RoundToInt(s.Bounds.y);
                for(int y=0;y<s.Layer.Height;y++)for(int x=0;x<s.Layer.Width;x++)
                {
                    int tx=left+x,ty=height-top-s.Layer.Height+y;if(tx<0||tx>=width||ty<0||ty>=height)continue;
                    int i=ty*width+tx;Color32 source=s.Layer.Pixels[y*s.Layer.Width+x];
                    if(Visible(source,pixels[i])){if(visibleBehind==null)visibleBehind=new Dictionary<int,Color32>();visibleBehind[i]=pixels[i];}
                }
            }
            foreach(var s in capture.Sprites)if(s.IsRail)Paint(pixels,width,height,s,pad);
            if(visibleBehind!=null)foreach(var item in visibleBehind)pixels[item.Key]=item.Value;
            for(int i=0;i<capture.Sprites.Count;i++)
            {
                var s=capture.Sprites[i];if(!s.IsRail&&!s.Behind)Paint(pixels,width,height,s,pad);
                if(i+1==capture.ForegroundAfter&&capture.ForegroundPixels!=null)
                    for(int y=0;y<capture.ForegroundHeight;y++)for(int x=0;x<capture.ForegroundWidth;x++)
                    {
                        int tx=x+(width-capture.ForegroundWidth)/2;if(tx<0||tx>=width||y>=height)continue;
                        int target=y*width+tx;pixels[target]=Over(capture.ForegroundPixels[y*capture.ForegroundWidth+x],pixels[target]);
                    }
            }
            Dispose();
        }
        static void Paint(Color32[] pixels,int width,int height,TWLK_AttachmentDragPreview.Sprite sprite,int padding)
        {
            int left=Mathf.RoundToInt(sprite.Bounds.x)+padding,top=Mathf.RoundToInt(sprite.Bounds.y);
            int w=Mathf.RoundToInt(sprite.Bounds.width),h=Mathf.RoundToInt(sprite.Bounds.height);
            for(int y=Math.Max(0,top);y<Math.Min(height,top+h);y++)for(int x=Math.Max(0,left);x<Math.Min(width,left+w);x++)
            {
                int sx=x-left,sy=h-1-(y-top);Color32 source;
                if(sprite.IsRail)
                {
                    var stamp=sprite.Stamp;
                    int ix=Mathf.Clamp(Mathf.FloorToInt(sx*stamp.Layer.SourceWidth/(float)w),0,stamp.Layer.SourceWidth-1);
                    int iy=Mathf.Clamp(Mathf.FloorToInt(sy*stamp.Layer.SourceHeight/(float)h),0,stamp.Layer.SourceHeight-1);
                    if(stamp.Flip)iy=stamp.Layer.SourceHeight-1-iy;source=stamp.Layer.At(ix,iy);
                }
                else source=sprite.Layer.Pixels[sy*sprite.Layer.Width+sx];
                int target=(height-1-y)*width+x;pixels[target]=Over(source,pixels[target]);
            }
        }
        public void Dispose()
        {
            if(completed)return;completed=true;
            if(ReferenceEquals(TWLK_AttachmentDragPreview.Active,capture))TWLK_AttachmentDragPreview.Active=null;
            capture.ForegroundPixels=null;
        }
    }
}
