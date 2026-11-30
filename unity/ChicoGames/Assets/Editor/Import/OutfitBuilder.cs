using System;
using System.Collections.Generic;
using System.Linq;

namespace Chico.Import
{
    /// <summary>
    /// 一套衣服的 8 個視角（對應 sprites.Outfit）。Part()／Full() 回傳原生 75×75 點陣。
    /// </summary>
    public class OutfitBuilder
    {
        public const int N = 75;
        public const int CharH = 70;
        public const int FeetY = 73;
        public const string Legs = "腿";
        public const string Face = "臉";

        public static readonly string[] Views = { "front", "fr", "right", "br", "back", "bl", "left", "fl" };

        class Eyes
        {
            public bool[] Mask;
            public float[] Skin;
        }

        readonly Dictionary<string, List<(string name, RgbaImage img)>> layers;
        public readonly Dictionary<string, (double x0, double y0, double x1, double y1, double k)> boxes = new Dictionary<string, (double, double, double, double, double)>();
        readonly Dictionary<string, Eyes> eyes = new Dictionary<string, Eyes>();
        readonly Dictionary<string, RgbaImage> cache = new Dictionary<string, RgbaImage>();
        public readonly Palette Pal;

        /// <param name="rawLayers">視角 → 由下往上的圖層（原始解析度、未去白邊）</param>
        public OutfitBuilder(Dictionary<string, List<(string name, RgbaImage img)>> rawLayers)
        {
            layers = new Dictionary<string, List<(string, RgbaImage)>>();
            foreach (var kv in rawLayers)
            {
                var list = kv.Value.Select(t => (t.name, PixelArt.CleanFringe(t.img, deep: t.name == Legs))).ToList();
                layers[kv.Key] = list;
                var first = list[0].Item2;
                var full = new RgbaImage(first.W, first.H);
                foreach (var (_, a) in list)
                    for (int i = 0; i < full.P.Length; i++)
                        full.P[i] = Math.Max(full.P[i], a.P[i]);
                PixelArt.AlphaBBox(full, 40, out int x0, out int y0, out int x1, out int y1);
                var legs = list.FirstOrDefault(t => t.Item1 == Legs).Item2;
                double cx;
                if (legs != null)
                {
                    PixelArt.AlphaBBox(legs, 40, out int lx0, out _, out int lx1, out _);
                    cx = (lx0 + lx1) / 2.0;
                }
                else cx = (x0 + x1) / 2.0;
                double k = (double)CharH / (y1 - y0);
                double bx0 = cx - (N / 2.0) / k;
                double by0 = y1 - FeetY / k;
                boxes[kv.Key] = (bx0, by0, bx0 + N / k, by0 + N / k, k);
            }
            foreach (var v in layers.Keys) eyes[v] = FindEyes(v);
            var raws = new List<RgbaImage>();
            foreach (var v in new[] { "front", "right", "back" })
            {
                var b = boxes[v];
                raws.Add(PixelArt.Pixelate(Upper(v, 0, 0, false), b.x0, b.y0, b.x1, b.y1, N, N));
            }
            var fb = boxes["front"];
            raws.Add(PixelArt.Pixelate(Layer("front", Legs), fb.x0, fb.y0, fb.x1, fb.y1, N, N));
            Pal = Palette.FromImages(raws, 44);
        }

        RgbaImage Layer(string view, string name) => layers[view].FirstOrDefault(t => t.Item1 == name).Item2;

        public bool HasEyes(string view) => eyes.TryGetValue(view, out var e) && e != null;

        static void Rgb(RgbaImage a, int i, out float r, out float g, out float b)
        {
            r = a.P[i * 4];
            g = a.P[i * 4 + 1];
            b = a.P[i * 4 + 2];
        }

        static float Median(List<float> v)
        {
            v.Sort();
            int n = v.Count;
            return n % 2 == 1 ? v[n / 2] : (v[n / 2 - 1] + v[n / 2]) / 2f;
        }

