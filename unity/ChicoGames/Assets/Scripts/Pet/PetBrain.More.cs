using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Chico.Pet
{
    /// <summary>小狸貓玩具（可以拖、會彈、會滾）。座標是底部中央（螢幕座標）。</summary>
    public class Toy
    {
        public static readonly string[] SpinOrder = { "front", "fr", "right", "br", "back", "bl", "left", "fl" };
        public double X, Y, Vx, Vy, Angle, Spin;
        public bool Held, Carried;
        public readonly double Scale;

        public Toy(double x, double y, double scale)
        {
            X = x;
            Y = y;
            Scale = scale;
        }

        public static PixBuf Img(string view) => PixBuf.Load("tanuki_" + view) ?? PixBuf.Load("tanuki") ?? new PixBuf(1, 1);
        public string View => SpinOrder[((int)Math.Round(Angle, MidpointRounding.ToEven) % 8 + 8) % 8];
        public PixBuf Image => Img(View);
        public int W => Img("front").W;
        public int H => Img("front").H;
        public bool Grounded(double floor) => Y >= floor - 1 && Math.Abs(Vy) < 1;

        public void Step(double dt, Work work, double g)
        {
            if (Held || Carried)
            {
                Vx = Vy = 0.0;
                return;
            }
            double hw = W * Scale / 2;
            Vy += g * dt;
            X += Vx * dt;
            Y += Vy * dt;
            if (X < work.L + hw) { X = work.L + hw; Vx = Math.Abs(Vx) * 0.7; }
            else if (X > work.R - hw) { X = work.R - hw; Vx = -Math.Abs(Vx) * 0.7; }
            if (Y - H * Scale < work.T) { Y = work.T + H * Scale; Vy = Math.Abs(Vy) * 0.5; }
            Angle += Spin * dt;
            if (Y >= work.B)
            {
                Y = work.B;
                Vy = Vy > 90 ? -Vy * 0.3 : 0.0;
                Vx *= Math.Max(0.0, 1 - 6.0 * dt);
                Spin *= Math.Max(0.0, 1 - 8.0 * dt);
                if (Math.Abs(Vx) < 3) Vx = 0.0;
                if (Math.Abs(Spin) < 0.5)   // 停下來後慢慢轉回正面
                {
                    Spin = 0.0;
                    double target = Math.Round(Angle / 8, MidpointRounding.ToEven) * 8;
                    Angle += (target - Angle) * Math.Min(1.0, dt * 6);
                }
            }
        }
    }

    public partial class PetBrain
    {
        // ---------------------------------------------------------- 視窗平台
        void UpdatePlatform()
        {
            BaseWork = workFn(P[0], P[1]);
            Work = BaseWork;
            if (Plat == null) return;
            var rect = WinRectFn?.Invoke(Plat.Hwnd);
            var bw = BaseWork;
            if (rect == null || rect.Value.Right - rect.Value.Left < 0.6 * U || rect.Value.Top < bw.T + 0.3 * U ||
                rect.Value.Top > bw.B - 0.3 * U)
            {
                Plat = null;
                if (!Dragging)
                {
                    Say("哇！", 1.0);
                    Run(ActIdle(0.3, false));   // Chain 會先讓她掉下來
                }
                return;
            }
            var r = rect.Value;
            int dx = r.Left - Plat.Rect.Left, dy = r.Top - Plat.Rect.Top;
            if (!Dragging)
            {
                P[0] += dx;
                lastP[0] += dx;
                lastP[1] += dy;
            }
            Plat.Rect = r;
            Work = new Work(r.Left, bw.T, r.Right, r.Top);
        }

        public bool OnPlatform => Plat != null;

        // ---------------------------------------------------------- 被子
        /// <summary>湖水綠被子：沿著她露出床墊的身體輪廓往上多蓋 2 格，從頸部蓋到床尾，只露出頭。</summary>
        void DrawQuilt(PixBuf a, int mat)
        {
            int N = ChicoRig.WinN;
            double s = Rig.S, half = N / 2.0;
            double bedLeft = ((bedX ?? P[0]) - P[0]) / s + half - 39;
            int x0 = PyRound(bedLeft + 38), x1 = PyRound(bedLeft + 72);
            mat = Math.Min(Math.Max(mat, 1), N - 5);
            var tops = new SortedDictionary<int, int>();
            for (int x = Math.Max(x0, 0); x <= Math.Min(x1, N - 1); x++)
            {
                int top = mat - 3;
                for (int y = 0; y < mat; y++)
                    if (a[x, y].a > 0) { top = y; break; }
                tops[x] = top;
            }
            var xs = new List<int>(tops.Keys);
            if (xs.Count == 0) return;
            var hi = new Dictionary<int, int>();
            var avg = new Dictionary<int, double>();
            foreach (int x in xs)
            {
                int m = int.MaxValue;
                foreach (int k in xs) if (Math.Abs(k - x) <= 3) m = Math.Min(m, tops[k]);
                hi[x] = m;
            }
            foreach (int x in xs)
            {
                double sum = 0;
                int n = 0;
                foreach (int k in xs) if (Math.Abs(k - x) <= 3) { sum += hi[k]; n++; }
                avg[x] = sum / n;
            }
            double f = quiltFrac;
            var sm = new Dictionary<int, int>();
            foreach (int x in xs) sm[x] = PyRound(mat - (mat - (Math.Min(avg[x], hi[x]) - 2)) * f);
            var quilt = Draw.C(150, 222, 206);
            var quiltD = Draw.C(112, 192, 180);
            var quiltL = Draw.C(204, 244, 234);
            var line = Draw.C(34, 92, 96);
            void Set(int x, int y, Color32 c)
            {
                if (x >= 0 && y >= 0 && x < N && y < N) a[x, y] = c;
            }
            for (int i = 0; i < xs.Count; i++)
            {
                int x = xs[i], top = Math.Max(sm[x], 0);
                for (int y = top; y < mat + 4; y++) Set(x, y, quilt);
                Set(x, top, line);
                Set(x, mat + 4, line);
                if (x % 2 == 0) Set(x, mat + 2, quiltD);
                if (i < 3) for (int y = top + 1; y < mat + 3; y++) Set(x, y, quiltL);   // 翻折的被緣
            }
            for (int y = Math.Max(sm[xs[0]], 0); y < mat + 5; y++) Set(xs[0], y, line);
            for (int y = Math.Max(sm[xs[xs.Count - 1]], 0); y < mat + 5; y++) Set(xs[xs.Count - 1], y, line);
            int kk = 0;
            for (int i = 6; i < xs.Count - 3; i += 9, kk++)   // 被子上的小狸貓腳印
            {
                int x = xs[i];
                int y = Math.Max(sm[x], 0) + 4 + (kk % 2) * 2;
                if (y + 2 >= mat + 3) continue;
                var paw = Draw.C(186, 140, 100);
                var toe = Draw.C(150, 104, 76);
                foreach (var (dx, dy) in new[] { (0, 1), (1, 1), (0, 2), (1, 2) }) Set(x + dx, y + dy, paw);
                foreach (int dx in new[] { -1, 1, 2 }) Set(x + dx, y - 1, toe);
            }
        }

        // ---------------------------------------------------------- 零食
        void ThrowSnack(int direction, double power = 1.0)
        {
            if (OnSnack == null) return;
            OnSnack(P[0], P[1] - 0.05 * U, direction * Uniform(0.5, 1.1) * U * power, -Uniform(2.0, 2.8) * U * power);
            Kick(0.3 * U, 0.4);
        }

        /// <summary>停下來、轉正面，把零食往旁邊扔出去。</summary>
        public IEnumerator ActPlant()
        {
            yield return TurnTo(0, 0.08);
            int d = Choice(new[] { 1, -1 });
            yield return Crouch(0.12, 0.1);
            ThrowSnack(d, 1.3);
            foreach (var _ in Over(0.3))
            {
                Ground();
                yield return null;
            }
            Say(Choice(new[] { "給你點心！", "接好喔～", "請你吃！" }), 1.2);
            yield return ActIdle(0.6, false);
        }

        // ---------------------------------------------------------- 吃
        double MouthY()
        {
            var (_, syT) = TotalScale();
            return P[1] + (ChicoRig.Pad + Art.MouthRow - (ChicoRig.Pad + ChicoRig.CenterY)) * Rig.S * syT;
        }

        /// <summary>點心（隨機：糖果、餅乾、蛋糕、馬卡龍）從天上掉下來 → 撿起來 → 捧在嘴邊一口一口吃掉。</summary>
        public IEnumerator ActEat()
        {
            double s = Rig.S;
            yield return TurnTo(0);
            string kind = Choice(Art.Foods);
            var food = Art.FoodStages(kind);
            int d = (Work.R - P[0]) > (P[0] - Work.L) ? 1 : -1;
            double fx = P[0] + d * 0.3 * U;
            Say($"有{Art.SnackNames[kind]}！", 1.2);
            // 1. 點心閃著光掉下來
            double fy = Work.B - 1.3 * U, vy = 0.0;
            bool bounced = false;
            while (true)
            {
                vy += G * 0.6 * Dt;
                fy += vy * Dt;
                if (fy >= Work.B)
                {
                    fy = Work.B;
                    if (!bounced && vy > 0.5 * U) { vy = -vy * 0.3; bounced = true; }
                    else break;
                }
                if (Rng.NextDouble() < 0.3) Spawn("spark", fx + Uniform(-4, 4) * s, fy - 6 * s, 0, -0.1 * U, 0, 0.5);
                Props["food"] = (food[0], fx, fy, false);
                Ground();
                yield return null;
            }
            // 2. 轉過去、彎腰撿起來
            yield return TurnTo(d > 0 ? 90 : 270);
            foreach (var p in Over(0.3))
            {
                double e = Ease(p);
                Sy = 1 - 0.16 * e;
                Sx = 1 + 0.08 * e;
                Ground();
                yield return null;
            }
            double handX = P[0] + d * 0.16 * U;
            foreach (var p in Over(0.25))
            {
                double e = Ease(p);
                double cy = Work.B + (P[1] - Work.B) * e * 0.5;
                Props["food"] = (food[0], fx + (handX - fx) * e, cy, false);
                Ground();
                yield return null;
            }
            // 3. 站起來、轉正面，捧到嘴邊
            foreach (var p in Over(0.25))
            {
                double e = Ease(p);
                Sy = 0.84 + 0.16 * e;
                Sx = 1.08 - 0.08 * e;
                Props["food"] = (food[0], handX, P[1], false);
                Ground();
                yield return null;
            }
            Sx = Sy = 1.0;
            busyLook = true;
            headView = null;
            yield return TurnTo(0, 0.08);

            void Hold(int i, double lift = 0.0)
            {
                var candy = food[i];
                Props["food"] = (candy, P[0], MouthY() + (candy.H / 2.0 + 3 - lift) * s, false);
            }

            foreach (var p in Over(0.3))
            {
                Hold(0, -6 * (1 - Ease(p)));
                Ground();
                yield return null;
            }
            // 4. 一口、兩口、三口
            for (int k = 0; k < 3; k++)
            {
                foreach (var p in Over(0.18))
                {
                    double e = Math.Sin(Math.PI * p);
                    Sy = 1 - 0.03 * e;
                    Hold(k, 2 * e);
                    Ground();
                    yield return null;
                }
                if (k == 0) Say("（嚼嚼）好甜～", 1.6);
                int nxt = k + 1;
                for (int i = 0; i < 3; i++)
                    Spawn(Rng.NextDouble() < 0.5 ? "crumb" : "spark", P[0] + Uniform(-3, 3) * s, MouthY() + 4 * s,
                        Uniform(-0.3, 0.3) * U, -0.2 * U, 2.5 * U, 0.6);
                foreach (var p in Over(0.6))
                {
                    Sy = 1 - 0.025 * Math.Abs(Math.Sin(p * 3 * Math.PI));
                    if (nxt < food.Length) Hold(nxt);
                    else Props.Remove("food");
                    Ground();
                    yield return null;
                }
            }
            Sy = 1.0;
            Props.Remove("food");
            busyLook = false;
            Care?.Add("hunger", 35);
            Care?.Add("mood", 4);
            Say(Choice(Lines["eat"]));
            Spawn("heart", P[0], P[1] - 0.45 * U, 0, -0.3 * U, 0, 1.0);
            yield return ActIdle(0.8, false);
        }

        // ---------------------------------------------------------- 睡覺
        void UpdateBed(bool show = true)
        {
            if (!show)
            {
                Props.Remove("bed");
                Props.Remove("bed_front");
                return;
            }
            var (back, front) = Art.Bed();
            double x = bedX ?? P[0];
            Props["bed"] = (back, x, Work.B, true);
            Props["bed_front"] = (front, x, Work.B, false);
        }

        public IEnumerator ActSleep() => ActSleep(Uniform(SleepMinS, SleepMaxS));

        public IEnumerator ActSleep(double maxDur)
        {
            double s = Rig.S;
            double minDur = Math.Min(SleepMinS, maxDur);
            yield return TurnTo(0);
            Say("呼啊～想睡覺了…");
            foreach (var p in Over(0.7))   // 打呵欠
            {
                Sy = 1 + 0.06 * Math.Sin(Math.PI * p);
                Sx = 1 - 0.04 * Math.Sin(Math.PI * p);
                Ground();
                yield return null;
            }
            Sx = Sy = 1.0;
            // 小狸貓小床冒出來
            bedX = P[0];
            for (int i = 0; i < 8; i++)
                Spawn("spark", bedX.Value + Uniform(-0.35, 0.35) * U, Work.B - Uniform(0, 8) * s, 0, -0.15 * U, 0, 0.9);
            UpdateBed();
            foreach (var _ in Over(0.35))
            {
                Ground();
                yield return null;
            }
            // 爬上床、躺進被子裡（頭在左邊、枕在枕頭上）
            double x0 = P[0], y0 = P[1];
            double bedCx = bedX.Value + 2 * s, bedCy = Work.B - (Art.BedLift + 4) * s;
            clipY = Work.B - Art.BedLift * s;
            foreach (var p in Over(0.6))
            {
                double e = Ease(p);
                Rot = -90 * e;
                P[0] = x0 + (bedCx - x0) * e;
                P[1] = y0 + (bedCy - y0) * e - Math.Sin(Math.PI * p) * 0.12 * U;
                UpdateBed();
                yield return null;
            }
            Rot = -90.0;
            P[0] = bedCx;
            P[1] = bedCy;
            foreach (var p in Over(0.4))   // 把被子拉上來蓋好
            {
                quiltFrac = Ease(p);
                UpdateBed();
                yield return null;
            }
            quiltFrac = 1.0;
            Sleeping = true;
            WakeReq = false;
            double T1 = 0, zt = 0;
            while (T1 < maxDur && !WakeReq && !(T1 > minDur && Care != null && Care.V["energy"] >= 100))
            {
                T1 += Dt;
                zt += Dt;
                if (zt > 1.6)
                {
                    zt = 0.0;
                    var (hx, hy) = Rot2(0, -0.8 * Rig.Dh, Rot);
                    Spawn("z", P[0] + hx, P[1] + hy - 0.1 * U, 0.06 * U, -0.25 * U, 0, 2.0);
                }
                P[0] = bedCx;
                P[1] = Work.B - (Art.BedLift + 4) * s;
                clipY = Work.B - Art.BedLift * s;
                UpdateBed();
                yield return null;
            }
            Sleeping = false;
            Say(WakeReq ? "嗯？醒了～" : "早安！睡得好飽！");
            WakeReq = false;
            foreach (var p in Over(0.35))   // 掀開被子
            {
                quiltFrac = 1 - Ease(p);
                UpdateBed();
                yield return null;
            }
            quiltFrac = 0.0;
            foreach (var p in Over(0.6))   // 坐起來、下床
            {
                double e = Ease(p);
                Rot = -90 * (1 - e);
                P[0] = bedCx + (x0 - bedCx) * e;
                double fy = Work.B - Extent().hi;
                P[1] = bedCy + (fy - bedCy) * e - Math.Sin(Math.PI * p) * 0.12 * U;
                if (p > 0.6) clipY = null;
                UpdateBed();
                yield return null;
            }
            clipY = null;
            Rot = 0.0;
            for (int i = 0; i < 6; i++)
                Spawn("spark", bedX.Value + Uniform(-0.35, 0.35) * U, Work.B - Uniform(0, 8) * s, 0, -0.15 * U, 0, 0.8);
            UpdateBed(false);
            bedX = null;
            yield return TurnTo(0);
        }

        // ---------------------------------------------------------- 洗澡
        public IEnumerator ActBath()
        {
            yield return TurnTo(0);
            Say("泡泡澡時間～");
            double bt = 0.0;
            foreach (var _ in Over(3.0))
            {
                Props["foam"] = (Art.Foam, P[0], P[1] - Rig.Dh * 0.62, false);
                SqueezeX = 1 + 0.04 * Math.Sin(T * 14);
                bt += Dt;
                if (bt > 0.12)
                {
                    bt = 0.0;
                    Spawn("bubble", P[0] + Uniform(-0.35, 0.35) * U, P[1] + Uniform(-0.3, 0.3) * U, 0, -Uniform(0.25, 0.55) * U, 0, Uniform(1.0, 1.8));
                }
                Ground();
                yield return null;
            }
            SqueezeX = 1.0;
            Props.Remove("foam");
            Say("甩甩甩～", 1.2);
            double start = Yaw;
            foreach (var p in Over(0.8))
            {
                SetYaw(start + 360 * Ease(p));
                if (Rng.NextDouble() < 0.6)
                {
                    double ang = Uniform(0, 2 * Math.PI);
                    Spawn("drop", P[0], P[1] - 0.2 * U, Math.Cos(ang) * 1.2 * U, -Math.Abs(Math.Sin(ang)) * 1.0 * U, 3 * U, 0.6);
                }
                Ground();
                yield return null;
            }
            SetYaw(start);
            for (int i = 0; i < 6; i++)
                Spawn("spark", P[0] + Uniform(-0.4, 0.4) * U, P[1] + Uniform(-0.45, 0.3) * U, 0, -0.1 * U, 0, 1.0);
            if (Care != null)
            {
                Care.V["clean"] = 100.0;
                Care.Add("mood", 5);
            }
            Say("香香的了！");
            yield return ActIdle(0.8, false);
        }

        // ---------------------------------------------------------- 許願
        /// <summary>許願：抬頭看天，流星劃過，許一個願。</summary>
        public IEnumerator ActWish()
        {
            yield return TurnTo(0, 0.1);
            Say(Choice(Lines["wish"]), 2.2);
            foreach (var _ in Over(0.55))
            {
                eyesOverride = (0, -1);
                Ground();
                yield return null;
            }
            double sx = P[0] + Uniform(-0.8, 0.4) * U, sy = P[1] - 1.6 * U;
            foreach (var p in Over(1.1))   // 流星從畫面上方斜劃而下
            {
                double e = Ease(p);
                double mx2 = sx + 1.4 * U * e, my2 = sy + 1.1 * U * e;
                Spawn("spark", mx2, my2, 0.15 * U, 0.12 * U, 0, 0.45);
                if (Rng.NextDouble() < 0.55) Spawn("spark", mx2 - 0.08 * U, my2 - 0.05 * U, 0.05 * U, 0.08 * U, 0, 0.35);
                Ground();
                yield return null;
            }
            Spawn("heart", P[0], P[1] - 0.4 * U, 0, -0.25 * U, 0, 1.0);
            Care?.Add("mood", 6);
            foreach (var _ in Over(0.4))
            {
                Ground();
                yield return null;
            }
            eyesOverride = null;
            yield return ActIdle(0.6, false);
        }

        // ---------------------------------------------------------- 跳舞
        void MusicOn(string name)
        {
            if (OnSound == null) return;
            OnSound(name);
            musicOn = name != null;
        }

        /// <summary>跳舞：跟著「草莓糖霜波卡」（132 BPM）搖擺、側步、小跳、轉圈，最後擺姿勢。</summary>
        public IEnumerator ActDance()
        {
            yield return TurnTo(0);
            Say("跳舞囉～♪", 1.2);
            MusicOn("dance");
            double beat = 60.0 / Music.DanceBpm;
            foreach (var ph in new[] { "sway", "sway", "step", "hop", "spin", "sway", "step", "spin" })
            {
                if (ph == "spin")
                {
                    double start = Yaw;
                    int d = Choice(new[] { 1, -1 });
                    foreach (var p in Over(beat * 4))
                    {
                        SetYaw(start + d * 360 * Ease(p));
                        Ground(Math.Sin(Math.PI * p) * 0.06 * U);
                        yield return null;
                    }
                    SetYaw(0);
                    continue;
                }
                for (int b = 0; b < 4; b++)
                {
                    int side = b % 2 == 0 ? 1 : -1;
                    Spawn(b % 2 == 1 ? "note" : "note2", P[0] + side * Uniform(0.2, 0.4) * U, P[1] - 0.45 * U, side * 0.1 * U, -0.35 * U, 0, 1.4);
                    if (ph == "step") SetYaw(side > 0 ? 315 : 45);
                    foreach (var p in Over(beat))
                    {
                        double w = Math.Sin(Math.PI * p);
                        if (ph == "sway")
                        {
                            Sy = 1 - 0.05 * w;
                            Ground();
                        }
                        else if (ph == "step")
                        {
                            P[0] += side * 0.25 * U * Dt;
                            Ground(0.05 * U * w);
                        }
                        else Ground(0.14 * U * w);   // hop
                        yield return null;
                    }
                    Sy = 1.0;
                }
                SetYaw(0);
            }
            // 收尾的姿勢：蹲一下、跳起來
            yield return Crouch(0.15, 0.2);
            double v0 = Math.Sqrt(2 * G * 0.45 * U);
            yield return Airborne(0, -v0);
            Kick(airImpact);
            MusicOn(null);
            Care?.Add("mood", 6);
            Care?.Add("energy", -3);
            Say("跳完了！好好玩～");
            yield return Settle(0.3);
        }

        // ---------------------------------------------------------- 小狸貓
        Toy NearestToy()
        {
            Toy best = null;
            foreach (var t in Toys)
                if (!t.Held && !t.Carried && (best == null || Math.Abs(t.X - P[0]) < Math.Abs(best.X - P[0]))) best = t;
            return best;
        }

        Toy fetched;

        /// <summary>走到小狸貓旁邊、彎腰撿起來（抱在懷裡）。結果放在 fetched，找不到是 null。</summary>
        IEnumerator FetchToy()
        {
            fetched = null;
            var toy = NearestToy();
            if (toy == null)
            {
                Say("小狸貓跑去哪了？");
                yield break;
            }
            for (int tries = 0; tries < 4; tries++)
            {
                toy = NearestToy();
                if (toy == null) yield break;
                for (int i = 0; i < 90; i++)   // 還在空中就等它落地
                {
                    if (toy.Grounded(workFn(toy.X, toy.Y - 10).B)) break;
                    yield return null;
                }
                double gap = Math.Abs(toy.X - P[0]);
                if (gap < 0.3 * U) break;
                yield return ActWalk(toy.X > P[0] ? 1 : -1, gap - 0.15 * U, false, false);
            }
            toy = NearestToy();
            if (toy == null) yield break;
            yield return TurnTo(0);
            foreach (var p in Over(0.25))   // 彎腰撿起來
            {
                Sy = 1 - 0.15 * Ease(p);
                Ground();
                yield return null;
            }
            toy.Carried = true;
            toy.Angle = toy.Spin = 0.0;
            busyLook = true;
            headView = null;
            foreach (var p in Over(0.25))
            {
                Sy = 0.85 + 0.15 * Ease(p);
                Ground();
                yield return null;
            }
            Sy = 1.0;
            fetched = toy;
        }

        double HoldToy(double dx = 0.0, double lift = 0.0)
        {
            double s = Rig.S;
            var img = Toy.Img("front");
            double cb = MouthY() + (img.H + 4 - lift) * s;
            Props["plush"] = (img, P[0] + dx * s, cb, false);
            return cb;
        }

        /// <summary>走到小狸貓旁邊，撿起來抱一抱，再放下。</summary>
        public IEnumerator ActHugPlush()
        {
            yield return FetchToy();
            var plush = fetched;
            if (plush == null) yield break;
            Say("小狸貓抱抱～", 1.6);
            foreach (var p in Over(3.0))   // 抱在懷裡左右搖
            {
                double sway = Math.Sin(p * 3 * 2 * Math.PI);
                HoldToy(sway);
                if (Rng.NextDouble() < 0.02) Spawn("heart", P[0], P[1] - 0.45 * U, 0, -0.3 * U, 0, 1.0);
                Ground();
                yield return null;
            }
            Props.Remove("plush");
            plush.Carried = false;
            int side = Choice(new[] { 1, -1 });
            plush.X = P[0] + side * 0.32 * U;
            plush.Y = Work.B;
            plush.Vx = plush.Vy = 0.0;
            busyLook = false;
            Care?.Add("mood", 5);
            yield return ActIdle(0.8, false);
        }

        /// <summary>把小狸貓往上拋、接住，拋三次，最後往旁邊丟出去。</summary>
        public IEnumerator ActTossPlush()
        {
            yield return FetchToy();
            var toy = fetched;
            if (toy == null) yield break;
            Say("飛高高囉～！", 1.4);
            for (int i = 0; i < 3; i++)
            {
                foreach (var p in Over(0.12))   // 蹲一下準備
                {
                    Sy = 1 - 0.1 * Ease(p);
                    HoldToy(0, -2 * Ease(p));
                    Ground();
                    yield return null;
                }
                Sy = 1.0;
                double cb = HoldToy();
                Props.Remove("plush");
                toy.Carried = false;
                toy.X = P[0];
                toy.Y = cb;
                toy.Vx = 0.0;
                toy.Vy = -Math.Sqrt(2 * G * Uniform(0.9, 1.3) * U);
                toy.Spin = Choice(new[] { 1, -1 }) * Uniform(8, 13);
                eyesOverride = (0, -1);
                bool caught = false;
                int frames = (int)(4 / Math.Max(Dt, 1e-3));
                for (int f = 0; f < frames; f++)
                {
                    if (!Toys.Contains(toy) || toy.Held)   // 被滑鼠搶走了
                    {
                        eyesOverride = null;
                        busyLook = false;
                        yield break;
                    }
                    if (toy.Vy > 0 && toy.Y >= cb)   // 掉回手上：接住
                    {
                        toy.Carried = true;
                        toy.Vx = toy.Vy = toy.Spin = toy.Angle = 0.0;
                        caught = true;
                        break;
                    }
                    Ground();
                    yield return null;
                }
                eyesOverride = null;
                if (!caught)
                {
                    busyLook = false;
                    yield break;
                }
                Kick(0.6 * U, 0.6);
                foreach (var p in Over(0.25))
                {
                    HoldToy(0, 2 * Math.Sin(Math.PI * p));
                    Ground();
                    yield return null;
                }
                Care?.Add("mood", 2);
            }
            // 最後一下往旁邊丟
            int d = Choice(new[] { 1, -1 });
            yield return TurnTo(d > 0 ? 45 : 315, 0.08);
            double cb2 = HoldToy();
            Props.Remove("plush");
            toy.Carried = false;
            toy.X = P[0] + d * 0.1 * U;
            toy.Y = cb2;
            toy.Vx = d * Uniform(1.4, 2.2) * U;
            toy.Vy = -2.6 * U;
            toy.Spin = d * 10;
            Kick(0.5 * U, 0.5);
            busyLook = false;
            Say("哇，飛好遠！", 1.2);
            yield return ActIdle(0.8, false);
        }

        // ---------------------------------------------------------- 爬視窗
        /// <summary>走到某個視窗旁，沿著視窗邊緣爬上去，站在視窗頂端。</summary>
        public IEnumerator ActClimb()
        {
            if (Plat != null || WindowsFn == null) yield break;
            var bw = BaseWork;
            double hw = Rig.Hw;
            var cands = new List<(double dist, IntPtr hwnd, int side)>();
            foreach (var (hwnd, r) in WindowsFn())
            {
                if (r.Right - r.Left < 1.4 * U || r.Top < bw.T + 1.15 * U || r.Top > bw.B - 0.9 * U) continue;
                foreach (var (side, edge) in new[] { (-1, r.Left), (1, r.Right) })
                {
                    double ax0 = edge + side * 0.2 * U;
                    if (bw.L + hw <= ax0 && ax0 <= bw.R - hw) cands.Add((Math.Abs(ax0 - P[0]), hwnd, side));
                }
            }
            if (cands.Count == 0)
            {
                Say("咦，沒有窗戶可以爬耶～");
                yield return ActIdle(1.0, false);
                yield break;
            }
            cands.Sort((a, b) => a.dist.CompareTo(b.dist));
            var pick = cands[Rng.Next(Math.Min(3, cands.Count))];
            IntPtr hw2 = pick.hwnd;
            int sd = pick.side;
            Say("看我爬上去！");

            (double? ex, Win32.RECT rect) EdgeX()
            {
                var rc = WinRectFn?.Invoke(hw2);
                if (rc == null) return (null, default);
                return (sd < 0 ? rc.Value.Left : rc.Value.Right, rc.Value);
            }

            var (ex, rect) = EdgeX();
            if (ex == null) yield break;
            double ax = ex.Value + sd * 0.2 * U;
            if (Math.Abs(ax - P[0]) > 2) yield return ActWalk(ax > P[0] ? 1 : -1, Math.Abs(ax - P[0]), false, false);
            yield return TurnTo(180);
            double fy = Work.B, x0 = P[0], phase = 0.0, xc = x0;
            while (true)   // 爬
            {
                (ex, rect) = EdgeX();
                if (ex == null)
                {
                    Say("哇！", 1.0);
                    yield return ActFall(0, 0, 0, true);
                    yield break;
                }
                xc = ex.Value + sd * 0.06 * U;
                fy -= ClimbSpeed * U * Dt * (0.6 + 0.4 * Math.Abs(Math.Sin(phase)));
                phase += Dt * 2 * Math.PI * 1.4;
                double x = x0 + (xc - x0) * Math.Min(1.0, (Work.B - fy) / (0.3 * U));
                if (fy <= rect.Top) break;
                PlaceFeet(x + Math.Sin(phase) * 0.01 * U, fy);
                yield return null;
            }
            double tx = ex.Value - sd * 0.45 * U;
            foreach (var p in Over(0.35))   // 翻上視窗頂
            {
                var (ex2, r2) = EdgeX();
                if (ex2 == null) break;
                PlaceFeet(xc + (tx - xc) * Ease(p), r2.Top - Math.Sin(Math.PI * p) * 0.18 * U);
                yield return null;
            }
            (ex, rect) = EdgeX();
            if (ex == null)
            {
                yield return ActFall(0, 0, 0, true);
                yield break;
            }
            Plat = new Platform { Hwnd = hw2, Rect = rect };
            Work = new Work(rect.Left, BaseWork.T, rect.Right, rect.Top);
            Ground();
            Kick(0.8 * U);
            yield return TurnTo(0);
            Say("爬上來了！好高喔～");
            yield return ActIdle(0.8, false);
        }

        public IEnumerator ActJumpDown(int direction = 0)
        {
            if (Plat == null) yield break;
            var rect = Plat.Rect;
            double hw = Rig.Hw;
            if (direction == 0)
            {
                direction = (rect.Right - P[0]) < (P[0] - rect.Left) ? 1 : -1;
                double edge = direction > 0 ? rect.Right - hw : rect.Left + hw;
                if (Math.Abs(edge - P[0]) > 2) yield return ActWalk(direction, Math.Abs(edge - P[0]), false, false);
            }
            yield return TurnTo(direction > 0 ? 90 : 270, 0.06);
            Say("要跳囉～", 1.2);
            yield return Crouch(0.16, 0.18);
            Plat = null;
            Work = BaseWork;
            yield return Airborne(direction * 0.6 * U, -1.6 * U);
            Kick(airImpact);
            yield return Settle(0.35);
            yield return TurnTo(0);
        }
    }
}
