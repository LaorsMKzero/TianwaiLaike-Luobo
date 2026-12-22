using UnityEngine;
using Verse;

namespace TWLK.FA
{
    // These textures exist only in Artwork's owned RGBA cache. A patched
    // ContentFinder call cannot cover a call already inlined into Graphic_Multi.
    internal sealed class OwnedFaceGraphic : Graphic
    {
        private readonly Material[] materials = new Material[4];
        private bool westFlipped, eastFlipped;

        public OwnedFaceGraphic() { }
        public override Material MatSingle => MatSouth;
        public override Material MatNorth => materials[0];
        public override Material MatEast => materials[1];
        public override Material MatSouth => materials[2];
        public override Material MatWest => materials[3];
        public override bool WestFlipped => westFlipped;
        public override bool EastFlipped => eastFlipped;
        public override bool ShouldDrawRotated => false;

        public override void Init(GraphicRequest req)
        {
            data = req.graphicData;
            path = req.path;
            color = req.color;
            colorTwo = req.colorTwo;
            drawSize = req.drawSize;
            Texture2D north = Artwork.OwnedTexture(path + "_north");
            Texture2D east = Artwork.OwnedTexture(path + "_east");
            Texture2D south = Artwork.OwnedTexture(path + "_south");
            Texture2D west = Artwork.OwnedTexture(path + "_west");
            if (north == null) north = south ?? east ?? west ?? Artwork.OwnedTexture(path);
            if (north == null)
            {
                for (int i = 0; i < materials.Length; i++) materials[i] = BaseContent.BadMat;
                Log.Error("[TWLK/FA] Missing owned face texture " + path);
                return;
            }
            if (south == null) south = north;
            if (east == null)
            {
                eastFlipped = west != null && DataAllowsFlip;
                east = west ?? north;
            }
            if (west == null)
            {
                westFlipped = east != null && DataAllowsFlip;
                west = east ?? north;
            }
            Texture2D[] textures = { north, east, south, west };
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = MaterialPool.MatFrom(new MaterialRequest
                {
                    mainTex = textures[i], shader = req.shader,
                    color = color, colorTwo = colorTwo,
                    shaderParameters = req.shaderParameters, renderQueue = req.renderQueue
                });
            }
        }

        public override Graphic GetColoredVersion(Shader newShader, Color newColor, Color newColorTwo) =>
            GraphicDatabase.Get<OwnedFaceGraphic>(path, newShader, drawSize, newColor, newColorTwo, data);
    }
}
