using System;
using UnityEngine;

namespace TWLK
{
    // The author body already has ink. Only exposed accessory boundaries may
    // grow; the flood fill and nearest-surface ownership run after assembly.
    internal static class TWLK_AuthorAttachmentOutline
    {
        internal sealed class Mask
        {
            internal int Left, Bottom, Width, Height;
            internal bool[] Pixels;
            internal float BodyRadius;
            internal bool Has(int x, int y) => x >= Left && y >= Bottom
                && x < Left + Width && y < Bottom + Height
                && Pixels[(y - Bottom) * Width + x - Left];
        }

        internal static Mask Capture(Color32[] pixels, int width, int height,
            TWLK_SourceImage core, TWLK_SourceImage barrel, bool protectFactoryFeed)
        {
            int left = width, right = -1, bottom = height, top = -1;
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
                if (pixels[y * width + x].a >= 128)
                { left = Math.Min(left, x); right = Math.Max(right, x); bottom = Math.Min(bottom, y); top = Math.Max(top, y); }
            var mask = new Mask { Left = left, Bottom = bottom,
                Width = Math.Max(0, right - left + 1), Height = Math.Max(0, top - bottom + 1) };
            mask.Pixels = new bool[mask.Width * mask.Height];
            int shift = (width - core.width) / 2;
            for (int y = bottom; y <= top; y++) for (int x = left; x <= right; x++)
            {
                // Replacement magazines belong to accessories, but the author's
                // original factory feed retains its existing painted outline.
                bool authored = protectFactoryFeed || (core.Layer?.At(x - shift, y).a ?? 0) >= 128
                    || (barrel?.Layer?.At(x - shift, y).a ?? 0) >= 128;
                mask.Pixels[(y - bottom) * mask.Width + x - left] = authored && pixels[y * width + x].a >= 128;
            }
            return mask;
        }

        sealed class Workspace
        {
            internal bool[] Outside = Array.Empty<bool>(), Owner = Array.Empty<bool>(), Labels = Array.Empty<bool>();
            internal int[] Queue = Array.Empty<int>(), V = Array.Empty<int>(), Nearest = Array.Empty<int>();
            internal float[] Coverage = Array.Empty<float>();
            internal float[] Distance = Array.Empty<float>(), F = Array.Empty<float>(), D = Array.Empty<float>();
            internal double[] Z = Array.Empty<double>();
            internal void Ensure(int count, int longest)
            {
                if (Outside.Length < count)
                { Outside = new bool[count]; Owner = new bool[count]; Queue = new int[count]; Distance = new float[count]; Coverage = new float[count]; }
                else Array.Clear(Outside, 0, count);
                Array.Clear(Coverage,0,count);
                if (F.Length < longest)
                { F = new float[longest]; D = new float[longest]; V = new int[longest]; Nearest = new int[longest]; Labels = new bool[longest]; Z = new double[longest + 1]; }
            }
            internal long Bytes() => (long)Outside.Length + Owner.Length + Labels.Length
                + ((long)Queue.Length + V.Length + Nearest.Length + Distance.Length + Coverage.Length + F.Length + D.Length) * 4 + (long)Z.Length * 8;
        }
        static Workspace spare;

        internal static int Composite(ref Color32[] pixels, ref int width, ref int height,
            string profile, Color32[] original, Mask body)
        {
            if (body == null || TWLK_AttachmentDragPreview.Active != null) return 0;
            if (!TWLK_MuzzleAttachments.CanvasSize(profile, out int cw, out int ch))
            { cw = width / TWLK_AttachmentResolution.Scale; ch = height / TWLK_AttachmentResolution.Scale; }
            float radius = TWLK_VanillaTextureOutline.ReferencePixels * Math.Max(cw, ch) / 1024f * TWLK_AttachmentResolution.Scale;
            var ink = ApplyPixels(pixels, width, height, radius, body, out int pad);
            if (ReferenceEquals(ink, pixels)) return 0;
            if (!ReferenceEquals(pixels, original)) TWLK_AttachmentPixels.Return(pixels);
            pixels = ink; width += pad * 2; height += pad * 2;
            return pad;
        }

