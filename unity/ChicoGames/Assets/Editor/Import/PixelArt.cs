using System;
using System.Collections.Generic;

namespace Chico.Import
{
    /// <summary>RGBA 8-bit 影像，由上往下、由左往右存（跟 numpy 陣列同順序）。</summary>
    public class RgbaImage
    {
        public readonly int W, H;
        public readonly byte[] P;

        public RgbaImage(int w, int h)
        {
            W = w;
            H = h;
            P = new byte[w * h * 4];
        }

        public RgbaImage Clone()
        {
            var c = new RgbaImage(W, H);
            Buffer.BlockCopy(P, 0, c.P, 0, P.Length);
            return c;
        }

        public byte A(int x, int y) => P[(y * W + x) * 4 + 3];

        public void Set(int x, int y, byte r, byte g, byte b, byte a)
        {
            int i = (y * W + x) * 4;
            P[i] = r; P[i + 1] = g; P[i + 2] = b; P[i + 3] = a;
        }
    }

    /// <summary>
    /// 點陣化工具：對應原本 sprites.py 的 clean_fringe／pixelate／finish／fill_holes／make_palette。
    /// 縮放、合成、量化都照 Pillow 的整數算法寫，輸出盡量跟 Python 版一模一樣。
    /// </summary>
    public static class PixelArt
    {
        public static readonly byte[] Outline = { 38, 46, 48, 255 };
        public const int SubSample = 4;   // B：每個點取 4×4 子取樣

        public static float Lum(float r, float g, float b) => r * 0.299f + g * 0.587f + b * 0.114f;

        // ------------------------------------------------------------ 遮罩工具
        public static bool[] Dilate(bool[] m, int w, int h, int n = 1)
        {
            for (int it = 0; it < n; it++)
            {
                var d = (bool[])m.Clone();
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        if (!m[y * w + x]) continue;
                        if (y + 1 < h) d[(y + 1) * w + x] = true;
                        if (y > 0) d[(y - 1) * w + x] = true;
                        if (x + 1 < w) d[y * w + x + 1] = true;
                        if (x > 0) d[y * w + x - 1] = true;
                    }
                m = d;
            }
            return m;
        }

        /// <summary>scipy.ndimage.binary_fill_holes（4 連通）。</summary>
        public static bool[] FillHolesMask(bool[] m, int w, int h)
        {
            var outside = new bool[w * h];
            var q = new Queue<int>();
            void Seed(int i)
            {
                if (!m[i] && !outside[i]) { outside[i] = true; q.Enqueue(i); }
            }
            for (int x = 0; x < w; x++) { Seed(x); Seed((h - 1) * w + x); }
            for (int y = 0; y < h; y++) { Seed(y * w); Seed(y * w + w - 1); }
            while (q.Count > 0)
            {
                int i = q.Dequeue();
                int x = i % w, y = i / w;
                if (x > 0) Seed(i - 1);
                if (x + 1 < w) Seed(i + 1);
                if (y > 0) Seed(i - w);
                if (y + 1 < h) Seed(i + w);
            }
            var res = new bool[w * h];
            for (int i = 0; i < res.Length; i++) res[i] = !outside[i];
            return res;
        }

        /// <summary>scipy.ndimage.label（4 連通），標號依掃描順序從 1 開始。</summary>
        public static int[] Label(bool[] m, int w, int h, out int n)
        {
            var lab = new int[w * h];
            int cur = 0;
            var q = new Queue<int>();
            for (int s = 0; s < lab.Length; s++)
            {
                if (!m[s] || lab[s] != 0) continue;
                cur++;
                lab[s] = cur;
                q.Enqueue(s);
                while (q.Count > 0)
                {
                    int i = q.Dequeue();
                    int x = i % w, y = i / w;
                    if (x > 0 && m[i - 1] && lab[i - 1] == 0) { lab[i - 1] = cur; q.Enqueue(i - 1); }
                    if (x + 1 < w && m[i + 1] && lab[i + 1] == 0) { lab[i + 1] = cur; q.Enqueue(i + 1); }
                    if (y > 0 && m[i - w] && lab[i - w] == 0) { lab[i - w] = cur; q.Enqueue(i - w); }
                    if (y + 1 < h && m[i + w] && lab[i + w] == 0) { lab[i + w] = cur; q.Enqueue(i + w); }
                }
            }
            n = cur;
            return lab;
        }

