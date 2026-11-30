using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Chico.Pet
{
    /// <summary>
    /// 地上的零食：她邊走邊扔，點一下收掉，10 分鐘後消失。存在 snacks.json（跟 Python 版同格式）。
    /// </summary>
    public class SnackField
    {
        public const int MaxSnacks = 15;
        public const double LifeS = 600.0;
        public const int Display = 20;   // 最長邊 20px

        public class Item
        {
            public double X, Y, Vx, Vy, T0;
            public string Kind;
            public bool Bounced;
            public Texture2D Tex;
            public int W, H;
        }

        public readonly List<Item> Items = new List<Item>();
        readonly string path;
        readonly Func<double, double, Work> workFn;
        readonly System.Random rng = new System.Random();

        static double Now => (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        static readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();

        public SnackField(string path, Func<double, double, Work> workFn)
        {
            this.path = path;
            this.workFn = workFn;
            try
            {
                var inv = CultureInfo.InvariantCulture;
                foreach (Match m in Regex.Matches(File.ReadAllText(path), "\\{[^}]*\\}"))
                {
                    string o = m.Value;
                    double Num(string k) => double.Parse(Regex.Match(o, "\"" + k + "\"\\s*:\\s*(-?[0-9.eE+-]+)").Groups[1].Value, inv);
                    string kind = Regex.Match(o, "\"kind\"\\s*:\\s*\"([a-z]+)\"").Groups[1].Value;
                    double t0 = Num("t0");
                    if (Now - t0 < LifeS && Array.IndexOf(Art.SnackKinds, kind) >= 0) Add(Num("x"), Num("y"), 0, 0, kind, t0, false);
                }
            }
            catch (Exception) { }
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var inv = CultureInfo.InvariantCulture;
                var sb = new StringBuilder("[");
                for (int i = 0; i < Items.Count; i++)
                {
                    var it = Items[i];
                    if (i > 0) sb.Append(", ");
                    sb.Append($"{{\"x\": {it.X.ToString("R", inv)}, \"y\": {it.Y.ToString("R", inv)}, \"kind\": \"{it.Kind}\", \"t0\": {it.T0.ToString("R", inv)}}}");
                }
                File.WriteAllText(path, sb.Append("]").ToString());
            }
            catch (Exception) { }
        }

        public void Add(double x, double y, double vx = 0, double vy = 0, string kind = null, double? t0 = null, bool save = true)
        {
            while (Items.Count >= MaxSnacks) Items.RemoveAt(0);
            kind = kind ?? Art.SnackKinds[rng.Next(Art.SnackKinds.Length)];
            var raw = Art.Snack(kind);
            double k = (double)Display / Math.Max(raw.W, raw.H);
            if (!texCache.TryGetValue(kind, out var tex))
            {
                tex = new Texture2D(raw.W, raw.H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                raw.Upload(tex, new Color32[raw.C.Length]);
                texCache[kind] = tex;
            }
            Items.Add(new Item
            {
                X = x, Y = y, Vx = vx, Vy = vy, Kind = kind, T0 = t0 ?? Now, Tex = tex,
                W = Math.Max(1, (int)Math.Round(raw.W * k, MidpointRounding.ToEven)),
                H = Math.Max(1, (int)Math.Round(raw.H * k, MidpointRounding.ToEven)),
            });
            if (save) Save();
        }

        public void Clear()
        {
            Items.Clear();
            Save();
        }

        public void Update(double dt, double g)
        {
            double now = Now;
            bool moved = false;
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                var it = Items[i];
                if (now - it.T0 > LifeS)
                {
                    Items.RemoveAt(i);
                    moved = true;
                    continue;
                }
                var w = workFn(it.X, it.Y - 10);
                if (it.Vy != 0.0 || it.Y < w.B)
                {
                    it.Vy += g * dt;
                    it.X = Math.Min(Math.Max(it.X + it.Vx * dt, w.L + 12), w.R - 12);
                    it.Y += it.Vy * dt;
                    if (it.Y >= w.B)
                    {
                        it.Y = w.B;
                        if (!it.Bounced && it.Vy > 200)
                        {
                            it.Vy = -it.Vy * 0.3;
                            it.Vx *= 0.4;
                            it.Bounced = true;
                        }
                        else
                        {
                            it.Vy = it.Vx = 0.0;
                            moved = true;
                        }
                    }
                }
                else it.Y = w.B;
            }
            if (moved) Save();
        }

        /// <summary>快消失時閃爍。</summary>
        public static bool Hidden(Item it)
        {
            double age = Now - it.T0;
            return LifeS - age < 8 && ((int)(age * 6)) % 2 == 1;
        }

        public Rect ScreenRect(Item it) => new Rect((float)(it.X - it.W / 2.0), (float)(it.Y - it.H), it.W, it.H);

        public Item Hit(int x, int y)
        {
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                var it = Items[i];
                var r = ScreenRect(it);
                if (!r.Contains(new Vector2(x + 0.5f, y + 0.5f))) continue;
                var raw = Art.Snack(it.Kind);
                int px = (int)((x + 0.5f - r.x) * raw.W / it.W), py = (int)((y + 0.5f - r.y) * raw.H / it.H);
                if (px >= 0 && py >= 0 && px < raw.W && py < raw.H && raw[px, py].a > 0) return it;
            }
            return null;
        }

        public void Remove(Item it)
        {
            Items.Remove(it);
            Save();
        }
    }

    /// <summary>玩具箱：小狸貓（可以用滑鼠抓起來丟）。</summary>
    public class ToyBox
    {
        readonly PetBrain pet;
        readonly Func<double, double, Work> workFn;
        readonly Dictionary<string, Texture2D> tex = new Dictionary<string, Texture2D>();
        public Toy Dragging;
        double dragOx, dragOy, lastX, lastY, lastT, vx, vy;

        public ToyBox(PetBrain pet, Func<double, double, Work> workFn)
        {
            this.pet = pet;
            this.workFn = workFn;
        }

        public void Add()
        {
            if (pet.Toys.Count > 0)
            {
                pet.Say("已經拿出來了喔～", 1.2);
                return;
            }
            var w = pet.BaseWork;
            double x = Math.Min(Math.Max(pet.P[0] + (pet.Rng.Next(2) == 0 ? -1 : 1) * 0.8 * pet.U, w.L + 40), w.R - 40);
            pet.Toys.Add(new Toy(x, w.T + 0.3 * (w.B - w.T), pet.Rig.S));
        }

        public void Clear()
        {
            pet.Toys.Clear();
            Dragging = null;
        }

        public void Update(double dt)
        {
            foreach (var t in pet.Toys) t.Step(dt, workFn(t.X, t.Y - 10), pet.G);
        }

        public Texture2D Tex(Toy t)
        {
            string v = t.View;
            if (!tex.TryGetValue(v, out var tx))
            {
                var img = Toy.Img(v);
                tx = new Texture2D(img.W, img.H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                img.Upload(tx, new Color32[img.C.Length]);
                tex[v] = tx;
            }
            return tx;
        }

        public Rect ScreenRect(Toy t)
        {
            var img = Toy.Img(t.View);
            float w = (float)(img.W * t.Scale), h = (float)(img.H * t.Scale);
            return new Rect((float)(t.X - w / 2), (float)(t.Y - h), w, h);
        }

        public Toy Hit(int x, int y)
        {
            foreach (var t in pet.Toys)
            {
                if (t.Carried) continue;
                var r = ScreenRect(t);
                if (!r.Contains(new Vector2(x + 0.5f, y + 0.5f))) continue;
                var img = Toy.Img(t.View);
                int px = (int)((x + 0.5f - r.x) / t.Scale), py = (int)((y + 0.5f - r.y) / t.Scale);
                if (px >= 0 && py >= 0 && px < img.W && py < img.H && img[px, py].a > 0) return t;
            }
            return null;
        }

        public void Press(Toy t, int mx, int my, double now)
        {
            Dragging = t;
            t.Held = true;
            dragOx = t.X - mx;
            dragOy = t.Y - my;
            lastX = mx;
            lastY = my;
            lastT = now;
            vx = vy = 0;
        }

        public void Motion(int mx, int my, double now)
        {
            if (Dragging == null) return;
            double dt = Math.Max(now - lastT, 1e-3);
            vx = 0.6 * vx + 0.4 * (mx - lastX) / dt;
            vy = 0.6 * vy + 0.4 * (my - lastY) / dt;
            lastX = mx;
            lastY = my;
            lastT = now;
            Dragging.X = mx + dragOx;
            Dragging.Y = my + dragOy;
        }

        public void Release()
        {
            if (Dragging == null) return;
            double lim = 5 * pet.U;
            Dragging.Held = false;
            Dragging.Vx = Math.Max(-lim, Math.Min(lim, vx));
            Dragging.Vy = Math.Max(-lim, Math.Min(lim, vy));
            Dragging = null;
        }
    }
}
