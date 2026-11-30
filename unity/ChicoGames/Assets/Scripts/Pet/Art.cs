using System;
using System.Collections.Generic;
using UnityEngine;

namespace Chico.Pet
{
    /// <summary>程式畫的點陣道具：小狸貓床、泡泡澡泡沫、咬過的點心、夢幻甜點屋背景。</summary>
    public static class Art
    {
        public const int BedLift = 10;   // 床墊離地高度（點陣格）
        public const int MouthRow = 28;  // 正面圖嘴巴所在列
        public static readonly string[] Foods = { "candy", "cookie", "cake", "macaron" };
        public static readonly string[] SnackKinds = { "lollipop", "cookie", "cake", "donut", "candy", "macaron" };
        public static readonly Dictionary<string, string> SnackNames = new Dictionary<string, string>
        {
            { "lollipop", "棒棒糖" }, { "cookie", "餅乾" }, { "cake", "蛋糕" }, { "donut", "甜甜圈" }, { "candy", "糖果" }, { "macaron", "馬卡龍" },
        };

        static Color32 C(int r, int g, int b, int a = 255) => new Color32((byte)r, (byte)g, (byte)b, (byte)a);
        static readonly Color32 Outline = C(38, 46, 48);

        public static bool IsNight()
        {
            int h = DateTime.Now.Hour;
            return h >= 18 || h < 6;
        }

        public static PixBuf Snack(string kind) => PixBuf.Load("snack_" + kind) ?? new PixBuf(1, 1);

        // ------------------------------------------------------------ 泡沫
        static PixBuf foam;

        public static PixBuf Foam => foam ?? (foam = PixBuf.Pattern(new[]
        {
            "......oWo.......",
            ".....oWsWo......",
            "......oWo.......",
            "....ff...ff.....",
            "..ffffff.fffff..",
            ".ffffffffffffff.",
            "fffFfffffffFffff",
            ".FFffffFFfffFFf.",
            "..FF.FFF..FFF...",
        }, new Dictionary<char, Color32>
        {
            { 'o', Outline }, { 'W', C(255, 255, 255) }, { 's', C(255, 248, 206) },
            { 'f', C(250, 252, 255) }, { 'F', C(214, 228, 246) },
        }));

        // ------------------------------------------------------------ 吃點心的三個階段
        static readonly Dictionary<string, PixBuf[]> foodCache = new Dictionary<string, PixBuf[]>();

        /// <summary>完整、咬一口、剩一點點（從右上角咬掉圓形缺口，缺口邊緣補外框）。</summary>
        public static PixBuf[] FoodStages(string kind)
        {
            if (foodCache.TryGetValue(kind, out var hit)) return hit;
            var b0 = Snack(kind);
            int w = b0.W, h = b0.H;
            var res = new List<PixBuf> { b0 };
            foreach (double r in new[] { w * 0.38, w * 0.62 })
            {
                var a = b0.Clone();
                var bite = new bool[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        bool bt = Hypot(x - (w - 1), y - h * 0.2) < r;
                        if (r > w * 0.5) bt |= Hypot(x - (w - 1) * 0.15, y) < r * 0.55;
                        bite[y * w + x] = bt;
                    }
                for (int i = 0; i < bite.Length; i++) if (bite[i]) a.C[i] = default;
                var m = new bool[w * h];
                for (int i = 0; i < m.Length; i++) m[i] = a.C[i].a > 0;
                var edge = new bool[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x;
                        if (!m[i]) continue;
                        bool nearHole = Nb(m, w, h, x, y, v => !v);
                        bool nearBite = bite[i] || Nb(bite, w, h, x, y, v => v);
                        edge[i] = nearHole && nearBite;
                    }
                for (int i = 0; i < edge.Length; i++) if (edge[i]) a.C[i] = Outline;
                res.Add(a);
            }
            return foodCache[kind] = res.ToArray();
        }

        static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);

