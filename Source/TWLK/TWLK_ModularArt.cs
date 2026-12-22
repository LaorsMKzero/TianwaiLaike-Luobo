using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using Verse;
using Source = TWLK.TWLK_SourceImage;
using Cache = TWLK.TWLK_BudgetCache<string,TWLK.TWLK_SourceImage>;

namespace TWLK
{
    // Coordinates are in the original weapon frame. Crop bounds, density and
    // overflow never affect that frame or the player's saved rail offsets.
    public static class TWLK_ModularArt
    {
        sealed class Part
        {
            internal string File, Key;
            internal float X, Top, Width;
        }
        static readonly Dictionary<string,List<Part>> catalog = new Dictionary<string,List<Part>>();
        static readonly Cache layers = new Cache(256, 64L*1024*1024, Cache.SourceBytes);
        static readonly string root;
        public static Func<TWLK_AttachmentVisualAdjustment,int> Style, Variant;
        static TWLK_ModularArt()
        {
            foreach (var mod in LoadedModManager.RunningModsListForReading)
                if (string.Equals(mod.PackageIdPlayerFacing,"laors.tianwailaike.luobo",StringComparison.OrdinalIgnoreCase))
                    root = Path.Combine(mod.RootDir,"Textures","TiantuModular11");
            using (var input = new StreamReader(typeof(TWLK_ModularArt).Assembly.GetManifestResourceStream("modular.tsv")))
            {
                string line;
                while ((line=input.ReadLine()) != null)
                {
                    var f=line.Split('\t');
                    string key=string.Join("|",f,0,4);
                    if (!catalog.TryGetValue(key,out var list)) catalog.Add(key,list=new List<Part>());
                    list.Add(new Part { File=Path.Combine(root,f[4]+".png"), Key=line,
                        X=Number(f[5]),Top=Number(f[6]),Width=Number(f[7]) });
                }
            }
        }
        static float Number(string s) => float.Parse(s,CultureInfo.InvariantCulture);
        static List<Part> Get(string profile,string barrel,string kind,string id)
        {
            string suffix="|"+kind+"|"+id;
            if (catalog.TryGetValue(profile+"|"+barrel+suffix,out var parts)) return parts;
            return catalog.TryGetValue(profile+"|*"+suffix,out parts) ? parts : null;
        }
        public static int Styles(string p,string b)
        {
            int count=0;
            while (count<5 && Get(p,b,"R",count.ToString())!=null) count++;
            return count;
        }
        internal static string ThumbnailPath(string profile,string barrel,string id,bool factoryStock)
        {
            var images = factoryStock ? Get(profile,"*","S","-") :
                Get(profile,barrel,"F",id) ?? Get(profile,id,"B","0");
            if (images == null && profile != null &&
                profile.StartsWith("TWLK_Field_M1911",StringComparison.Ordinal))
                images = Get(profile,id,"R","0");
            return images?[0].File;
        }

        static Source Read(Part part,int w,int h)
        {
            int q=TWLK_AttachmentResolution.Scale;
            string key=q+"|"+part.Key;
            if(layers.TryGetValue(key,out var cached))return cached;
            if (!TWLK_PngSource.TryLoad(part.File,out var pw,out var ph,out var pixels)
                || pw<1 || ph<1 || pw>1024 || ph>1024) throw new InvalidDataException(part.File);
            var pic=TWLK_AttachmentPixels.FromPixels(pixels,pw,ph);
            float scale=part.Width*q/pw;
            if (Math.Abs(scale-1)>0.00001f) pic=TWLK_AttachmentResolution.Resize(pic,scale);
            pic.Layer.X+=Mathf.RoundToInt(part.X*q);
            pic.Layer.Y+=h-Mathf.RoundToInt(part.Top*q)-pic.height;
            pic.width=w;pic.height=h;
            layers[key]=pic;
            return pic;
        }

        internal sealed class Plan
        {
            internal readonly List<Source> Body=new List<Source>(6);
            internal Source Feed;
            internal string FeedId,BarrelId,StockId;
            internal Source Barrel, Stock;
            internal bool FrontFeed;
            internal void Draw(Color32[] pixels,int w,int h,float alpha=1)
            {
                if(Stock!=null) TWLK_AttachmentDragPreview.CapturePart(StockId??"factory-stock",Stock,0,0,true);
                if(Barrel!=null) TWLK_AttachmentDragPreview.CapturePart(BarrelId,Barrel,0,0,true);
                if(Feed!=null) TWLK_AttachmentDragPreview.CapturePart(FeedId,Feed,0,0,true);
                if(!FrontFeed && Feed!=null) TWLK_AttachmentPixels.Composite(pixels,w,h,Feed,alphaMultiplier:alpha);
                foreach(var img in Body) TWLK_AttachmentPixels.Composite(pixels,w,h,img);
                if(FrontFeed && Feed!=null) TWLK_AttachmentPixels.Composite(pixels,w,h,Feed,alphaMultiplier:alpha);
            }
        }
        internal static Plan Resolve(string p,string b,string feed,TWLK_AttachmentVisualAdjustment visual,Source canvas)
        {
            if(string.IsNullOrEmpty(b)) b=TWLK_WeaponAttachmentProfiles.DefaultBarrel(p);
            int variant=Variant?.Invoke(visual)??0;
            if(p=="FreedomRookieRifle" && (variant==1||variant==2))
                b=variant==1?"TWLK_AuthorArt_NRF2000_Short":"TWLK_AuthorArt_NRF2000_Long";
            var front=Get(p,b,"B","0");
            if(front==null && !catalog.ContainsKey(p+"|"+b+"|R|0") &&
                p!="TWLK_Field_ArmorPiercingLauncher" && p!="TWLK_Field_TopFedHeavyRifle") return null;
            int style=Style?.Invoke(visual)??0;
            var rear=Get(p,b,"R",style.ToString())??Get(p,b,"R","0");
            if(rear==null)return null;
            if(string.IsNullOrEmpty(feed))feed=TWLK_WeaponAttachmentProfiles.DefaultFeed(p);
            string shown=feed;
            if(variant==1 && p.StartsWith("TWLK_Field_M1911",StringComparison.Ordinal))shown="cosmetic4";
            if(variant==1 && p=="MilitiaRifle")shown="TWLK_MilitiaRifle_MagHighCapacity";
            var mag=Get(p,b,"F",shown)??Get(p,b,"F",TWLK_WeaponAttachmentProfiles.DefaultFeed(p));
            var plan=new Plan { FeedId=feed,BarrelId=b,StockId=visual?.renderStock,FrontFeed=p=="CombatMG" };
            Source Load(Part part)=>Read(part,canvas.width,canvas.height);
            var stock=Get(p,b,"S",plan.StockId??"-")??Get(p,b,"S","-");
            if(stock!=null)foreach(var part in stock)plan.Body.Add(plan.Stock=Load(part));
            if(mag!=null)plan.Feed=Load(mag[0]);
            bool behind=p=="Autocannon" || p=="VolunteerRookiePDW" || p=="FreedomAdvancedRifle" || p=="TWLK_Field_SG552Rifle";
            if(front!=null&&behind)plan.Body.Add(plan.Barrel=Load(front[0]));
            foreach(var part in rear)plan.Body.Add(Load(part));
            if(front!=null&&!behind)plan.Body.Add(plan.Barrel=Load(front[0]));
            if(plan.Barrel==null)plan.Barrel=Load(rear[rear.Count-1]);
            return plan;
        }
    }
}
