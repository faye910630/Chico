using System;
using System.Collections.Generic;
using UnityEngine;

namespace Chico.Pet
{
    /// <summary>
    /// Chico 的點陣視圖組裝（對應 Python 的 Rig）：8 個視角的 75×75 點陣、眼睛位移／閉眼、
    /// 側面走路時前後腳交替，最後以最近鄰的仿射轉換（旋轉、縮放）輸出 134×134 的原生畫格。
    /// 物理用螢幕像素計算，畫格以 s 倍（130/75）放大顯示。
    /// </summary>
    public class ChicoRig
    {
        public const int N = 75;
        public const int Pad = 10;
        public const int Canvas = N + 2 * Pad + 1;   // 96
        public const int WinN = 134;
        public const int ShoulderRow = 38;
        public const int NeckRow = 37;
        public const int CenterY = 38;
        public const int FeetY = 74;
        public const int HeadY = 2;
        public const float Display = 130f;

        public readonly double S;    // 顯示倍率 130/75
        public readonly double U;    // 一個「角色高度」（螢幕像素）
        public readonly double Df, Dh, Hw;
        public readonly int W;       // 螢幕上畫格大小
        readonly double cx, cy;      // 原生畫布上的旋轉中心

        public readonly int Outfit;
        readonly string dir;
        readonly Dictionary<string, PixBuf> views = new Dictionary<string, PixBuf>();
        readonly Dictionary<string, PixBuf> eyeCache = new Dictionary<string, PixBuf>();
        readonly Dictionary<string, Legs> legs = new Dictionary<string, Legs>();

        class Legs
        {
            public PixBuf Base, Leg, Back;
            public int Top, Bot, Facing;
        }

        /// <summary>視圖 id → PSD 視角（top／bottom 是前空翻時的頭頂、腳底，借用正面、背面）。</summary>
        public static string Cv(string view) => view == "top" ? "front" : view == "bottom" ? "back" : view;

        public ChicoRig(int outfit)
        {
            S = Display / N;
            U = N * S;
            cx = Canvas / 2.0;
            cy = Pad + CenterY;
            Df = (FeetY - CenterY) * S;
            Dh = (CenterY - HeadY) * S;
            Hw = 0.28 * U;
            W = (int)Math.Round(WinN * S, MidpointRounding.ToEven);
            Outfit = outfit;
            dir = "outfit" + outfit + "/";
            if (PixBuf.Load(dir + "full_front") == null) dir = "outfit0/";
            foreach (var v in new[] { "front", "fr", "right", "br", "back", "bl", "left", "fl", "top", "bottom" })
                views[v] = ToCanvas(PixBuf.Load(dir + "full_" + Cv(v)) ?? new PixBuf(N, N));
            foreach (var v in new[] { "left", "right" })
            {
                var leg = ToCanvas(PixBuf.Load(dir + "legs_" + v) ?? new PixBuf(N, N));
                var bas = ToCanvas(PixBuf.Load(dir + "upper_" + v) ?? new PixBuf(N, N));
                int top = -1, bot = -1;
                for (int y = 0; y < Canvas; y++)
                    for (int x = 0; x < Canvas; x++)
                        if (leg[x, y].a > 0)
                        {
                            if (top < 0) top = y;
                            bot = y;
                            break;
                        }
                if (top < 0) { top = Pad + N - 20; bot = Pad + N - 1; }
                var back = leg.Clone();
                for (int i = 0; i < back.C.Length; i++)
                {
                    var c = back.C[i];
                    if (c.a > 0 && !(c.r == 38 && c.g == 46 && c.b == 48))
                        back.C[i] = new Color32((byte)(c.r * 0.72), (byte)(c.g * 0.72), (byte)(c.b * 0.72), c.a);
                }
                legs[v] = new Legs { Base = bas, Leg = leg, Back = back, Top = top, Bot = bot, Facing = v == "right" ? 1 : -1 };
            }
        }

        static PixBuf ToCanvas(PixBuf a)
        {
            var c = new PixBuf(Canvas, Canvas);
            for (int y = 0; y < a.H && y + Pad < Canvas; y++)
                Array.Copy(a.C, y * a.W, c.C, (y + Pad) * Canvas + Pad, Math.Min(a.W, Canvas - Pad));
            return c;
        }

        public bool HasLegs(string view) => legs.ContainsKey(view);

