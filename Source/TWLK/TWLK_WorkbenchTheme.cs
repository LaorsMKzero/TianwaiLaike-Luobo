using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using Verse;

namespace TWLK
{
    internal static class TWLK_WorkbenchTheme
    {
        internal static readonly Color Background = new Color(.024f,.047f,.075f,1f);
        internal static readonly Color Panel = new Color(.031f,.063f,.098f,.98f);
        internal static readonly Color Ink = new Color(.60f,.68f,.73f,1f);
        internal static readonly Color Quiet = new Color(.37f,.47f,.55f,1f);
        internal static readonly Color Line = new Color(.25f,.34f,.42f,.50f);
        internal static readonly Color Good = new Color(.576f,.776f,.631f,1f);
        internal static readonly Color Bad = new Color(.863f,.596f,.525f,1f);
        internal static readonly Dictionary<int,GUIStyle> Styles = new Dictionary<int,GUIStyle>();
        internal static Font Han, Latin;
        internal static bool FontsLoaded;
        static bool fontAttempted;
        internal static string FontStatus = "not-loaded";
        internal static string Tr(string key) => TWLK_Translation.Get("TWLK_Workbench_"+key);
        internal static void EnsureFonts()
        {
            if(fontAttempted)return;fontAttempted=true;
            try
            {
                string root=null;
                foreach(var mod in LoadedModManager.RunningModsListForReading)
                    if(mod.PackageIdPlayerFacing.Equals("laors.tianwailaike.luobo",StringComparison.OrdinalIgnoreCase)){root=mod.RootDir;break;}
                MethodInfo load=typeof(Font).GetMethod("SetFontData",BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance,null,new[]{typeof(byte[]),typeof(float),typeof(int)},null);
                if(root==null||load==null){FontStatus="native-font-loader-unavailable";return;}
                Han=new Font();Han.name="TWLK QingKe";
                Latin=new Font();Latin.name="TWLK Chakra";
                load.Invoke(Han,new object[]{File.ReadAllBytes(Path.Combine(root,"Fonts","ZCOOLQingKeHuangYou-Regular.ttf")),16f,1});
                load.Invoke(Latin,new object[]{File.ReadAllBytes(Path.Combine(root,"Fonts","ChakraPetch-Medium.ttf")),16f,1});
                var index=typeof(Font).GetProperty("GameFontIndex",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
                object hi=index?.GetValue(Han),li=index?.GetValue(Latin);
                FontsLoaded=true;FontStatus="loaded:"+hi+","+li;
            }
            catch(Exception e){FontStatus=e.GetType().Name;Log.Warning("[TWLK] Workbench font load: "+e.Message);}
        }
        internal static void Label(Rect rect,string text,Color color,int size=15,TextAnchor anchor=TextAnchor.MiddleLeft)
        {
            if(Event.current.type!=EventType.Repaint||rect.width<=0||rect.height<=0)return;
            size=Mathf.RoundToInt(size*1.55f);EnsureFonts();bool han=false;for(int i=0;i<(text?.Length??0);i++)if(text[i]>0x2e80){han=true;break;}
            int key=size*100+(int)anchor*2+(han?1:0);
            if(!Styles.TryGetValue(key,out GUIStyle style))
            {
                style=new GUIStyle(GUI.skin.label){fontSize=size,alignment=anchor,wordWrap=false,clipping=TextClipping.Clip,fontStyle=FontStyle.Normal};
                if(FontsLoaded)style.font=han?Han:Latin;Styles.Add(key,style);
            }
            var previous=GUI.color;GUI.color=color;GUI.Label(rect,text??"",style);GUI.color=previous;
        }
        static GUIStyle ParagraphStyle(string text,int size)
        {
            size=Mathf.RoundToInt(size*1.55f);EnsureFonts();bool han=false;for(int i=0;i<(text?.Length??0);i++)if(text[i]>0x2e80){han=true;break;}
            int key=100000+size*2+(han?1:0);
            if(!Styles.TryGetValue(key,out var style)){style=new GUIStyle(GUI.skin.label){fontSize=size,alignment=TextAnchor.UpperLeft,wordWrap=true,clipping=TextClipping.Clip,fontStyle=FontStyle.Normal};if(FontsLoaded)style.font=han?Han:Latin;Styles.Add(key,style);}return style;
        }
        internal static float ParagraphHeight(string text,float width,int size)=>ParagraphStyle(text,size).CalcHeight(new GUIContent(text??""),width)+4;
        internal static void Paragraph(Rect rect,string text,Color color,int size)
        {
            if(Event.current.type!=EventType.Repaint)return;var old=GUI.color;GUI.color=color;GUI.Label(rect,text??"",ParagraphStyle(text,size));GUI.color=old;
        }
        internal static void Border(Rect r,Color c){if(Event.current.type!=EventType.Repaint)return;var old=GUI.color;GUI.color=c;Widgets.DrawBox(r,1);GUI.color=old;}
        internal static bool Button(Rect r,string label,bool selected=false,bool enabled=true,int size=14)
        {
            if(Event.current.type==EventType.Repaint){Widgets.DrawBoxSolid(r,selected?new Color(.064f,.12f,.17f,1f):Panel);Border(r,selected?new Color(.34f,.46f,.55f,1f):Line);Label(r.ContractedBy(5f,0f),label,enabled?(selected?new Color(.75f,.82f,.86f):Ink):Quiet,size,TextAnchor.MiddleCenter);}
            return enabled&&GUI.enabled&&Widgets.ButtonInvisible(r,true);
        }
        internal static void Corners(Rect r)
        {
            if(Event.current.type!=EventType.Repaint)return;
            float n=Mathf.Min(10f,Mathf.Min(r.width,r.height)*.35f);Color c=new Color(.94f,.95f,.96f);
            for(int i=0;i<4;i++)
            {
                bool right=(i&1)!=0,bottom=(i&2)!=0;float x=right?r.xMax-n:r.x,y=bottom?r.yMax-1:r.y;
                Widgets.DrawBoxSolid(new Rect(x,y,n,1.3f),c);Widgets.DrawBoxSolid(new Rect(right?r.xMax-1:r.x,bottom?r.yMax-n:r.y,1.3f,n),c);
            }
        }
        internal static string FitLabel(string text,float width,int size)
        {
            if(string.IsNullOrEmpty(text))return text??"";
            var style=ParagraphStyle(text,size);
            if(style.CalcSize(new GUIContent(text)).x<=width)return text;
            int lo=0,hi=text.Length;
            while(lo<hi)
            {
                int mid=(lo+hi+1)/2;
                if(style.CalcSize(new GUIContent(text.Substring(0,mid)+"…")).x<=width)lo=mid;else hi=mid-1;
            }
            return text.Substring(0,lo)+"…";
        }
    }