        /// <summary>臉圖層裡的眼睛：不是膚色、也不是腮紅的像素（偏藍綠或很暗）。</summary>
        Eyes FindEyes(string view)
        {
            var face = Layer(view, Face);
            if (face == null) return null;
            int w = face.W, h = face.H, n = w * h;
            var a = new bool[n];
            int cntA = 0;
            for (int i = 0; i < n; i++) if (a[i] = face.P[i * 4 + 3] > 200) cntA++;
            if (cntA < 50) return null;
            var sr = new List<float>();
            var sg = new List<float>();
            var sb = new List<float>();
            var skinlike = new bool[n];
            for (int i = 0; i < n; i++)
            {
                Rgb(face, i, out float r, out float g, out float b);
                bool warm = r >= g && r >= b - 4;
                float L = PixelArt.Lum(r / 255f, g / 255f, b / 255f);
                skinlike[i] = warm && L > 0.62f;
                if (a[i] && warm && L > 0.8f) { sr.Add(r); sg.Add(g); sb.Add(b); }
            }
            var skin = sr.Count > 0 ? new[] { Median(sr), Median(sg), Median(sb) } : new[] { 255f, 230f, 220f };
            PixelArt.AlphaBBox(face, 40, out int fx0, out int fy0, out int fx1, out int fy1);
            int fh = fy1 - fy0;
            int band0 = fy0 + (int)(fh * 0.3), band1 = fy0 + (int)(fh * 0.85);
            var iris = new bool[n];
            for (int y = Math.Max(0, band0); y < Math.Min(h, band1); y++)
                for (int x = fx0; x < fx1; x++)
                {
                    int i = y * w + x;
                    Rgb(face, i, out float r, out float g, out float b);
                    iris[i] = a[i] && g - r > 45 && b - r > 35;
                }
            var lab = PixelArt.Label(PixelArt.Dilate(iris, w, h), w, h, out int nl);
            if (nl == 0) return null;
            var sizes = new int[nl + 1];
            for (int i = 0; i < n; i++) sizes[lab[i]]++;
            // 由大到小（同大小時 numpy argsort 反轉後，編號大的在前）
            var order = Enumerable.Range(1, nl).OrderBy(i => sizes[i]).ThenBy(i => i).Reverse().ToList();
            var m = new bool[n];
            foreach (int li in order.Take(2))
            {
                if (sizes[li] < sizes[order[0]] * 0.25 || sizes[li] < 40) continue;
                int xmin = int.MaxValue, xmax = int.MinValue, ymin = int.MaxValue, ymax = int.MinValue;
                for (int i = 0; i < n; i++)
                {
                    if (lab[i] != li) continue;
                    int x = i % w, y = i / w;
                    xmin = Math.Min(xmin, x); xmax = Math.Max(xmax, x);
                    ymin = Math.Min(ymin, y); ymax = Math.Max(ymax, y);
                }
                int ew = xmax - xmin, eh = ymax - ymin;
                int x0 = (int)(xmin - ew * 0.25), x1 = (int)(xmax + ew * 0.25);
                int y0 = (int)(ymin - eh * 0.45), y1 = (int)(ymax + eh * 0.15);
                for (int y = Math.Max(0, y0); y < Math.Min(h, y1); y++)
                    for (int x = Math.Max(0, x0); x < Math.Min(w, x1); x++)
                    {
                        int i = y * w + x;
                        if (a[i] && !skinlike[i]) m[i] = true;
                    }
            }
            if (m.Count(v => v) < 30) return null;
            var md = PixelArt.Dilate(m, w, h);
            for (int i = 0; i < n; i++) md[i] &= a[i];
            return new Eyes { Mask = md, Skin = skin };
        }

        /// <summary>身體 + 臉 + 頭髮（來源解析度），眼睛依 ex/ey（原生點數）位移，或閉眼。</summary>
        public RgbaImage Upper(string view, int ex, int ey, bool blink)
        {
            var list = layers[view];
            var o = new RgbaImage(list[0].Item2.W, list[0].Item2.H);
            double k = boxes[view].k;
            foreach (var (name, img) in list)
            {
                if (name == Legs) continue;
                var a = img;
                if (name == Face && HasEyes(view) && (ex != 0 || ey != 0 || blink))
                    a = MoveEyes(img, view, ex / k, ey / k, blink);
                PixelArt.AlphaComposite(o, a);
            }
            return o;
        }

