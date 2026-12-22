using System;
using System.IO;
using UnityEngine;

namespace TWLK
{
    // Minimal DDS reader for textures this mod ships as pre-compressed blocks.
    // The game resolves .dds through its own loader for Def-driven graphics; this
    // class covers the paths the mod reads itself. It never resamples anything:
    // the compressed blocks are uploaded exactly as stored.
    internal static class TWLK_DdsTexture
    {
        internal static bool TryLoad(string pathWithoutExtension, out Texture2D texture)
        {
            texture = null;
            string path = pathWithoutExtension + ".dds";
            if (!File.Exists(path)) return false;

            byte[] file;
            try { file = File.ReadAllBytes(path); } catch { return false; }
            if (file.Length < 128 || BitConverter.ToUInt32(file, 0) != 0x20534444) return false;

            int height = BitConverter.ToInt32(file, 12);
            int width = BitConverter.ToInt32(file, 16);
            int mipCount = BitConverter.ToInt32(file, 28);
            uint fourCC = BitConverter.ToUInt32(file, 84);
            if (width <= 0 || height <= 0) return false;
            if (mipCount < 1) mipCount = 1;

            TextureFormat format;
            int blockBytes;
            if (fourCC == 0x31545844)          // 'DXT1'
            {
                format = TextureFormat.DXT1;
                blockBytes = 8;
            }
            else if (fourCC == 0x35545844)     // 'DXT5'
            {
                format = TextureFormat.DXT5;
                blockBytes = 16;
            }
            else return false;

            int offset = 128;
            int total = 0;
            for (int i = 0; i < mipCount; i++)
            {
                int mw = Math.Max(1, width >> i);
                int mh = Math.Max(1, height >> i);
                total += ((mw + 3) / 4) * ((mh + 3) / 4) * blockBytes;
            }
            if (file.Length - offset < total) return false;

            var data = new byte[total];
            Buffer.BlockCopy(file, offset, data, 0, total);

            try
            {
                var tex = new Texture2D(width, height, format, mipCount > 1);
                tex.LoadRawTextureData(data);
                tex.Apply(false, true);
                tex.filterMode = FilterMode.Bilinear;
                texture = tex;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