        static bool Nb(bool[] m, int w, int h, int x, int y, Func<bool, bool> f)
        {
            // numpy 的膨脹：邊界外不算
            return (x > 0 && f(m[y * w + x - 1])) || (x + 1 < w && f(m[y * w + x + 1])) ||
                   (y > 0 && f(m[(y - 1) * w + x])) || (y + 1 < h && f(m[(y + 1) * w + x]));
        }

        // ------------------------------------------------------------ 小狸貓湖水綠小床
        static (PixBuf back, PixBuf front)? bed;
        static bool bedNight;

        /// <summary>回傳 (後層：床架／床墊／床頭, 前層：枕頭＋床尾，會蓋住她的身體)。兩層同尺寸、底部對齊地面。</summary>
        public static (PixBuf back, PixBuf front) Bed()
        {
            bool night = IsNight();
            if (bed.HasValue && bedNight == night) return bed.Value;
            bedNight = night;
            bed = MakeBed(night ? 0.8 : 0.0);
            return bed.Value;
        }

        static (PixBuf, PixBuf) MakeBed(double glow)
        {
            const int W = 78, H = 30;
            int floor = H - 1, matTop = floor - BedLift;
            var frame = C(168, 230, 216);
            var frameD = C(112, 196, 182);
            var line = C(34, 92, 96);
            var sheet = C(246, 252, 250);
            var sheetD = C(214, 238, 232);
            var fur = C(186, 140, 100);
            var furD = C(110, 70, 56);
            var furL = C(222, 186, 150);
            var leaf = C(70, 150, 92);
            var bubble = C(214, 252, 244);
            var back = new PixBuf(W, H);
            var front = new PixBuf(W, H);
            var db = new Draw(back);
            var df = new Draw(front);

            foreach (int x0 in new[] { 3, W - 8 }) db.RoundRect(x0, floor - 3, x0 + 4, floor, 1, fur, furD);
            db.Rect(2, matTop + 3, W - 3, floor - 3, frame, line);
            db.Line(3, matTop + 5, W - 4, matTop + 5, frameD);
            db.Rect(5, matTop - 1, W - 6, matTop + 3, sheet, line);
            db.Line(6, matTop + 2, W - 7, matTop + 2, sheetD);
            db.Rect(1, 9, 7, floor - 3, frame, line);
            db.Line(4, 13, 4, floor - 4, frameD);
            db.Polygon(new[] { (0.0, 3.0), (2.0, 0.0), (4.0, 3.0) }, fur, furD);
            db.Polygon(new[] { (6.0, 3.0), (8.0, 0.0), (10.0, 3.0) }, fur, furD);
            db.Ellipse(-1, 2, 11, 12, fur, furD);
            db.Rect(1, 6, 9, 8, furD);
            foreach (int ex in new[] { 3, 7 }) db.Point(ex, 7, C(250, 250, 250));
            db.Point(5, 9, C(60, 40, 36));
            db.Ellipse(3, 9, 7, 11, null, furL);
            db.Polygon(new[] { (3.0, 2.0), (6.0, -1.0), (8.0, 1.0), (5.0, 3.0) }, leaf);
            df.RoundRect(6, matTop - 4, 25, matTop + 1, 2, sheet, line);
            for (int x = 9; x < 24; x += 4) df.Point(x, matTop - 2, frameD);
            df.RoundRect(W - 7, matTop - 8, W - 1, floor - 3, 3, fur, furD);
            for (int y = matTop - 6; y < floor - 3; y += 3) df.Line(W - 6, y, W - 2, y, furD);
            df.Point(W - 4, matTop - 7, furL);
            int i = 0;
            for (int x = 12; x < W - 10; x += 9, i++)
            {
                int y = matTop + 6 + (i % 2 == 1 ? 1 : 0);
                int r = 1 + i % 2;
                db.Ellipse(x - r, y - r, x + r, y + r, null, bubble);
                db.Point(x - (r > 1 ? 1 : 0), y - (r > 1 ? 1 : 0), C(255, 255, 255));
            }
            foreach (int x in new[] { 20, 44, 64 })
                foreach (var (dx, dy) in new[] { (0, 0), (1, 0), (1, -1), (2, -1) }) db.Point(x + dx, floor - 5 + dy, leaf);
            if (glow > 0)
            {
                foreach (var (img, cx, cy, rr) in new[] { (back, 5.0, 7.0, 8.5), (front, W - 4.0, matTop - 6.0, 6.0) })
                    for (int y = 0; y < H; y++)
                        for (int x = 0; x < W; x++)
                        {
                            double r = Hypot(x - cx, y - cy);
                            if (r <= rr && r > rr - 2.2 && img[x, y].a == 0) img[x, y] = C(200, 255, 240, (int)(90 * glow));
                        }
            }
            return (back, front);
        }

