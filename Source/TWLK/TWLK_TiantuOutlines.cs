using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace TWLK
{
    // Geometry lookup only. Every visible black pixel is stored in a PNG.
    // No extra outline request, mask decoding, texture generation or ink mesh.
    public static class TWLK_TiantuOutlines
    {
        public const int CanvasWidth = 1024;
        public const int OutlinePixels = 5;
        private static readonly Dictionary<string,TWLK_TiantuOutlineData.Entry> entries = Build();
        private static readonly ConcurrentDictionary<Texture,TWLK_TiantuOutlineData.Entry> hair = new ConcurrentDictionary<Texture,TWLK_TiantuOutlineData.Entry>();
        private static readonly ConcurrentDictionary<Material,TWLK_TiantuOutlineData.Entry> hairMaterials = new ConcurrentDictionary<Material,TWLK_TiantuOutlineData.Entry>();
        private static Dictionary<string,TWLK_TiantuOutlineData.Entry> Build()
        {
            var result=new Dictionary<string,TWLK_TiantuOutlineData.Entry>(StringComparer.Ordinal);
            foreach(var e in TWLK_TiantuOutlineData.Entries)result.Add(e.Key,e);
            return result;
        }
        public static bool IsOutlineMaterial(Material material) => false;
        internal static void RegisterHair(Texture texture,string key)
        {if(texture!=null&&entries.TryGetValue(key,out var e))hair.TryAdd(texture,e);}
        internal static void RegisterHairMaterial(Material material,string key)
        {if(material!=null&&entries.TryGetValue(key,out var e))hairMaterials.TryAdd(material,e);}
        internal static TWLK_TiantuOutlineData.Entry EntryFor(PawnGraphicDrawRequest request)
        {
            var texture=request.material?.mainTexture;if(texture==null)return null;
            if(hairMaterials.TryGetValue(request.material,out var registered))return registered;
            if(hair.TryGetValue(texture,out var baked))return baked;
            string name=texture.name?.Replace('\\','/');if(name==null)return null;
            if(name.EndsWith(".png",StringComparison.OrdinalIgnoreCase))name=name.Substring(0,name.Length-4);
            if(entries.TryGetValue(name,out var direct))return direct;
            string path=request.node.PrimaryGraphic?.path?.Replace('\\','/');if(path==null)return null;
            int slash=path.LastIndexOf('/');
            return slash>=0&&entries.TryGetValue(path.Substring(0,slash+1)+name,out var entry)?entry:null;
        }
        public static void RefreshRequests(List<PawnGraphicDrawRequest> requests) => TWLK_TiantuHairOcclusion.Apply(requests);
    }
    [HarmonyPatch(typeof(PawnRenderTree),nameof(PawnRenderTree.ParallelPreDraw))]
    public static class TWLK_TiantuOutlineRefresh
    {
        [HarmonyPriority(int.MinValue)]
        public static void Postfix(PawnRenderTree __instance,List<PawnGraphicDrawRequest> ___drawRequests)
        {if(TWLK_TiantuUtility.IsTiantuPawn(__instance.pawn))TWLK_TiantuOutlines.RefreshRequests(___drawRequests);}
    }
}