        public static bool AlphaBBox(RgbaImage a, int thr, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = y0 = int.MaxValue;
            x1 = y1 = int.MinValue;
            for (int y = 0; y < a.H; y++)
                for (int x = 0; x < a.W; x++)
                    if (a.P[(y * a.W + x) * 4 + 3] > thr)
                    {
                        if (x < x0) x0 = x;
                        if (x > x1) x1 = x;
                        if (y < y0) y0 = y;
                        if (y > y1) y1 = y;
                    }
            if (x1 < 0) return false;
            x1++;
            y1++;
            return true;
        }

        public static bool MaskBBox(bool[] m, int w, int h, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = y0 = int.MaxValue;
            x1 = y1 = int.MinValue;
            for (int i = 0; i < m.Length; i++)
            {
                if (!m[i]) continue;
                int x = i % w, y = i / w;
                if (x < x0) x0 = x;
                if (x > x1) x1 = x;
                if (y < y0) y0 = y;
                if (y > y1) y1 = y;
            }
            return x1 >= 0;
        }

        // ------------------------------------------------------------ 去白邊
        public static RgbaImage CleanFringe(RgbaImage src, int steps = 7, bool deep = false)
        {
            var a = src.Clone();
            int w = a.W, h = a.H, n = w * h;
            var light = new bool[n];
            var junk = deep ? new bool[n] : null;
            var outM = new bool[n];
            for (int i = 0; i < n; i++)
            {
                float r = a.P[i * 4] / 255f, g = a.P[i * 4 + 1] / 255f, b = a.P[i * 4 + 2] / 255f;
                float mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b));
                float sat = mx - mn, L = Lum(r, g, b);
                light[i] = L > 0.82f && sat < 0.16f;
                outM[i] = a.P[i * 4 + 3] < 140;
                if (deep) junk[i] = (L > 0.5f && sat < 0.035f) || a.P[i * 4 + 3] < 200;
            }
            for (int s = 0; s < steps; s++)
            {
                var d = Dilate(outM, w, h);
                for (int i = 0; i < n; i++) outM[i] = outM[i] || (d[i] && light[i]);
            }
            if (deep)
            {
                while (true)
                {
                    var d = Dilate(outM, w, h);
                    bool changed = false;
                    for (int i = 0; i < n; i++)
                        if (!outM[i] && d[i] && junk[i]) { outM[i] = true; changed = true; }
                    if (!changed) break;
                }
            }
            for (int i = 0; i < n; i++)
                if (outM[i]) a.P[i * 4 + 3] = 0;
            return a;
        }

        // ------------------------------------------------------------ Pillow 相容的合成與縮放
        static uint Shift255(uint a) => ((a >> 8) + a) >> 8;

        /// <summary>Image.alpha_composite(dst, src)：把 src 疊在 dst 上（原地修改 dst）。</summary>
        public static void AlphaComposite(RgbaImage dst, RgbaImage src)
        {
            const int PB = 7;
            var d = dst.P;
            var s = src.P;
            for (int i = 0; i < d.Length; i += 4)
            {
                uint sa = s[i + 3];
                if (sa == 0) continue;
                uint da = d[i + 3];
                uint blend = da * (255 - sa);
                uint outa255 = sa * 255 + blend;
                uint coef1 = sa * 255 * 255 * (1u << PB) / outa255;
                uint coef2 = 255 * (1u << PB) - coef1;
                for (int c = 0; c < 3; c++)
                {
                    uint t = s[i + c] * coef1 + d[i + c] * coef2;
                    d[i + c] = (byte)(Shift255(t + (0x80u << PB)) >> PB);
                }
                d[i + 3] = (byte)Shift255(outa255 + 0x80);
            }
        }

        /// <summary>左右翻轉。</summary>
        public static RgbaImage FlipX(RgbaImage src)
        {
            var o = new RgbaImage(src.W, src.H);
            for (int y = 0; y < src.H; y++)
                for (int x = 0; x < src.W; x++)
                    Buffer.BlockCopy(src.P, (y * src.W + x) * 4, o.P, (y * src.W + src.W - 1 - x) * 4, 4);
            return o;
        }

        /// <summary>Image.crop：box 可超出邊界，超出的地方是透明。</summary>
        public static RgbaImage Crop(RgbaImage src, int x0, int y0, int x1, int y1)
        {
            var o = new RgbaImage(x1 - x0, y1 - y0);
            for (int y = 0; y < o.H; y++)
            {
                int sy = y + y0;
                if (sy < 0 || sy >= src.H) continue;
                for (int x = 0; x < o.W; x++)
                {
                    int sx = x + x0;
                    if (sx < 0 || sx >= src.W) continue;
                    Buffer.BlockCopy(src.P, (sy * src.W + sx) * 4, o.P, (y * o.W + x) * 4, 4);
                }
            }
            return o;
        }

        static double Sinc(double x)
        {
            if (x == 0.0) return 1.0;
            x *= Math.PI;
            return Math.Sin(x) / x;
        }

        static double Lanczos(double x) => (-3.0 <= x && x < 3.0) ? Sinc(x) * Sinc(x / 3) : 0.0;

        const int PrecisionBits = 32 - 8 - 2;

        static int PrecomputeCoeffs(int inSize, int outSize, out int[] bounds, out int[] kk)
        {
            double scale = (double)inSize / outSize;
            double filterscale = Math.Max(scale, 1.0);
            double support = 3.0 * filterscale;
            int ksize = (int)Math.Ceiling(support) * 2 + 1;
            var pre = new double[outSize * ksize];
            bounds = new int[outSize * 2];
            for (int xx = 0; xx < outSize; xx++)
            {
                double center = (xx + 0.5) * scale;
                double ww = 0.0, ss = 1.0 / filterscale;
                int xmin = (int)(center - support + 0.5);
                if (xmin < 0) xmin = 0;
                int xmax = (int)(center + support + 0.5);
                if (xmax > inSize) xmax = inSize;
                xmax -= xmin;
                for (int x = 0; x < xmax; x++)
                {
                    double w = Lanczos((x + xmin - center + 0.5) * ss);
                    pre[xx * ksize + x] = w;
                    ww += w;
                }
                for (int x = 0; x < xmax; x++)
                    if (ww != 0.0) pre[xx * ksize + x] /= ww;
                bounds[xx * 2] = xmin;
                bounds[xx * 2 + 1] = xmax;
            }
            kk = new int[pre.Length];
            for (int i = 0; i < pre.Length; i++)
                kk[i] = pre[i] < 0 ? (int)(-0.5 + pre[i] * (1 << PrecisionBits)) : (int)(0.5 + pre[i] * (1 << PrecisionBits));
            return ksize;
        }

        static byte Clip8(long v)
        {
            if (v >= (1L << PrecisionBits << 8)) return 255;
            if (v <= 0) return 0;
            return (byte)(v >> PrecisionBits);
        }

        /// <summary>Image.resize(size, LANCZOS)，RGBA 會先轉預乘 alpha（RGBa）再縮放、再轉回來。</summary>
        public static RgbaImage ResizeLanczos(RgbaImage src, int ow, int oh)
        {
            // RGBA → RGBa
            var pm = src.Clone();
            for (int i = 0; i < pm.P.Length; i += 4)
            {
                int a = pm.P[i + 3];
                for (int c = 0; c < 3; c++)
                {
                    int t = pm.P[i + c] * a + 128;
                    pm.P[i + c] = (byte)(((t >> 8) + t) >> 8);
                }
            }
            bool needH = ow != src.W, needV = oh != src.H;
            int ksH = PrecomputeCoeffs(src.W, ow, out var bH, out var kH);
            int ksV = PrecomputeCoeffs(src.H, oh, out var bV, out var kV);
            RgbaImage cur = pm;
            if (needH)
            {
                int yFirst = bV[0], yLast = bV[oh * 2 - 2] + bV[oh * 2 - 1];
                for (int i = 0; i < oh; i++) bV[i * 2] -= yFirst;
                var tmp = new RgbaImage(ow, yLast - yFirst);
                for (int yy = 0; yy < tmp.H; yy++)
                    for (int xx = 0; xx < ow; xx++)
                    {
                        int xmin = bH[xx * 2], xmax = bH[xx * 2 + 1];
                        long s0 = 1 << (PrecisionBits - 1), s1 = s0, s2 = s0, s3 = s0;
                        int row = (yy + yFirst) * cur.W;
                        for (int x = 0; x < xmax; x++)
                        {
                            int k = kH[xx * ksH + x];
                            int p = (row + x + xmin) * 4;
                            s0 += cur.P[p] * (long)k;
                            s1 += cur.P[p + 1] * (long)k;
                            s2 += cur.P[p + 2] * (long)k;
                            s3 += cur.P[p + 3] * (long)k;
                        }
                        int o = (yy * ow + xx) * 4;
                        tmp.P[o] = Clip8(s0);
                        tmp.P[o + 1] = Clip8(s1);
                        tmp.P[o + 2] = Clip8(s2);
                        tmp.P[o + 3] = Clip8(s3);
                    }
                cur = tmp;
            }
            if (needV)
            {
                var tmp = new RgbaImage(cur.W, oh);
                for (int yy = 0; yy < oh; yy++)
                {
                    int ymin = bV[yy * 2], ymax = bV[yy * 2 + 1];
                    for (int xx = 0; xx < cur.W; xx++)
                    {
                        long s0 = 1 << (PrecisionBits - 1), s1 = s0, s2 = s0, s3 = s0;
                        for (int y = 0; y < ymax; y++)
                        {
                            int k = kV[yy * ksV + y];
                            int p = ((y + ymin) * cur.W + xx) * 4;
                            s0 += cur.P[p] * (long)k;
                            s1 += cur.P[p + 1] * (long)k;
                            s2 += cur.P[p + 2] * (long)k;
                            s3 += cur.P[p + 3] * (long)k;
                        }
                        int o = (yy * cur.W + xx) * 4;
                        tmp.P[o] = Clip8(s0);
                        tmp.P[o + 1] = Clip8(s1);
                        tmp.P[o + 2] = Clip8(s2);
                        tmp.P[o + 3] = Clip8(s3);
                    }
                }
                cur = tmp;
            }
            if (ReferenceEquals(cur, pm)) cur = pm.Clone();
            // RGBa → RGBA
            for (int i = 0; i < cur.P.Length; i += 4)
            {
                int a = cur.P[i + 3];
                if (a == 255 || a == 0) continue;
                for (int c = 0; c < 3; c++)
                    cur.P[i + c] = (byte)Math.Min(255, 255 * cur.P[i + c] / a);
            }
            return cur;
        }

        /// <summary>Python 的 round()（銀行家捨入）。</summary>
        public static int PyRound(double v) => (int)Math.Round(v, MidpointRounding.ToEven);

        // ------------------------------------------------------------ 點陣化
        /// <summary>
        /// 把來源的 box（x0,y0,x1,y1，可超出邊界）縮成 w×h 的點陣：區塊平均，
        /// 但保留亮區裡的深色細線（眼睛、線稿）。
        /// </summary>
        public static RgbaImage Pixelate(RgbaImage src, double bx0, double by0, double bx1, double by1, int w, int h)
        {
            int B = SubSample;
            var crop = Crop(src, PyRound(bx0), PyRound(by0), PyRound(bx1), PyRound(by1));
            var im = ResizeLanczos(crop, w * B, h * B);
            var res = new RgbaImage(w, h);
            int bb = B * B;
            var rr = new float[bb];
            var gg = new float[bb];
            var bl = new float[bb];
            var al = new float[bb];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float asum = 0, mr = 0, mg = 0, mb = 0;
                    int idx = 0;
                    float best = float.MaxValue;
                    for (int by = 0; by < B; by++)
                        for (int bx = 0; bx < B; bx++)
                        {
                            int k = by * B + bx;
                            int p = ((y * B + by) * im.W + x * B + bx) * 4;
                            rr[k] = im.P[p] / 255f;
                            gg[k] = im.P[p + 1] / 255f;
                            bl[k] = im.P[p + 2] / 255f;
                            al[k] = im.P[p + 3] / 255f;
                            asum += al[k];
                            mr += rr[k] * al[k];
                            mg += gg[k] * al[k];
                            mb += bl[k] * al[k];
                            float L = al[k] > 0.5f ? Lum(rr[k], gg[k], bl[k]) : 9f;
                            if (L < best) { best = L; idx = k; }
                        }
                    // numpy 對最後一軸求和用 8 個累加器的 pairwise 加法；照同樣順序加，結果才會逐位元相同
                    if (bb == 16)
                    {
                        float r0 = al[0] + al[8], r1 = al[1] + al[9], r2 = al[2] + al[10], r3 = al[3] + al[11];
                        float r4 = al[4] + al[12], r5 = al[5] + al[13], r6 = al[6] + al[14], r7 = al[7] + al[15];
                        asum = ((r0 + r1) + (r2 + r3)) + ((r4 + r5) + (r6 + r7));
                    }
                    float cov = asum / bb;
                    float den = Math.Max(asum, 1e-6f);
                    mr /= den; mg /= den; mb /= den;
                    float lm = Lum(mr, mg, mb), ln = Lum(rr[idx], gg[idx], bl[idx]);
                    float contrast = Clamp01((lm - ln - 0.12f) / 0.25f) * Clamp01((lm - 0.3f) / 0.2f);
                    float wg = 0.85f * contrast;
                    int o = (y * w + x) * 4;
                    res.P[o] = ToByte((mr * (1 - wg) + rr[idx] * wg) * 255);
                    res.P[o + 1] = ToByte((mg * (1 - wg) + gg[idx] * wg) * 255);
                    res.P[o + 2] = ToByte((mb * (1 - wg) + bl[idx] * wg) * 255);
                    res.P[o + 3] = ToByte(cov * 255);
                }
            return res;
        }

        static float Clamp01(float v) => v < 0 ? 0 : (v > 1 ? 1 : v);
        static byte ToByte(float v) => (byte)(v < 0 ? 0 : (v > 255 ? 255 : (int)v));

        /// <summary>量化到調色盤、alpha 二值化、補洞、加一圈外框。</summary>
        public static RgbaImage Finish(RgbaImage raw, Palette pal, bool outline = true, int thr = 110)
        {
            int w = raw.W, h = raw.H, n = w * h;
            var res = new RgbaImage(w, h);
            for (int i = 0; i < n; i++)
            {
                int p = i * 4;
                if (pal != null)
                {
                    var c = pal.Nearest(raw.P[p], raw.P[p + 1], raw.P[p + 2]);
                    res.P[p] = c.r; res.P[p + 1] = c.g; res.P[p + 2] = c.b;
                }
                else
                {
                    res.P[p] = raw.P[p]; res.P[p + 1] = raw.P[p + 1]; res.P[p + 2] = raw.P[p + 2];
                }
                res.P[p + 3] = raw.P[p + 3] > thr ? (byte)255 : (byte)0;
            }
            FillHoles(res);
            if (outline)
            {
                var m = new bool[n];
                for (int i = 0; i < n; i++) m[i] = res.P[i * 4 + 3] > 0;
                var d = Dilate(m, w, h);
                for (int i = 0; i < n; i++)
                    if (d[i] && !m[i]) Buffer.BlockCopy(Outline, 0, res.P, i * 4, 4);
                FillHoles(res);   // 外框可能又圍出小洞
            }
            return res;
        }

        /// <summary>把整個被包住的透明洞（頭髮和臉之間、圖層之間的縫）用周圍的顏色補滿。原地修改。</summary>
        public static RgbaImage FillHoles(RgbaImage res, int maxSize = 120)
        {
            int w = res.W, h = res.H, n = w * h;
            var m = new bool[n];
            for (int i = 0; i < n; i++) m[i] = res.P[i * 4 + 3] > 0;
            var filledAll = FillHolesMask(m, w, h);
            var holes = new bool[n];
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                holes[i] = filledAll[i] && !m[i];
                any |= holes[i];
            }
            if (!any) return res;
            var lab = Label(holes, w, h, out int nl);
            var sizes = new int[nl + 1];
            for (int i = 0; i < n; i++) sizes[lab[i]]++;
            for (int i = 0; i < n; i++) holes[i] = lab[i] > 0 && sizes[lab[i]] <= maxSize;

            var filled = (bool[])m.Clone();
            var col = new int[n * 3];
            for (int i = 0; i < n; i++)
                for (int c = 0; c < 3; c++) col[i * 3 + c] = res.P[i * 4 + c];
            var nonline = new bool[n];
            for (int i = 0; i < n; i++)
                nonline[i] = filled[i] && !(res.P[i * 4] == Outline[0] && res.P[i * 4 + 1] == Outline[1] && res.P[i * 4 + 2] == Outline[2]);

            int[] dys = { 1, -1, 0, 0 }, dxs = { 0, 0, 1, -1 };
            var acc = new long[n * 3];
            var cnt = new long[n];
            var nw = new bool[n];
            for (int pass = 0; pass < 2; pass++)
            {
                // 第二輪的來源是 filled 本身（Python 裡是同一個陣列，會跟著更新）
                bool[] src = pass == 0 ? nonline : filled;
                for (int it = 0; it < 12; it++)
                {
                    bool todoAny = false;
                    for (int i = 0; i < n; i++)
                        if (holes[i] && !filled[i]) { todoAny = true; break; }
                    if (!todoAny) break;
                    Array.Clear(acc, 0, acc.Length);
                    Array.Clear(cnt, 0, cnt.Length);
                    for (int k = 0; k < 4; k++)
                    {
                        int dy = dys[k], dx = dxs[k];
                        for (int y = 0; y < h; y++)
                            for (int x = 0; x < w; x++)
                            {
                                // np.roll：結果 [y,x] = 原本 [(y-dy)%h, (x-dx)%w]
                                int sy = ((y - dy) % h + h) % h, sx = ((x - dx) % w + w) % w;
                                int j = sy * w + sx, i = y * w + x;
                                if (!src[j]) continue;
                                acc[i * 3] += col[j * 3];
                                acc[i * 3 + 1] += col[j * 3 + 1];
                                acc[i * 3 + 2] += col[j * 3 + 2];
                                cnt[i]++;
                            }
                    }
                    for (int i = 0; i < n; i++) nw[i] = holes[i] && !filled[i] && cnt[i] > 0;
                    bool srcIsFilled = ReferenceEquals(src, filled);
                    var newSrc = srcIsFilled ? src : (bool[])src.Clone();
                    for (int i = 0; i < n; i++)
                    {
                        if (!nw[i]) continue;
                        for (int c = 0; c < 3; c++) col[i * 3 + c] = (int)(acc[i * 3 + c] / cnt[i]);
                        filled[i] = true;
                        newSrc[i] = true;
                    }
                    src = newSrc;
                }
            }
            for (int i = 0; i < n; i++)
            {
                if (!holes[i]) continue;
                for (int c = 0; c < 3; c++) res.P[i * 4 + c] = (byte)col[i * 3 + c];
                res.P[i * 4 + 3] = 255;
            }
            return res;
        }

        /// <summary>sprites.paste：把 src 貼到 dst 的 (x, y)。</summary>
        public static void Paste(RgbaImage dst, RgbaImage src, int x, int y)
        {
            int x0 = Math.Max(0, x), y0 = Math.Max(0, y);
            int x1 = Math.Min(dst.W, x + src.W), y1 = Math.Min(dst.H, y + src.H);
            for (int Y = y0; Y < y1; Y++)
                for (int X = x0; X < x1; X++)
                {
                    int s = ((Y - y) * src.W + (X - x)) * 4, d = (Y * dst.W + X) * 4;
                    int a = src.P[s + 3];
                    for (int c = 0; c < 3; c++)
                        dst.P[d + c] = (byte)((src.P[s + c] * a + dst.P[d + c] * (255 - a)) / 255);
                    dst.P[d + 3] = Math.Max(dst.P[d + 3], src.P[s + 3]);
                }
        }
    }
}