        internal static Color32[] ApplyPixels(Color32[] source, int width, int height,
            float radius, Mask body, out int pad)
        {
            pad = 0;
            if (radius <= 0 || body == null) return source;
            int left = width, right = -1, bottom = height, top = -1;
            bool hasAccessory = false;
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
                if (source[y * width + x].a >= 128)
                {
                    left = Math.Min(left, x); right = Math.Max(right, x); bottom = Math.Min(bottom, y); top = Math.Max(top, y);
                    if (!body.Has(x, y)) hasAccessory = true;
                }
            if ((!hasAccessory && body.BodyRadius <= 0) || right < left) return source;
            pad = (int)Math.Ceiling(radius + 1);
            int ow = width + pad * 2, oh = height + pad * 2;
            var output = TWLK_AttachmentPixels.Rent(ow * oh);
            for (int y = 0; y < height; y++) Array.Copy(source, y * width, output, (y + pad) * ow + pad, width);
            int rw = right - left + 1 + pad * 2, rh = top - bottom + 1 + pad * 2;
            int count = rw * rh, longest = Math.Max(rw, rh);
            var ws = System.Threading.Interlocked.Exchange(ref spare, null) ?? new Workspace();
            try
            {
                ws.Ensure(count, longest);
                var outside = ws.Outside; var queue = ws.Queue;
                int head = 0, tail = 0;
                for (int x = 0; x < rw; x++)
                { Visit(x, rw, left, bottom, ow, output, outside, queue, ref tail); Visit((rh - 1) * rw + x, rw, left, bottom, ow, output, outside, queue, ref tail); }
                for (int y = 1; y < rh - 1; y++)
                { Visit(y * rw, rw, left, bottom, ow, output, outside, queue, ref tail); Visit(y * rw + rw - 1, rw, left, bottom, ow, output, outside, queue, ref tail); }
                while (head < tail)
                {
                    int i = queue[head++], x = i % rw, y = i / rw;
                    if (x > 0) Visit(i - 1, rw, left, bottom, ow, output, outside, queue, ref tail);
                    if (x + 1 < rw) Visit(i + 1, rw, left, bottom, ow, output, outside, queue, ref tail);
                    if (y > 0) Visit(i - rw, rw, left, bottom, ow, output, outside, queue, ref tail);
                    if (y + 1 < rh) Visit(i + rw, rw, left, bottom, ow, output, outside, queue, ref tail);
                }
                // Include the original semiopaque outer fringe under the new
                // ink. Never enter low-alpha pixels excluded as enclosed holes.
                head=0;
                while(head<tail){
                    int i=queue[head++],x=i%rw,y=i/rw;
                    if(x>0)VisitFringe(i-1,rw,left,bottom,ow,output,outside,queue,ref tail);
                    if(x+1<rw)VisitFringe(i+1,rw,left,bottom,ow,output,outside,queue,ref tail);
                    if(y>0)VisitFringe(i-rw,rw,left,bottom,ow,output,outside,queue,ref tail);
                    if(y+1<rh)VisitFringe(i+rw,rw,left,bottom,ow,output,outside,queue,ref tail);
                }
                var distance = ws.Distance;
                for(int pass=0;pass<2;pass++) {
                    float currentRadius=radius*(pass==0?body.BodyRadius:1f);
                    if(currentRadius<=0)continue;
                    for(int y=0;y<rh;y++)for(int x=0;x<rw;x++) {
                        int sx=left+x-pad,sy=bottom+y-pad;
                        bool solid=sx>=0&&sy>=0&&sx<width&&sy<height&&source[sy*width+sx].a>=128;
                        bool seed=solid&&(pass==0||!body.Has(sx,sy));
                        distance[y*rw+x]=seed?0f:1e20f;
                    }
                    for(int y=0;y<rh;y++) {
                        Array.Copy(distance,y*rw,ws.F,0,rw);Transform(ws,rw);
                        Array.Copy(ws.D,0,distance,y*rw,rw);
                    }
                    for(int x=0;x<rw;x++) {
                        for(int y=0;y<rh;y++)ws.F[y]=distance[y*rw+x];
                        Transform(ws,rh);
                        for(int y=0;y<rh;y++) {
                            int i=y*rw+x;if(!outside[i])continue;
                            float coverage=(float)Math.Min(1d,currentRadius+.5d-Math.Sqrt(ws.D[y]));
                            if(coverage>ws.Coverage[i])ws.Coverage[i]=coverage;
                        }
                    }
                }
                for(int y=0;y<rh;y++)for(int x=0;x<rw;x++) {
                    double coverage=ws.Coverage[y*rw+x];if(coverage<=0)continue;
                    int i=(bottom+y)*ow+left+x;var c=output[i];double alpha=c.a/255d;
                    double result=alpha+coverage*(1d-alpha),factor=alpha/result;
                    output[i]=new Color32((byte)Math.Round(c.r*factor),(byte)Math.Round(c.g*factor),(byte)Math.Round(c.b*factor),(byte)Math.Round(result*255d));
                }
                return output;
            }
            finally
            {
                if (ws.Bytes() <= 64L * 1024 * 1024) System.Threading.Interlocked.CompareExchange(ref spare, ws, null);
            }
        }

        static void Visit(int i, int rw, int left, int bottom, int ow, Color32[] output,
            bool[] outside, int[] queue, ref int tail)
        {
            if (!outside[i] && output[(i / rw + bottom) * ow + i % rw + left].a < 128)
            { outside[i] = true; queue[tail++] = i; }
        }

        static void VisitFringe(int i,int rw,int left,int bottom,int ow,Color32[] output,bool[] outside,int[] queue,ref int tail){
            if(outside[i])return;
            byte alpha=output[(i/rw+bottom)*ow+i%rw+left].a;
            if(alpha>=128&&alpha<255){outside[i]=true;queue[tail++]=i;}
        }

        static void Transform(Workspace ws, int n)
        {
            var f = ws.F; var d = ws.D; var v = ws.V; var z = ws.Z;
            int k = -1;
            for (int q = 0; q < n; q++)
            {
                if (f[q] >= 1e19f) continue;
                double s = double.NegativeInfinity;
                while (k >= 0)
                {
                    int p = v[k]; s = ((double)f[q] + (double)q * q - f[p] - (double)p * p) / (2d * (q - p));
                    if (s > z[k]) break; k--;
                }
                k++; v[k] = q; z[k] = k == 0 ? double.NegativeInfinity : s; z[k + 1] = double.PositiveInfinity;
            }
            if (k < 0) { for (int q = 0; q < n; q++) { d[q] = 1e20f; ws.Nearest[q] = -1; } return; }
            int envelope = 0;
            for (int q = 0; q < n; q++)
            {
                while (z[envelope + 1] < q) envelope++;
                int p = v[envelope]; float value = (q - p) * (float)(q - p) + f[p];
                if (envelope < k && !ws.Labels[v[envelope + 1]])
                { int next = v[envelope + 1]; if ((q - next) * (float)(q - next) + f[next] == value) p = next; }
                d[q] = value; ws.Nearest[q] = p;
            }
        }
    }
}
