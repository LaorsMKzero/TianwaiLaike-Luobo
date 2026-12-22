using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using Verse;
using Visual = TWLK.TWLK_AttachmentVisualAdjustment;
using Profiles = TWLK.TWLK_WeaponAttachmentProfiles;

namespace TWLK.Skins15
{
    [StaticConstructorOnStartup]
    internal static class Paint
    {
        internal sealed class Row
        {
            internal int W,H,ModularCount;
            internal float Ink;
            internal bool NativeBacking;
            internal readonly Dictionary<string,Image> Layers=new Dictionary<string,Image>();
            internal bool Has(int id) => id>=0 && id<=4 && (ModularCount>0 ? id<ModularCount : Layers.ContainsKey(id.ToString()));
        }

        internal sealed class Image
        {
            internal string Path;
            internal int X,Top,Width,Height;
        }

        sealed class Frame
        {
            internal int Style, Variant;
            internal object Original,Back,Base;
            internal Row Recipe;
            internal bool Applied;
        }

        [ThreadStatic] static Frame active;
        static readonly Dictionary<string,Dictionary<string,Row>> rows=new Dictionary<string,Dictionary<string,Row>>();
        static readonly Type Host=Picker.Host("AuthorRifleOverflow"), Source=Picker.Host("SourceImage"),
            Pixels=Picker.Host("AttachmentPixels"), Block=AccessTools.Inner(Host,"Assembly"),
            Plane=AccessTools.Inner(Pixels,"Layer");
        static readonly FieldInfo SrcWidth=F(Source,"width"),SrcHeight=F(Source,"height"),Data=F(Source,"Layer"),
            OriginX=F(Plane,"X"),OriginY=F(Plane,"Y"),PixelWidth=F(Plane,"Width"),PixelHeight=F(Plane,"Height"),
            Ink=F(Picker.Host("AuthorAttachmentOutline").GetNestedType("Mask",BindingFlags.NonPublic),"BodyRadius");
        static FieldInfo F(Type t,string n)=>AccessTools.Field(t,n)??throw new MissingFieldException(t.FullName,n);
        static readonly MethodInfo From=AccessTools.DeclaredMethod(Pixels,"FromPixels"),
            Scale=AccessTools.DeclaredMethod(Picker.Host("AttachmentResolution"),"Resize"),
            Merge=AccessTools.DeclaredMethod(Pixels,"Composite",new[]{typeof(Color32[]),typeof(int),typeof(int),Source,typeof(int),typeof(int),typeof(bool),typeof(float)}),
            Legacy=AccessTools.DeclaredMethod(Host,"Source");
        static readonly ConstructorInfo Layout=AccessTools.DeclaredConstructor(Block,new[]{typeof(string),typeof(string),typeof(string),typeof(string),Source,Source,Source});
        static readonly Func<int> Density=(Func<int>)AccessTools.PropertyGetter(Picker.Host("AttachmentResolution"),"Scale").CreateDelegate(typeof(Func<int>));
        delegate bool Decode(string path,out int width,out int height,out Color32[] pixels);
        static readonly Decode Load=(Decode)AccessTools.DeclaredMethod(Picker.Host("PngSource"),"TryLoad").CreateDelegate(typeof(Decode));
        static string root;
        static Paint()
        {
            const string owner="laors.tianwailaike.skins15";
            var h=new Harmony(owner);
            try
            {
                foreach(var package in LoadedModManager.RunningModsListForReading)
                    if(string.Equals(package.PackageIdPlayerFacing,"laors.tianwailaike.luobo",StringComparison.OrdinalIgnoreCase))
                        root=Path.Combine(package.RootDir,"Textures","TiantuSkins15");
                if(root==null || From==null || Scale==null || Layout==null || Merge==null || Legacy==null)
                    throw new InvalidOperationException("Renderer API unavailable");
                using(var reader=new StreamReader(typeof(Paint).Assembly.GetManifestResourceStream("skins.tsv")))
                {
                    string line;
                    while((line=reader.ReadLine())!=null)
                    {
                        if (line.Length==0 || line.StartsWith("#")) continue;
                        var f=line.Split('\t');
                        if(!rows.TryGetValue(f[0],out var group)) rows.Add(f[0],group=new Dictionary<string,Row>());
                        if(!group.TryGetValue(f[1],out var row))group.Add(f[1],row=new Row{
                            W=int.Parse(f[2]),H=int.Parse(f[3]),Ink=float.Parse(f[4],CultureInfo.InvariantCulture),NativeBacking=f[5]=="1"});
                        string path=Path.Combine(root,f[7]+".png");
                        if(!File.Exists(path))throw new FileNotFoundException(path);
                        row.Layers.Add(f[6],new Image{Path=path,X=int.Parse(f[8]),Top=int.Parse(f[9]),Width=int.Parse(f[10]),Height=int.Parse(f[11])});
                    }
                }
                if(rows.Count==0)throw new InvalidDataException("No cosmetic art");
                HarmonyMethod Hook(string name)=>new HarmonyMethod(typeof(Paint),name);
                h.Patch(AccessTools.DeclaredMethod(typeof(TWLK_BattleRifleAttachmentGraphics),"CreateAdjustedTexture"),
                    prefix:Hook(nameof(Enter)),finalizer:Hook(nameof(Leave)));
                h.Patch(AccessTools.DeclaredMethod(Host,"Begin"),postfix:Hook(nameof(Prepare)));
                h.Patch(Merge,prefix:Hook(nameof(Draw)));
                h.Patch(AccessTools.DeclaredMethod(Block,"CaptureBody"),postfix:Hook(nameof(Radius)));
                TWLK_ModularArt.Style=Picker.Read;
                TWLK_ModularArt.Variant=Picker.Variant;
                Picker.Install(h);
                MenuIcons.Install(h);
                Log.Message("[TWLK.Skins15] Loaded "+rows.Count+" cosmetic profiles.");
            }
            catch(Exception error)
            {
                h.UnpatchAll(owner);
                Log.Error("[TWLK.Skins15] Cosmetic package not activated: "+error);
            }
        }
        internal static Row Find(string p,string id)
        {
            if(p==null)return null;
            rows.TryGetValue(p,out var group);
            if(string.IsNullOrEmpty(id))id=Profiles.DefaultBarrel(p);
            if(id==null)return null;
            int count=TWLK_ModularArt.Styles(p,id);
            if(group==null || !group.TryGetValue(id,out var row))
                return count>0 ? new Row{ModularCount=count}:null;
            row.ModularCount=count;
            return row;
        }
        static void Enter(string profile,Visual visual,out Frame __state)
        {
            __state=active;
            active=profile!=null&&rows.ContainsKey(profile)?new Frame{Style=Picker.Read(visual),Variant=Picker.Variant(visual)}:null;
        }
        static void Leave(Frame __state) { active=__state; }
        static void Radius(object __result)
        {
            if(active?.Applied==true && __result!=null) Ink.SetValue(__result,active.Recipe.Ink);
        }
        // The stock compositor owns the canvas. Only replace its backdrop pass.
        static void Prepare(string profile,string barrel,string feed,string muzzle,bool withoutIron,object core,ref object __result)
        {
            var f=active;
            if(f==null || core==null || TWLK_ModularArt.Styles(profile,barrel)>0)return;
            Row r=Find(profile,barrel);
            if(profile=="FreedomRookieRifle" && r!=null && f.Variant>=1 && f.Variant<=2)
                r=Find(profile,f.Variant==1?"TWLK_AuthorArt_NRF2000_Short":"TWLK_AuthorArt_NRF2000_Long")??r;
            if(r==null)return;
            try
            {
                int q=Density(), w=(int)SrcWidth.GetValue(core), h=(int)SrcHeight.GetValue(core);
                if(w!=r.W*q || h!=r.H*q)throw new InvalidDataException("Canvas "+w+"x"+h+" expected "+r.W*q+"x"+r.H*q);
                int i=r.Has(f.Style)?f.Style:0;
                string name=i.ToString();
                if(!string.IsNullOrEmpty(muzzle) && r.Layers.ContainsKey(name+"s"))name+="s";
                object front=Get(r.Layers[name],q,w,h);
                object back=null;
                string which=string.IsNullOrEmpty(feed)?Profiles.DefaultFeed(profile):feed;
                if(f.Variant!=0)
                {
                    string key=Picker.OverrideLayer(profile,f.Variant);
                    if(key!=null && r.Layers.ContainsKey(key)) which=key;
                }
                // A transparent opening can require a style-specific backing.
                // Only the derived copy is clipped, never the cached game texture.
                if(which!=null && r.Layers.TryGetValue(i+":"+which,out var masked))
                    back=Get(masked,q,w,h);
                else if(r.NativeBacking)
                {
                    if(!string.IsNullOrEmpty(which))back=Legacy.Invoke(null,new object[]{profile,which,barrel,false});
                }
                else if(which!=null && r.Layers.TryGetValue(which,out var sheet))back=Get(sheet,q,w,h);
                else if(r.Layers.TryGetValue("stock",out var fallback))back=Get(fallback,q,w,h);
                var blank=Activator.CreateInstance(Source,true);
                SrcWidth.SetValue(blank,w);
                SrcHeight.SetValue(blank,h);
                var layout=Layout.Invoke(new object[]{profile,barrel,null,muzzle,blank,front,back});
                f.Recipe=r;
                f.Base=front;
                f.Back=back;
                f.Original=core;
                __result=layout;
            }
            catch(Exception e)
            {
                Log.ErrorOnce("[TWLK.Skins15] "+profile+"/"+barrel+" - "+e,profile.GetHashCode()^17519);
            }
        }