        // ------------------------------------------------------------ 夢幻甜點屋
        static readonly double[,] Bayer = { { 0, 8, 2, 10 }, { 12, 4, 14, 6 }, { 3, 11, 1, 9 }, { 15, 7, 13, 5 } };

        static void DitherGradient(PixBuf img, Color32 c0, Color32 c1, int steps)
        {
            int h = img.H;
            for (int y = 0; y < h; y++)
            {
                double t = h > 1 ? (double)y / (h - 1) : 0;
                for (int x = 0; x < img.W; x++)
                {
                    double q = Math.Floor(t * steps + Bayer[y % 4, x % 4] / 16.0) / steps;
                    q = Math.Max(0, Math.Min(1, q));
                    img[x, y] = C((int)(c0.r * (1 - q) + c1.r * q), (int)(c0.g * (1 - q) + c1.g * q), (int)(c0.b * (1 - q) + c1.b * q));
                }
            }
        }

        static double PyMod(double a, double m) => a - m * Math.Floor(a / m);

        // 固定亂數種子的星星、糖豆位置（每次畫都一樣）
        static List<(int x, int y, double sp)> stars;
        static List<(int x, int y)> beans;

        /// <summary>夢幻甜點屋：藍綠天空＋檸檬黃雲與糖粒；檸檬起司小屋、棒棒糖樹、拐杖糖、軟糖。</summary>
        public static void DrawSweets(PixBuf img, double t)
        {
            int w = img.W, h = img.H;
            DitherGradient(img, C(96, 196, 196), C(255, 236, 150), 8);
            int floorY = (int)(h * 0.8);
            var line = C(28, 92, 96);
            var d = new Draw(img);
            if (stars == null)
            {
                var rng = new System.Random(21);
                stars = new List<(int, int, double)>();
                for (int i = 0; i < 40; i++) stars.Add((rng.Next(w), rng.Next(Math.Max(1, floorY - 20)), 1 + rng.NextDouble() * 2));
                beans = new List<(int, int)>();
                for (int i = 0; i < 30; i++) beans.Add((rng.Next(w), floorY + 8 + rng.Next(Math.Max(1, h - floorY - 8))));
            }
            for (int i = 0; i < stars.Count; i++)
                if (Math.Sin(t * stars[i].sp + i) > 0.2) d.Point(stars[i].x, stars[i].y, i % 3 != 0 ? C(255, 250, 210) : C(255, 255, 255));
            for (int y = floorY; y < h; y++)
                for (int x = 0; x < w; x++)
                    img[x, y] = Bayer[y % 4, x % 4] / 16.0 < 0.2 ? C(214, 170, 86) : C(236, 196, 110);
            for (int x = 0; x < w; x++)
            {
                int drip = 3 + (int)(2 + 2 * Math.Sin(x * 0.45) + ((x * 7) % 23 < 4 ? 3 : 0));
                for (int y = floorY - 1; y < floorY + drip; y++) d.Point(x, y, C(96, 210, 196));
                d.Point(x, floorY + drip, C(52, 168, 160));
                d.Point(x, floorY - 1, C(186, 246, 232));
            }
            foreach (var (x, y) in beans) { d.Point(x, y, C(70, 120, 110)); d.Point(x + 1, y, C(70, 120, 110)); }
            // 檸檬棉花糖雲
            var clouds = new[] { (30, 22), (110, 14), (200, 30), (160, 52) };
            for (int i = 0; i < clouds.Length; i++)
            {
                double cx = PyMod(clouds[i].Item1 + t * (2 + i), w + 40) - 20, cy = clouds[i].Item2;
                var parts = new[] { (-9, 2, 6), (0, 0, 8), (9, 2, 6), (4, 4, 5) };
                for (int k = 0; k < parts.Length; k++)
                {
                    var (dx, dy, r) = parts[k];
                    d.Ellipse(cx + dx - r, cy + dy - r, cx + dx + r, cy + dy + r, k != 3 ? C(255, 255, 250) : C(255, 246, 190));
                }
            }
            // 遠景的薄荷奶油山丘
            for (int x = 0; x < w; x++)
            {
                double hy = floorY - 10 - 6 * Math.Sin((double)x / w * Math.PI * 2 + 1) - 3 * Math.Sin(x * 0.11);
                d.Line(x, hy, x, floorY - 2, C(186, 236, 220));
                d.Point(x, hy, C(230, 252, 240));
            }
            // ---- 檸檬起司小屋
            int hx = (int)(w * 0.58), hw = 70, hb = floorY + 2, ht = hb - 40;
            var layers = new[] { C(255, 236, 150), C(255, 250, 220), C(255, 226, 120), C(255, 250, 220), C(255, 236, 150) };
            int lh = (hb - ht) / layers.Length;
            for (int i = 0; i < layers.Length; i++) d.Rect(hx, ht + i * lh, hx + hw - 1, ht + (i + 1) * lh, layers[i]);
            d.Rect(hx, ht, hx + hw - 1, hb, null, line);
            for (int x = hx + 2; x < hx + hw - 2; x += 6)
            {
                d.Point(x, ht + lh / 2, C(210, 180, 70));
                d.Point(x + 3, ht + lh * 2 + lh / 2, C(210, 180, 70));
            }
            int rt = ht - 20;
            d.Polygon(new[] { ((double)hx - 8, (double)ht + 1), (hx + hw / 2.0, (double)rt), ((double)hx + hw + 7, (double)ht + 1) }, C(52, 170, 160), line);
            for (int x = hx - 6; x < hx + hw + 6; x++)
            {
                int drip = 2 + (int)(2 + 2 * Math.Sin(x * 0.7));
                d.Line(x, ht, x, ht + drip, C(52, 170, 160));
            }
            for (int k = 0; k < 6; k++)
            {
                int cx = hx - 4 + k * (hw + 8) / 5;
                d.Ellipse(cx - 3, ht - 3, cx + 3, ht + 2, C(255, 252, 236), C(210, 200, 150));
            }
            foreach (var (cx, cy) in new[] { (hx + hw / 2, rt - 2), (hx + hw / 2 - 12, rt + 8), (hx + hw / 2 + 12, rt + 8) })
            {
                d.Ellipse(cx - 3, cy - 3, cx + 3, cy + 3, C(255, 226, 90), line);
                d.Point(cx - 1, cy - 1, C(255, 250, 200));
                d.Line(cx, cy - 3, cx + 2, cy - 7, C(70, 160, 90));
            }
            int cx0 = hx + hw - 16;
            for (int y = rt + 2; y < ht - 2; y++)
                d.Line(cx0, y, cx0 + 5, y, (y / 3) % 2 == 1 ? C(52, 170, 160) : C(255, 236, 120));
            d.Rect(cx0, rt + 2, cx0 + 5, ht - 2, null, line);
            double glow = 0.75 + 0.25 * Math.Sin(t * 1.8);
            var winC = C((int)(255 * glow + 200 * (1 - glow)), (int)(246 * glow + 200 * (1 - glow)), (int)(160 * glow + 200 * (1 - glow)));
            foreach (int wx in new[] { hx + 13, hx + hw - 14 })
            {
                int wy = ht + 13;
                d.Ellipse(wx - 7, wy - 7, wx + 7, wy + 7, C(210, 180, 90), line);
                d.Ellipse(wx - 5, wy - 5, wx + 5, wy + 5, winC);
                d.Line(wx, wy - 5, wx, wy + 5, C(180, 150, 70));
                d.Line(wx - 5, wy, wx + 5, wy, C(180, 150, 70));
                foreach (var (dx, dy) in new[] { (-6, -2), (5, 3), (-2, 6) }) d.Point(wx + dx, wy + dy, C(90, 140, 130));
            }
            int dx0 = hx + hw / 2 - 8, dw = 16;
            d.RoundRect(dx0, hb - 22, dx0 + dw, hb, 6, C(40, 140, 132), line);
            for (int gy = hb - 16; gy < hb; gy += 6) d.Line(dx0 + 2, gy, dx0 + dw - 2, gy, C(70, 180, 170));
            d.Line(dx0 + dw / 2, hb - 19, dx0 + dw / 2, hb, C(70, 180, 170));
            d.Point(dx0 + dw - 4, hb - 9, C(255, 226, 100));
            var steps = new[] { C(255, 226, 120), C(96, 210, 196), C(255, 246, 170) };
            for (int k = 0; k < 3; k++)
            {
                int mx = dx0 - 10 + k * 18;
                d.RoundRect(mx, hb - 1, mx + 9, hb + 4, 2, steps[k], line);
                d.Line(mx + 1, hb + 1, mx + 8, hb + 1, C(255, 252, 230));
            }
            // 棒棒糖樹
            var trees = new[] { (18, 46, C(52, 186, 176), C(255, 246, 170)), (52, 34, C(255, 226, 100), C(96, 210, 196)), ((int)(w * 0.48), 28, C(120, 214, 200), C(255, 236, 120)) };
            for (int i = 0; i < trees.Length; i++)
            {
                var (bx, hh, c1, c2) = trees[i];
                int top = floorY - hh;
                d.Line(bx, top, bx, floorY, C(255, 250, 220), 2);
                int r = i == 0 ? 9 : 7;
                d.Ellipse(bx - r, top - r, bx + r, top + r, c1, line);
                double rot = t * 0.8 + i;
                for (int k = 0; k < 28; k++)
                {
                    double ang = rot + k * 0.45, rr = r * k / 28.0;
                    d.Point(bx + Math.Cos(ang) * rr, top + Math.Sin(ang) * rr, c2);
                }
            }
            foreach (int cx in new[] { 76, (int)(w * 0.95) })
            {
                for (int y = floorY - 22; y < floorY; y++)
                {
                    var stripe = (y / 3) % 2 == 1 ? C(52, 170, 160) : C(255, 236, 120);
                    d.Point(cx, y, stripe);
                    d.Point(cx + 1, y, stripe);
                }
                d.Arc(cx - 5, floorY - 27, cx + 2, floorY - 19, 180, 360, C(52, 170, 160), 2);
            }
            var gums = new[] { C(96, 210, 196), C(255, 226, 100), C(150, 230, 210), C(255, 246, 160) };
            for (int k = 0; k < gums.Length; k++)
            {
                int gx = 90 + k * 9;
                d.PieSlice(gx - 4, floorY - 6, gx + 4, floorY + 2, 180, 360, gums[k], line);
                d.Point(gx - 1, floorY - 4, C(255, 255, 255));
            }
            var cols = new[] { C(52, 186, 176), C(255, 226, 100), C(120, 214, 200), C(255, 246, 160), C(70, 160, 150) };
            for (int i = 0; i < 26; i++)
            {
                double x = PyMod(i * 37 + Math.Sin(t + i) * 6, w);
                double y = PyMod(t * (8 + i % 5 * 3) + i * 23, floorY - 2);
                var c = cols[i % cols.Length];
                if (i % 2 == 1) d.Line(x, y, x + 1, y + 1, c);
                else d.Line(x, y + 1, x + 1, y, c);
            }
            for (int i = 0; i < 4; i++)
            {
                double prog = PyMod(t * 7 + i * 9, 34);
                double sx = cx0 + 3 + Math.Sin(t * 2 + i) * 2 + prog * 0.15, sy = rt - 2 - prog;
                foreach (var (dx, dy) in new[] { (0, -1), (-1, 0), (1, 0), (0, 1), (0, 0) }) d.Point(sx + dx, sy + dy, C(255, 236, 120));
            }
        }
    }
}