    // A size-owned background texture. The scan draws tinted strips of the same
    // cached hex pixels, so no per-frame image synthesis or hex geometry upload.
    internal sealed class TWLK_WorkbenchHex : IDisposable
    {
        Texture2D texture;int width,height;
        internal int Builds;
        internal void Draw(Rect rect)
        {
            if(Event.current.type!=EventType.Repaint)return;
            int w=Mathf.Max(1,Mathf.CeilToInt(rect.width)),h=Mathf.Max(1,Mathf.CeilToInt(rect.height));
            if(texture==null||w!=width||h!=height)Build(w,h);
            var previous=GUI.color;Widgets.DrawBoxSolid(rect,TWLK_WorkbenchTheme.Background);
            GUI.color=new Color(.326f,.424f,.51f,.14f);GUI.DrawTexture(rect,texture);
            float front=Mathf.Repeat(Time.realtimeSinceStartup*64f+rect.height*.52f,rect.height+240f)-120f;
            for(int i=0;i<33;i++)
            {
                float top=front-96f+i*4f,low=Mathf.Max(0,top),high=Mathf.Min(rect.height,top+4f);if(high<=low)continue;
                float relative=top+2-front,sigma=relative<0?34f:13f;
                float alpha=.43f*Mathf.Exp(-.5f*relative*relative/(sigma*sigma));
                GUI.color=new Color(.451f,.71f,.82f,alpha);
                GUI.DrawTextureWithTexCoords(new Rect(rect.x,rect.y+low,rect.width,high-low),texture,new Rect(0,1-high/rect.height,1,(high-low)/rect.height),true);
            }
            GUI.color=previous;
        }
        void Build(int w,int h)
        {
            Dispose();width=w;height=h;Builds++;var p=new Color32[w*h];float radius=13.5f,dy=Mathf.Sqrt(3)*radius;
            for(int col=-1;col<w/(radius*1.5f)+1;col++)for(int row=-1;row<h/dy+1;row++)
            {
                float x=col*radius*1.5f,y=row*dy+(col%2)*dy/2;
                for(int edge=0;edge<3;edge++)
                {
                    float a=Mathf.PI*edge/3,b=Mathf.PI*(edge+1)/3;
                    float x0=x+radius*Mathf.Cos(a),y0=y+radius*Mathf.Sin(a),x1=x+radius*Mathf.Cos(b),y1=y+radius*Mathf.Sin(b);
                    int steps=Mathf.CeilToInt(radius*3);
                    for(int s=0;s<=steps;s++)
                    {
                        float fx=Mathf.Lerp(x0,x1,s/(float)steps),fy=Mathf.Lerp(y0,y1,s/(float)steps);
                        for(int ix=Mathf.FloorToInt(fx)-1;ix<=Mathf.FloorToInt(fx)+1;ix++)for(int iy=Mathf.FloorToInt(fy)-1;iy<=Mathf.FloorToInt(fy)+1;iy++)
                        {
                            if(ix<0||iy<0||ix>=w||iy>=h)continue;
                            float d=Mathf.Sqrt((ix+.5f-fx)*(ix+.5f-fx)+(iy+.5f-fy)*(iy+.5f-fy));byte alpha=(byte)(Mathf.Clamp01(1.15f-d)*255);
                            int index=(h-1-iy)*w+ix;if(alpha>p[index].a)p[index]=new Color32(255,255,255,alpha);
                        }
                    }
                }
            }
            texture=new Texture2D(w,h,TextureFormat.RGBA32,false);texture.SetPixels32(p);texture.filterMode=FilterMode.Bilinear;texture.Apply(false,true);
        }
        public void Dispose(){if(texture!=null){UnityEngine.Object.Destroy(texture);texture=null;}}
    }

