using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace TWLK
{
    // PNG selection and whole-hair position only. Face clearance is baked.
    [StaticConstructorOnStartup]
    internal static class TWLK_TiantuHairOcclusion
    {
        static readonly Dictionary<string,string> entries=new Dictionary<string,string>(StringComparer.Ordinal);
        static readonly Dictionary<string,Vector2> fits=new Dictionary<string,Vector2>(StringComparer.Ordinal);
        static readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>(StringComparer.Ordinal);
        static readonly Dictionary<Texture,TWLK_TiantuHairOcclusionData.Entry> layouts=new Dictionary<Texture,TWLK_TiantuHairOcclusionData.Entry>();
        static readonly Dictionary<(Mesh,int,int,int,int),Mesh> cropped=new Dictionary<(Mesh,int,int,int,int),Mesh>();
        static readonly ConcurrentDictionary<Mesh,Mesh> originals=new ConcurrentDictionary<Mesh,Mesh>();
        static readonly object cropGate=new object();
        static readonly Dictionary<(Graphic,string),Graphic> graphics=new Dictionary<(Graphic,string),Graphic>();
        sealed class Basis {internal Vector3 U,V;}
        static readonly ConcurrentDictionary<Mesh,Basis> bases=new ConcurrentDictionary<Mesh,Basis>();
        static readonly ConcurrentDictionary<Mesh,MeshPool.MeshMetaData> meshMetadata=new ConcurrentDictionary<Mesh,MeshPool.MeshMetaData>();
        static TWLK_TiantuHairOcclusion()
        {
            var valid=new bool[TWLK_TiantuHairOcclusionData.Sources.Length];
            for(int i=0;i<valid.Length;i++)
            {
                var source=TWLK_TiantuHairOcclusionData.Sources[i];var owner=DefDatabase<ThingDef>.GetNamedSilentFail(source.Owner);
                if(owner!=null&&TWLK_ContentAssets.TryResolveTexture(owner,source.Key,out string file))
                    using(var stream=File.OpenRead(file))using(var hash=SHA256.Create())valid[i]=BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","")==source.Sha;
                if(!valid[i])Log.WarningOnce("[TWLK] Baked hair source changed; retaining its ordinary PNG: "+source.Key,GenText.StableStringHash(source.Key)^251026);
            }
            foreach(var f in TWLK_TiantuHairOcclusionData.Fits)if(valid[f.Source])fits.Add(f.Key,new Vector2(f.X,f.Y));
            foreach(var e in TWLK_TiantuHairOcclusionData.Entries)
            {
                if(!valid[e.A]||!valid[e.B])continue;
                entries.Add(e.Key,e.Texture);
                if(!textures.ContainsKey(e.Texture))textures[e.Texture]=ContentFinder<Texture2D>.Get(e.Texture);
                layouts[textures[e.Texture]]=e;
                TWLK_TiantuOutlines.RegisterHair(textures[e.Texture],e.Key.Split('|')[0]);
            }
        }
        static string Group(Pawn pawn)
        {
            string path=TWLK_TiantuOrdinaryFaceUtility.Face(pawn)?.faceTexPath;
            if(path!=null&&path.EndsWith("/Layers",StringComparison.Ordinal))path=path.Substring(0,path.Length-7);
            return path;
        }
        internal static Graphic GraphicFor(Graphic original,Pawn pawn)
        {
            string face=Group(pawn);if(original==null||face==null||original is BakedHair)return original;
            var key=(original,face);if(graphics.TryGetValue(key,out var cached))return cached;
            var value=new BakedHair(original,face);graphics.Add(key,value);return value;
        }
        sealed class BakedHair:Graphic
        {
            readonly Graphic original;readonly string face;readonly Material[,] mats=new Material[2,4];
            internal BakedHair(Graphic source,string face)
            {
                original=source;this.face=face;path=source.path;maskPath=source.maskPath;data=source.data;drawSize=source.drawSize;color=source.color;colorTwo=source.colorTwo;
                for(int rot=0;rot<4;rot++)for(int hat=0;hat<2;hat++)
                {
                    var direction=new Rot4(rot);var material=source.MatAt(direction);mats[hat,rot]=material;
                    string name=material.mainTexture?.name?.Replace('\\','/');if(name==null)continue;
                    if(name.EndsWith(".png",StringComparison.OrdinalIgnoreCase))name=name.Substring(0,name.Length-4);
                    string prefix=path.Substring(0,path.LastIndexOf('/')+1);string hairKey=name.Contains("/")?name:prefix+name;
                    string suffix=rot==0?"north":rot==2?"south":rot==3?"west":"east";
                    string lookup=hairKey+"|"+rot+"|"+face+"_"+suffix+"|"+(hat==1?"hat":"-");
                    if(entries.TryGetValue(lookup,out string texture))
                    {
                        var png=textures[texture];
                        mats[hat,rot]=new Material(material){name="TWLK baked hair PNG "+texture,mainTexture=png};
                        TWLK_TiantuOutlines.RegisterHair(png,hairKey);
                    }
                    else TWLK_TiantuOutlines.RegisterHair(material.mainTexture,hairKey);
                    TWLK_TiantuOutlines.RegisterHairMaterial(mats[hat,rot],hairKey);
                }
            }
            internal Material At(Rot4 rotation,bool fitted)=>mats[fitted?1:0,rotation.AsInt];
            public override Material MatSingle=>mats[0,2];public override Material MatNorth=>mats[0,0];public override Material MatEast=>mats[0,1];public override Material MatSouth=>mats[0,2];public override Material MatWest=>mats[0,3];
            public override Material MatAt(Rot4 rotation,Thing thing=null)=>mats[0,rotation.AsInt];
            public override bool WestFlipped=>original.WestFlipped;public override bool EastFlipped=>original.EastFlipped;public override bool ShouldDrawRotated=>original.ShouldDrawRotated;
            public override float DrawRotatedExtraAngleOffset=>original.DrawRotatedExtraAngleOffset;
            public override Mesh MeshAt(Rot4 rotation)=>original.MeshAt(rotation);
            public override Graphic GetColoredVersion(Shader shader,Color primary,Color secondary)=>new BakedHair(original.GetColoredVersion(shader,primary,secondary),face);
        }
        static Basis BasisFor(Mesh mesh)=>bases.GetOrAdd(mesh,m=>
        {
            var uv=m.uv;var p=m.vertices;var t=m.triangles;
            for(int i=0;i+2<t.Length;i+=3)
            {
                int a=t[i],b=t[i+1],c=t[i+2];var ab=uv[b]-uv[a];var ac=uv[c]-uv[a];float det=ab.x*ac.y-ac.x*ab.y;
                if(Math.Abs(det)<1e-10f)continue;var pb=p[b]-p[a];var pc=p[c]-p[a];return new Basis{U=(pb*ac.y-pc*ab.y)/det,V=(pc*ab.x-pb*ac.x)/det};
            }
            return new Basis();
        });
        static MeshPool.MeshMetaData MetadataFor(Mesh mesh)=>meshMetadata.GetOrAdd(mesh,m=>
        {
            try { return MeshPool.GetMetaData(m); }
            catch(KeyNotFoundException)
            {
                // Other renderers can supply a copied mesh without registering it
                // in MeshPool. Infer its full UV canvas without editing that mesh
                // or registering guessed metadata in the shared engine cache.
                var basis=BasisFor(m);
                var u=new Vector2(basis.U.x,basis.U.z);var v=new Vector2(basis.V.x,basis.V.z);
                var size=new Vector2(basis.U.magnitude,basis.V.magnitude);
                if(size.x<=0f||size.y<=0f)
                {
                    var bounds=m.bounds.size;size=new Vector2(bounds.x,bounds.z);
                }
                return new MeshPool.MeshMetaData(size,u.x*v.y-u.y*v.x<0f);
            }
        });
        static Mesh MeshFor(Mesh source,Texture texture,TWLK_TiantuOutlineData.Entry canvas)
        {
            if(!layouts.TryGetValue(texture,out var crop))return source;
            var key=(source,crop.X,crop.Top,crop.Width,crop.Height);
            lock(cropGate)
            {
                if(cropped.TryGetValue(key,out var cached))return cached;
                var copy=TWLK_OrdinaryFaceCanvas.CopyMesh(source);var uv=copy.uv;
                float x0=(float)crop.X/canvas.SourceWidth,y0=1f-(float)(crop.Top+crop.Height)/canvas.SourceHeight;
                for(int i=0;i<uv.Length;i++)uv[i]=new Vector2((uv[i].x-x0)*canvas.SourceWidth/crop.Width,(uv[i].y-y0)*canvas.SourceHeight/crop.Height);
                copy.uv=uv;var metadata=MetadataFor(source);MeshPool.EnsureMetaDataCached(copy,metadata.size,metadata.flipped);
                var bounded=TWLK_FaceTextureBounds.Clip(copy);if(bounded!=copy)UnityEngine.Object.Destroy(copy);
                cropped.Add(key,bounded);originals.TryAdd(bounded,source);return bounded;
            }
        }
        internal static void Apply(List<PawnGraphicDrawRequest> requests)
        {
            bool fitted=false;
            foreach(var r in requests)if(r.node is PawnRenderNode_Apparel apparel)
            {
                string n=apparel.apparel?.def?.defName;
                if(n=="TWLK_Apparel_BaseballCap"||n=="TWLK_Apparel_Beret"||n=="TWLK_Apparel_RiotHelmet"||n=="TWLK_Apparel_TacticalHelmet"||n=="TWLK_Apparel_HeavyHelmet")fitted=true;
            }
            for(int i=0;i<requests.Count;i++)
            {
                var r=requests[i];if(!(r.node is PawnRenderNode_Hair)||r.mesh==null||r.material==null)continue;
                var e=TWLK_TiantuOutlines.EntryFor(r);if(e==null)continue;
                var sourceMesh=originals.TryGetValue(r.mesh,out var raw)?raw:r.mesh;
                int rot=e.Key.EndsWith("_north",StringComparison.Ordinal)?0:e.Key.EndsWith("_south",StringComparison.Ordinal)?2:MetadataFor(sourceMesh).flipped?3:1;
                var matrix=r.preDrawnComputedMatrix;
                if(fitted&&fits.TryGetValue(e.Key+"|"+rot,out var pixels))
                {
                    var basis=BasisFor(sourceMesh);var delta=matrix.MultiplyVector(basis.U*(pixels.x/e.SourceWidth)-basis.V*(pixels.y/e.SourceHeight));
                    matrix.m03+=delta.x;matrix.m13+=delta.y;matrix.m23+=delta.z;
                }
                Material material=r.node.PrimaryGraphic is BakedHair graphic?graphic.At(new Rot4(rot),fitted):r.material;
                requests[i]=new PawnGraphicDrawRequest(r.node,MeshFor(sourceMesh,material.mainTexture,e),material){preDrawnComputedMatrix=matrix};
            }
        }
    }
    [HarmonyPatch(typeof(PawnRenderNode_Hair),nameof(PawnRenderNode_Hair.GraphicFor))]
    internal static class TWLK_BakedHairPngGraphic
    {
        [HarmonyPriority(Priority.Last)]
        public static void Postfix(Pawn pawn,ref Graphic __result)
        {if(TWLK_TiantuUtility.IsTiantuPawn(pawn))__result=TWLK_TiantuHairOcclusion.GraphicFor(__result,pawn);}
    }
}