        static bool Draw(Color32[] target,int width,int height,object texture)
        {
            Frame f=active;
            if(f==null || f.Applied || f.Original==null || !ReferenceEquals(texture,f.Original))return true;
            f.Applied=true;
            Array.Clear(target,0,checked(width*height));
            if(f.Back!=null)Merge.Invoke(null,new object[]{target,width,height,f.Back,0,0,false,1f});
            Merge.Invoke(null,new object[]{target,width,height,f.Base,0,0,false,1f});
            return false;
        }

        // Bound cache by decoded size, independently of native UI caches.
        static readonly Dictionary<(Image,int),object> cache=new Dictionary<(Image,int),object>();
        static readonly Queue<((Image,int) Key,long Cost)> lru=new Queue<((Image,int),long)>();
        static long used;
        const long Budget=48L*1024*1024;
        static object Get(Image file,int q,int w,int h)
        {
            if(cache.TryGetValue((file,q),out object pic))return pic;
            if(!Load(file.Path,out int pw,out int ph,out var colors) || pw<1 || ph<1 || pw>1024 || ph>1024)
                throw new InvalidDataException(file.Path);
            pic=From.Invoke(null,new object[]{colors,pw,ph,0,0,0,0});
            float factor=file.Width*q/(float)pw;
            // Both dimensions in the catalog are rounded at logical scale.
            if(Math.Abs(factor*ph-file.Height*q)>q*(1f+.5f*file.Width/pw))throw new InvalidDataException("Aspect: "+file.Path);
            if(Math.Abs(factor-1)>0.000001f)pic=Scale.Invoke(null,new object[]{pic,factor});
            var plane=Data.GetValue(pic);
            OriginX.SetValue(plane,(int)OriginX.GetValue(plane)+file.X*q);
            OriginY.SetValue(plane,(int)OriginY.GetValue(plane)+h-file.Top*q-(int)SrcHeight.GetValue(pic));
            SrcWidth.SetValue(pic,w);
            SrcHeight.SetValue(pic,h);
            long cost=(long)(int)PixelWidth.GetValue(plane)*(int)PixelHeight.GetValue(plane)*4;
            if(cost>Budget)return pic;
            while(used+cost>Budget && lru.Count>0)
            {
                var old=lru.Dequeue();
                used-=old.Cost;
                cache.Remove(old.Key);
            }
            lru.Enqueue(((file,q),cost));
            used+=cost;
            cache.Add((file,q),pic);
            return pic;
        }
    }
}