        RgbaImage MoveEyes(RgbaImage face, string view, double dx, double dy, bool blink)
        {
            var e = eyes[view];
            var m = e.Mask;
            int w = face.W, h = face.H, n = w * h;
            if (blink)
            {
                var f = face.Clone();
                for (int i = 0; i < n; i++)
                    if (m[i])
                        for (int c = 0; c < 3; c++) f.P[i * 4 + c] = (byte)e.Skin[c];
                // 每隻眼睛畫一條細細的、往下彎的短線（約眼睛寬度的一半）
                var lab = PixelArt.Label(m, w, h, out int nl);
                for (int li = 1; li <= nl; li++)
                {
                    int xmin = int.MaxValue, xmax = int.MinValue, ymin = int.MaxValue, ymax = int.MinValue, cnt = 0;
                    for (int i = 0; i < n; i++)
                    {
                        if (lab[i] != li) continue;
                        cnt++;
                        int x = i % w, y = i / w;
                        xmin = Math.Min(xmin, x); xmax = Math.Max(xmax, x);
                        ymin = Math.Min(ymin, y); ymax = Math.Max(ymax, y);
                    }
                    if (cnt < 40) continue;
                    double cx = (xmin + xmax) / 2.0;
                    double half = (xmax - xmin) * 0.27;
                    double yl = ymin + (ymax - ymin) * 0.6;
                    for (int x = (int)(cx - half); x <= (int)(cx + half); x++)
                    {
                        double u = (x - cx) / Math.Max(half, 1);
                        int y = PixelArt.PyRound(yl + 3 * (1 - u * u));
                        for (int yy = y - 1; yy < y + 2; yy++)
                            if (yy >= 0 && yy < h && x >= 0 && x < w) f.Set(x, yy, 78, 92, 94, 255);
                    }
                }
                return f;
            }
            // 只移動虹膜：睫毛、眼線不動；虹膜原本的位置補成眼白，移動後的虹膜只畫在眼白範圍內
            var g2 = face.Clone();
            var dark = new bool[n];
            var irisRaw = new bool[n];
            var notDark = new bool[n];
            var L = new float[n];
            for (int i = 0; i < n; i++)
            {
                Rgb(face, i, out float r, out float g, out float b);
                L[i] = PixelArt.Lum(r / 255f, g / 255f, b / 255f);
                dark[i] = m[i] && L[i] < 0.5f;
                irisRaw[i] = m[i] && g - r > 40 && b - r > 30;
                notDark[i] = m[i] && !dark[i];
            }
            var iris = PixelArt.FillHolesMask(irisRaw, w, h);
            var ballF = PixelArt.FillHolesMask(notDark, w, h);
            var ball = new bool[n];
            for (int i = 0; i < n; i++)
            {
                iris[i] &= m[i];
                ball[i] = (ballF[i] && m[i] && !dark[i]) || iris[i];
            }
            var wr = new List<float>();
            var wg = new List<float>();
            var wb = new List<float>();
            for (int i = 0; i < n; i++)
                if (ball[i] && !iris[i] && L[i] > 0.8f)
                {
                    Rgb(face, i, out float r, out float g, out float b);
                    wr.Add(r); wg.Add(g); wb.Add(b);
                }
            var white = wr.Count > 0 ? new[] { Median(wr), Median(wg), Median(wb) } : new[] { 240f, 248f, 246f };
            for (int i = 0; i < n; i++)
                if (iris[i])
                    for (int c = 0; c < 3; c++) g2.P[i * 4 + c] = (byte)white[c];
            int ix = PixelArt.PyRound(dx * 0.8), iy = PixelArt.PyRound(dy * 0.6);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    int sy = ((y - iy) % h + h) % h, sx = ((x - ix) % w + w) % w;
                    int j = sy * w + sx;
                    if (iris[j] && (ball[i] || iris[i]))
                        Buffer.BlockCopy(face.P, j * 4, g2.P, i * 4, 4);
                }
            for (int i = 0; i < n; i++)
                if (dark[i]) Buffer.BlockCopy(face.P, i * 4, g2.P, i * 4, 4);   // 睫毛蓋在最上面
            return g2;
        }

        public RgbaImage Part(string view, string kind, int ex = 0, int ey = 0, bool blink = false)
        {
            string key = $"{view}|{kind}|{ex}|{ey}|{blink}";
            if (cache.TryGetValue(key, out var hit)) return hit;
            var b = boxes[view];
            RgbaImage src;
            if (kind == "legs")
            {
                src = Layer(view, Legs);
                if (src == null) return cache[key] = new RgbaImage(N, N);
            }
            else src = Upper(view, ex, ey, blink);
            return cache[key] = PixelArt.Finish(PixelArt.Pixelate(src, b.x0, b.y0, b.x1, b.y1, N, N), Pal);
        }

        /// <summary>整個人（腿＋上半身），原生 75×75。</summary>
        public RgbaImage Full(string view, int ex = 0, int ey = 0, bool blink = false)
        {
            string key = $"{view}|full|{ex}|{ey}|{blink}";
            if (cache.TryGetValue(key, out var hit)) return hit;
            var c = new RgbaImage(N, N);
            PixelArt.Paste(c, Part(view, "legs"), 0, 0);
            PixelArt.Paste(c, Part(view, "upper", ex, ey, blink), 0, 0);
            return cache[key] = PixelArt.FillHoles(c);
        }