        /// <summary>正面／斜側時眼睛往滑鼠方向看（整數點位移），或閉眼。</summary>
        PixBuf EyeView(string view, int ex, int ey, bool blink)
        {
            string cv = Cv(view);
            if (PixBuf.Load(dir + "blink_" + cv) == null) return views[view];   // 這個視角沒有眼睛
            if (cv != "front" && cv != "fl" && cv != "fr") ex = ey = 0;
            string name = blink ? "blink_" + cv : (ex == 0 && ey == 0 ? "full_" + cv : $"eyes_{cv}_{ex}_{ey}");
            if (!eyeCache.TryGetValue(name, out var b))
            {
                var src = PixBuf.Load(dir + name);
                b = src != null ? ToCanvas(src) : views[view];
                eyeCache[name] = b;
            }
            return b;
        }

        static int PyRound(double v) => (int)Math.Round(v, MidpointRounding.ToEven);

        /// <summary>前後腳交替：以髖部為軸做像素剪切，往前擺的那隻腳抬起 1~2 格。</summary>
        PixBuf ComposeWalk(string view, double phase, double stride)
        {
            var L = legs[view];
            var o = new PixBuf(Canvas, Canvas);
            int h = Math.Max(L.Bot - L.Top, 1);
            foreach (var (img, sgn) in new[] { (L.Back, -1), (L.Leg, 1) })
            {
                double swing = sgn * stride * Math.Sin(phase) * L.Facing;
                int lift = PyRound(Math.Max(0.0, sgn * Math.Cos(phase)) * 1.6);
                for (int y = L.Top; y <= L.Bot; y++)
                {
                    int dy = y - lift;
                    if (dy < 0 || dy >= Canvas) continue;
                    int shift = PyRound(swing * (y - L.Top) / h);
                    for (int x = 0; x < Canvas; x++)
                    {
                        var c = img[x, y];
                        if (c.a == 0) continue;
                        int dx = x + shift;
                        if (dx >= 0 && dx < Canvas) o[dx, dy] = c;
                    }
                }
            }
            for (int i = 0; i < o.C.Length; i++)
                if (L.Base.C[i].a > 0) o.C[i] = L.Base.C[i];
            return o;
        }

        public struct Params
        {
            public string HeadView;
            public double Gait, Stride;
            public int Ex, Ey;
            public bool Blink;
        }

        /// <summary>輸出 WinN×WinN 的原生畫格（最近鄰仿射，跟 PIL 的 Image.transform 一樣取樣）。</summary>
        public PixBuf Render(string view, Params p, double rot, double sx, double sy, PixBuf into)
        {
            if (p.HeadView != null && view == "front") view = p.HeadView;
            PixBuf arr = views[view];
            if (p.Stride > 0 && legs.ContainsKey(view)) arr = ComposeWalk(view, p.Gait, p.Stride);
            else if (p.Ex != 0 || p.Ey != 0 || p.Blink) arr = EyeView(view, p.Ex, p.Ey, p.Blink);
            double r = rot * Math.PI / 180.0;
            double c = Math.Cos(r), s = Math.Sin(r);
            if (Math.Abs(c) < 1e-9) c = 0.0;
            if (Math.Abs(s) < 1e-9) s = 0.0;
            sx = Math.Max(sx, 0.05);
            sy = Math.Max(sy, 0.05);
            double wc = WinN / 2.0;
            double a = c / sx, b = s / sx, d = -s / sy, e = c / sy;
            double a2 = cx - a * wc - b * wc, a5 = cy - d * wc - e * wc;
            var o = into ?? new PixBuf(WinN, WinN);
            Array.Clear(o.C, 0, o.C.Length);
            // PIL：取樣點在像素中心，座標小於 0 視為超出
            double xo = a2 + b * 0.5 + a * 0.5, yo = a5 + e * 0.5 + d * 0.5;
            for (int y = 0; y < WinN; y++)
            {
                double xx = xo, yy = yo;
                for (int x = 0; x < WinN; x++)
                {
                    if (xx >= 0 && yy >= 0)
                    {
                        int xi = (int)xx, yi = (int)yy;
                        if (xi < Canvas && yi < Canvas) o.C[y * WinN + x] = arr.C[yi * Canvas + xi];
                    }
                    xx += a;
                    yy += d;
                }
                xo += b;
                yo += e;
            }
            return o;
        }
    }
}