    internal sealed class TWLK_WorkbenchSurface : IDisposable
    {
        [ThreadStatic] internal static bool Capturing;
        [ThreadStatic] internal static int CaptureDensity;
        readonly Dictionary<Texture2D,Texture2D> wire=new Dictionary<Texture2D,Texture2D>();
        int sampleStep=1;
        internal int Builds;
        internal void SetDisplayScale(float screenPerPixel)
        {
            int step=1;
            while(step<16&&screenPerPixel*step<.72f)step*=2;
            if(step==sampleStep)return;
            Dispose();sampleStep=step;
        }
        internal Texture2D Map(Texture2D source)
        {
            if(source==null)return null;if(wire.TryGetValue(source,out var cached))return cached;
            int w=source.width,h=source.height;var pixels=source.GetPixels32();
            if(sampleStep>1)pixels=StructureSamples(pixels,ref w,ref h,sampleStep);
            var result=CreateStructureTexture(pixels,w,h);wire[source]=result;Builds++;return result;
        }
        static Color32[] StructureSamples(Color32[] src,ref int width,ref int height,int step)
        {
            int w=Math.Max(1,(width+step-1)/step),h=Math.Max(1,(height+step-1)/step);
            var dst=new Color32[w*h];
            for(int y=0;y<h;y++)
            {
                int y0=y*height/h,y1=(y+1)*height/h;
                for(int x=0;x<w;x++)
                {
                    int x0=x*width/w,x1=(x+1)*width/w,r=0,g=0,b=0,a=0;
                    for(int sy=y0;sy<y1;sy++)for(int sx=x0;sx<x1;sx++)
                    {var c=src[sy*width+sx];a+=c.a;r+=c.r*c.a;g+=c.g*c.a;b+=c.b*c.a;}
                    if(a!=0)dst[y*w+x]=new Color32((byte)(r/a),(byte)(g/a),(byte)(b/a),(byte)(a/((x1-x0)*(y1-y0))));
                }
            }
            width=w;height=h;return dst;
        }
        internal static Texture2D CreateStructureTexture(Color32[] src,int w,int h)
        {
            // Measure opaque interior contrast independently of the silhouette.
            // A bounded percentile makes faint and strong source art share one
            // line brightness range without amplifying texture noise.
            var detail=new byte[w*h];var outline=new byte[w*h];var histogram=new int[256];int samples=0;
            for(int y=0;y<h;y++)
            {
                int row=y*w,above=Math.Max(0,y-1)*w,below=Math.Min(h-1,y+1)*w;
                for(int x=0;x<w;x++)
                {
                    int i=row+x;var c=src[i];var left=src[row+Math.Max(0,x-1)];var right=src[row+Math.Min(w-1,x+1)];var up=src[above+x];var down=src[below+x];
                    if((c.a|left.a|right.a|up.a|down.a)==0)continue;
                    int d=Math.Max(Math.Max(StructureEdge(c,left),StructureEdge(c,right)),Math.Max(StructureEdge(c,up),StructureEdge(c,down)));
                    detail[i]=(byte)d;
                    outline[i]=(byte)Math.Max(Math.Max(Math.Abs(c.a-left.a),Math.Abs(c.a-right.a)),Math.Max(Math.Abs(c.a-up.a),Math.Abs(c.a-down.a)));
                    if(d>=4&&c.a>=192&&left.a>=192&&right.a>=192&&up.a>=192&&down.a>=192){histogram[d]++;samples++;}
                }
            }
            int contrast=60;
            if(samples>=64)
            {
                int cumulative=0,target=(int)(((long)samples*88+99)/100);
                for(int i=4;i<256;i++){cumulative+=histogram[i];if(cumulative>=target){contrast=Math.Max(14,Math.Min(180,i));break;}}
            }
            var curve=BuildStructureDetailCurve(contrast);
            var dst=new Color32[w*h];
            for(int i=0;i<dst.Length;i++)
            {
                var c=src[i];int edge=Math.Max(curve[detail[i]],Math.Min(52,outline[i]*52/180));
                dst[i]=new Color32((byte)(6+edge),(byte)(12+edge),(byte)(19+edge),c.a<16?(byte)0:(byte)Math.Min(255,c.a*8));
            }
            var result=new Texture2D(w,h,TextureFormat.RGBA32,false);result.SetPixels32(dst);result.filterMode=FilterMode.Bilinear;result.wrapMode=TextureWrapMode.Clamp;result.Apply(false,true);return result;
        }
        static byte[] BuildStructureDetailCurve(int contrast)
        {
            var curve=new byte[256];double noise=Math.Max(2,contrast*.055);
            for(int i=0;i<curve.Length;i++)curve[i]=(byte)(Math.Pow(Math.Max(0,Math.Min(1,(i-noise)/(contrast-noise))),.9)*54);
            return curve;
        }
        static int StructureEdge(Color32 c,Color32 n)
        {
            return c.a<192||n.a<192?0:Math.Max(Math.Abs(c.r-n.r),Math.Max(Math.Abs(c.g-n.g),Math.Abs(c.b-n.b)));
        }
        public void Dispose(){foreach(var pair in wire)UnityEngine.Object.Destroy(pair.Value);wire.Clear();}
    }
}