        // ------------------------------------------------------------ 甜點屋的半身立繪
        public const int PortraitW = 82, PortraitH = 78;

        /// <summary>
        /// RPG 半身立繪：直接從原圖（正面，頭到腰）點陣化成 82×78，比 75 格的小人清楚很多。
        /// 眼睛一樣可以看上下左右、閉眼。
        /// </summary>
        public RgbaImage Portrait(int ex = 0, int ey = 0, bool blink = false)
        {
            string key = $"portrait|{ex}|{ey}|{blink}";
            if (cache.TryGetValue(key, out var hit)) return hit;
            const string view = "front";
            var list = layers[view];
            var all = new RgbaImage(list[0].Item2.W, list[0].Item2.H);
            foreach (var (_, a) in list)
                for (int i = 0; i < all.P.Length; i++) all.P[i] = Math.Max(all.P[i], a.P[i]);
            PixelArt.AlphaBBox(all, 40, out int x0, out int y0, out int x1, out int y1);
            double h = (y1 - y0) * 0.58;                      // 頭到腰
            double w = h * PortraitW / PortraitH;
            var b = boxes[view];
            double cx = (b.x0 + b.x1) / 2;                     // 跟小人一樣以腿的中心置中
            // 眼睛位移：小人是 1 格，立繪放大後一樣移動同樣的原圖距離
            var src = Upper(view, ex, ey, blink);
            var legs = Layer(view, Legs);
            if (legs != null)
            {
                var withLegs = legs.Clone();
                PixelArt.AlphaComposite(withLegs, src);
                src = withLegs;
            }
            var raw = PixelArt.Pixelate(src, cx - w / 2, y0 - h * 0.03, cx + w / 2, y0 - h * 0.03 + h, PortraitW, PortraitH);
            return cache[key] = PixelArt.Finish(raw, Pal);
        }

        // ------------------------------------------------------------ 小狸貓
        public const int TanukiH = 32;

        public static Palette TanukiPalette(RgbaImage frontRaw)
        {
            var a = PixelArt.CleanFringe(frontRaw);
            PixelArt.AlphaBBox(a, 40, out int x0, out int y0, out int x1, out int y1);
            return Palette.FromImages(new[] { PixelArt.Pixelate(a, x0, y0, x1, y1, 40, 40) }, 20);
        }

        /// <summary>
        /// 程式圖示：只有小狸貓的頭（下巴以下切掉），置中點陣化成 size×size，再用最近鄰放大 scale 倍。
        /// </summary>
        public static RgbaImage TanukiHead(RgbaImage raw, Palette pal, int size = 32, int scale = 4)
        {
            var a = PixelArt.CleanFringe(raw);
            PixelArt.AlphaBBox(a, 40, out int x0, out int y0, out int x1, out int y1);
            int chin = y0 + (int)((y1 - y0) * 0.585);   // 下巴（蝴蝶結上面）
            for (int y = chin; y < a.H; y++)
                for (int x = 0; x < a.W; x++) a.P[(y * a.W + x) * 4 + 3] = 0;
            PixelArt.AlphaBBox(a, 40, out x0, out y0, out x1, out y1);
            double side = Math.Max(x1 - x0, y1 - y0) * size / (size - 2.0);   // 四邊各留一格給外框
            double cx = (x0 + x1) / 2.0, cy = (y0 + y1) / 2.0;
            var icon = PixelArt.Finish(PixelArt.Pixelate(a, cx - side / 2, cy - side / 2, cx + side / 2, cy + side / 2, size, size), pal);
            var big = new RgbaImage(size * scale, size * scale);
            for (int y = 0; y < big.H; y++)
                for (int x = 0; x < big.W; x++)
                    Buffer.BlockCopy(icon.P, ((y / scale) * size + x / scale) * 4, big.P, (y * big.W + x) * 4, 4);
            return big;
        }

        public static RgbaImage Tanuki(RgbaImage raw, Palette pal, int h = TanukiH)
        {
            var a = PixelArt.CleanFringe(raw);
            PixelArt.AlphaBBox(a, 40, out int x0, out int y0, out int x1, out int y1);
            double k = (h - 2.0) / (y1 - y0);
            int w = (int)Math.Ceiling((x1 - x0) * k) + 4;
            double cx = (x0 + x1) / 2.0;
            var res = PixelArt.Pixelate(a, cx - (w / 2.0) / k, y1 - (h - 1) / k, cx + (w / 2.0) / k, y1 + 1 / k, w, h);
            return PixelArt.Finish(res, pal);
        }
    }
}
