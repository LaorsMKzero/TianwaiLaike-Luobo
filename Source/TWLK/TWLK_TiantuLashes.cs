using System.Collections.Concurrent;
using UnityEngine;
using Verse;

namespace TWLK
{
    [StaticConstructorOnStartup]
    public static class TWLK_TiantuLashes
    {
        private static readonly ConcurrentDictionary<TWLK_TiantuFaceDef,bool> available =
            new ConcurrentDictionary<TWLK_TiantuFaceDef,bool>();
        private static readonly ConcurrentDictionary<GraphicMeshSet,GraphicMeshSet> meshes =
            new ConcurrentDictionary<GraphicMeshSet,GraphicMeshSet>();

        static TWLK_TiantuLashes()
        {
            // Resolve textures and sampler state on the game loading thread,
            // before workers can request a newly generated pawn's face.
            foreach(string name in new[]{"ClearMoe02","RoundJoy","CalmBlade","WrySmile","LittleFang"})
                Ready(DefDatabase<TWLK_TiantuFaceDef>.GetNamedSilentFail("TWLK_TiantuFace"+name));
        }

        public static bool Ready(TWLK_TiantuFaceDef face)
        {
            if(face==null||face.authoredFaceLayers)return false;
            if(available.TryGetValue(face,out bool ready))return ready;
            ready=true;
            foreach(string layer in new[]{"Fixed","Lashes"})
            foreach(string variant in face.opticalSensorVariants?new[]{"","LeftOnly/","RightOnly/"}:new[]{""})
            foreach(string frame in new[]{"normal","closed"})
            foreach(string direction in new[]{"south","east","north","west"})
            {
                var texture=ContentFinder<Texture2D>.Get(face.faceTexPath+"/HairLinkedLids/"+layer+"/"+variant+frame+"_"+direction,false);
                bool qualityLash=layer=="Lashes"&&face.defName=="TWLK_TiantuFaceClearMoe02"&&
                    face.faceTexPath=="Things/Pawn/Tiantu/Faces/ClearMoe02/Layers";
                ready &= texture!=null&&((texture.width==256&&texture.height==128)||
                    (qualityLash&&texture.width==512&&texture.height==256));
                if(texture!=null)
                {
                    texture.wrapMode=TextureWrapMode.Clamp;
                    // Only the approved default-face trial uses the denser
                    // same-UV atlas. Other faces retain their existing sampler.
                    if(qualityLash&&texture.width==512&&texture.height==256)
                        texture.filterMode=FilterMode.Trilinear;
                }
            }
            available.TryAdd(face,ready);
            if(!ready)Log.WarningOnce("[TWLK] Lash split assets unavailable; keeping original authored eyelid for "+face.defName,
                GenText.StableStringHash(face.defName)^196101622);
            return ready;
        }

        public static string Prefix(TWLK_TiantuFaceDef face,string layer)
        {
            if(face.authoredFaceLayers)return face.faceTexPath+"/"+layer+"/";
            if(layer=="Lid"&&Ready(face))return face.faceTexPath+"/HairLinkedLids/Fixed/";
            if(layer=="Lashes")return Ready(face)?face.faceTexPath+"/HairLinkedLids/Lashes/":null;
            return face.faceTexPath+"/"+layer+"/";
        }

        // Retain the full registered head surface and its exact positions/depth.
        // Only UVs change: source rect (384,416,256,128) in the 1024 canvas.
        // Transparent clamp borders make the rest of the head surface invisible.
        public static GraphicMeshSet Meshes(GraphicMeshSet original) => meshes.GetOrAdd(original,set=>
            new GraphicMeshSet(Crop(set.MeshAt(Rot4.North)),Crop(set.MeshAt(Rot4.East)),
                Crop(set.MeshAt(Rot4.South)),Crop(set.MeshAt(Rot4.West))));

        private static Mesh Crop(Mesh original)
        {
            Mesh result=TWLK_OrdinaryFaceCanvas.CopyMesh(original);result.name="TWLK lash UV "+original.name;
            var uv=result.uv;
            for(int i=0;i<uv.Length;i++)uv[i]=new Vector2((uv[i].x-.375f)*4f,(uv[i].y-.46875f)*8f);
            result.uv=uv;var meta=MeshPool.GetMetaData(original);MeshPool.EnsureMetaDataCached(result,meta.size,meta.flipped);
            return result;
        }
    }
}
