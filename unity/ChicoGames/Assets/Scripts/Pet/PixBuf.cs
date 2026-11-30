using System;
using System.Collections.Generic;
using UnityEngine;

namespace Chico.Pet
{
    /// <summary>執行時的點陣圖：Color32 陣列，由上往下存（跟 Python 的 numpy 陣列同順序）。</summary>
    public class PixBuf
    {
        public readonly int W, H;
        public readonly Color32[] C;

        public PixBuf(int w, int h)
        {
            W = w;
            H = h;
            C = new Color32[w * h];
        }

        public PixBuf Clone()
        {
            var b = new PixBuf(W, H);
            Array.Copy(C, b.C, C.Length);
            return b;
        }

        public Color32 this[int x, int y]
        {
            get => C[y * W + x];
            set => C[y * W + x] = value;
        }

        static readonly Dictionary<string, PixBuf> cache = new Dictionary<string, PixBuf>();

        /// <summary>讀 Resources/Pixel/ 底下的圖（需要可讀取，PixelImport 會設定）。找不到回傳 null。</summary>
        public static PixBuf Load(string path)
        {
            if (cache.TryGetValue(path, out var hit)) return hit;
            var tex = Resources.Load<Texture2D>("Pixel/" + path);
            PixBuf b = null;
            if (tex != null)
            {
                var px = tex.GetPixels32();
                b = new PixBuf(tex.width, tex.height);
                for (int y = 0; y < tex.height; y++)
                    Array.Copy(px, (tex.height - 1 - y) * tex.width, b.C, y * tex.width, tex.width);
            }
            cache[path] = b;
            return b;
        }

        /// <summary>從字元圖案建立點陣圖（'.' 是透明）。</summary>
        public static PixBuf Pattern(string[] rows, Dictionary<char, Color32> cols)
        {
            int w = 0;
            foreach (var r in rows) w = Math.Max(w, r.Length);
            var b = new PixBuf(w, rows.Length);
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                    if (rows[y][x] != '.' && cols.TryGetValue(rows[y][x], out var c)) b[x, y] = c;
            return b;
        }

        /// <summary>PIL 的 paste(spr, (x, y), spr)：用 alpha 當遮罩混合（四個通道都混）。</summary>
        public void PasteMasked(PixBuf spr, int x, int y)
        {
            for (int sy = 0; sy < spr.H; sy++)
            {
                int Y = y + sy;
                if (Y < 0 || Y >= H) continue;
                for (int sx = 0; sx < spr.W; sx++)
                {
                    int X = x + sx;
                    if (X < 0 || X >= W) continue;
                    var s = spr.C[sy * spr.W + sx];
                    if (s.a == 0) continue;
                    if (s.a == 255) { C[Y * W + X] = s; continue; }
                    var d = C[Y * W + X];
                    int a = s.a;
                    C[Y * W + X] = new Color32(
                        (byte)((s.r * a + d.r * (255 - a) + 127) / 255),
                        (byte)((s.g * a + d.g * (255 - a) + 127) / 255),
                        (byte)((s.b * a + d.b * (255 - a) + 127) / 255),
                        (byte)((s.a * a + d.a * (255 - a) + 127) / 255));
                }
            }
        }

        /// <summary>上傳到貼圖（Unity 貼圖由下往上，所以要翻轉）。</summary>
        public void Upload(Texture2D tex, Color32[] scratch)
        {
            for (int y = 0; y < H; y++)
                Array.Copy(C, y * W, scratch, (H - 1 - y) * W, W);
            tex.SetPixels32(scratch);
            tex.Apply(false);
        }
    }

    /// <summary>粒子、音符等小點陣圖（對應 Python 的 PARTICLES）。</summary>
    public static class Particles
    {
        static readonly Color32 Outline = new Color32(38, 46, 48, 255);

        static readonly Dictionary<char, Color32> PC = new Dictionary<char, Color32>
        {
            { 'o', Outline },
            { 'W', new Color32(255, 255, 255, 255) },
            { 'b', new Color32(176, 214, 244, 255) },
            { 'i', new Color32(214, 236, 255, 110) },
            { 'z', new Color32(226, 226, 255, 255) },
            { 'h', new Color32(255, 150, 182, 255) },
            { 's', new Color32(255, 248, 206, 255) },
            { 'd', new Color32(150, 200, 255, 255) },
            { 'u', new Color32(178, 172, 168, 255) },
            { 'r', new Color32(206, 164, 116, 255) },
        };

        static readonly Dictionary<char, Color32> Note = new Dictionary<char, Color32>
        {
            { 'n', new Color32(120, 214, 140, 255) },   // 綠色音符
            { 'o', new Color32(36, 120, 72, 255) },
        };

        static Dictionary<string, PixBuf> all;

        public static PixBuf Get(string kind)
        {
            if (all == null)
            {
                all = new Dictionary<string, PixBuf>
                {
                    { "bubble", PixBuf.Pattern(new[] { ".bbb.", "bWiib", "biiib", "biiib", ".bbb." }, new Dictionary<char, Color32>(PC) { ['W'] = new Color32(255, 255, 255, 230) }) },
                    { "z", PixBuf.Pattern(new[] { "zzzz", "..z.", ".z..", "zzzz" }, PC) },
                    { "crumb", PixBuf.Pattern(new[] { "r" }, PC) },
                    { "drop", PixBuf.Pattern(new[] { "d", "d" }, PC) },
                    { "spark", PixBuf.Pattern(new[] { ".s.", "sss", ".s." }, PC) },
                    { "dust", PixBuf.Pattern(new[] { "uu", "uu" }, PC) },
                    { "heart", PixBuf.Pattern(new[] { ".h.h.", "hhhhh", ".hhh.", "..h.." }, PC) },
                    { "note", PixBuf.Pattern(new[] { "..oooo", "..onno", "..on.o", "..on..", "oonn..", "onnn..", ".oo..." }, Note) },
                    { "note2", PixBuf.Pattern(new[] { "...oo.", "...ono", "...on.", "...on.", ".oonn.", "onnnn.", ".ooo.." }, Note) },
                };
            }
            return all.TryGetValue(kind, out var b) ? b : all["spark"];
        }
    }
}
