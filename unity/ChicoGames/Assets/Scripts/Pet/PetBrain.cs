using System;
using System.Collections;
using System.Collections.Generic;

namespace Chico.Pet
{
    /// <summary>工作區（螢幕座標）：左、上、右、下。</summary>
    public struct Work
    {
        public double L, T, R, B;
        public Work(double l, double t, double r, double b) { L = l; T = t; R = r; B = b; }
    }

    /// <summary>
    /// 跑 Python 產生器風格的動作：IEnumerator 裡 yield return 另一個 IEnumerator 等於 yield from，
    /// yield return null 等於畫一格。子動作沒畫格就結束時，會在同一格接著跑上一層。
    /// </summary>
    public class Co
    {
        readonly Stack<IEnumerator> st = new Stack<IEnumerator>();
        public Co(IEnumerator e) { st.Push(e); }

        /// <returns>還沒結束回傳 true</returns>
        public bool Step()
        {
            int guard = 0;
            while (st.Count > 0)
            {
                if (++guard > 100000) throw new InvalidOperationException("動作卡在無限迴圈");
                var top = st.Peek();
                if (top.MoveNext())
                {
                    if (top.Current is IEnumerator child)
                    {
                        st.Push(child);
                        continue;
                    }
                    return true;
                }
                st.Pop();
            }
            return false;
        }
    }

    /// <summary>
    /// Chico 的行為（對應 Python 的 Pet）：物理、動作、視線、粒子、說話。
    /// 位置 P 是身體中心（螢幕座標）；畫面由 Frame() 產生。
    /// </summary>
    public partial class PetBrain
    {
        // ---- 常數（跟 Python 版一樣）
        public const double WalkSpeed = 0.26, WalkStepHz = 1.3, WalkStride = 4.0, TripChance = 0.08;
        public const double FollowStart = 1.1, FollowStop = 0.45, FollowIdleS = 2.5, FollowSpeed = 0.4, FollowStepHz = 2.0;
        public const double BlinkMin = 2.2, BlinkMax = 5.5;
        public const double ChatterChance = 0.3;
        public const double SnackChance = 0.55;
        public const double ClimbSpeed = 0.45;
        public const double SleepMinS = 90.0, SleepMaxS = 180.0;

        // yaw 0/45/…/315 → 視角（45 = 右前）
        static readonly string[] YawViews = { "front", "fr", "right", "br", "back", "bl", "left", "fl" };
        // 前空翻：pitch 0/90/180/270 → (視圖, 額外平面旋轉)
        static readonly (string, double)[] FlipViews = { ("front", 0), ("top", 0), ("back", 180), ("bottom", 0) };

        public static readonly Dictionary<string, string[]> Lines = new Dictionary<string, string[]>
        {
            { "idle", new[] { "今天的點心要吃什麼呢～", "好想吃檸檬起司蛋糕！", "馬卡龍要配什麼顏色好呢？", "啦啦啦～甜甜的一天♪", "聞到餅乾烤好的香味了！", "小狸貓也想吃點心嗎？", "棉花糖軟綿綿～", "薄荷巧克力最棒了！", "嘿嘿，偷偷藏了一顆糖果～" } },
            { "night", new[] { "睡前來一杯熱可可～", "晚上吃甜點…只吃一個就好！", "甜點屋的燈好像檸檬糖色～" } },
            { "click", new[] { "嗨嗨！要吃糖嗎？", "嘻嘻，好癢！", "找我嗎～有點心嗎？", "嘿！", "被發現在偷吃了～", "請你吃一顆糖！" } },
            { "trip", new[] { "哎呀！", "嘿嘿，跌倒了～還好點心沒掉！", "沒事沒事！" } },
            { "follow", new[] { "等等我～", "你要去買點心嗎？", "跟上跟上！" } },
            { "eat", new[] { "好好吃！", "嗯～甜甜的！", "還想再吃一個！", "幸福的味道～", "這個最好吃了！" } },
            { "hungry", new[] { "肚子咕嚕咕嚕叫了～", "想吃馬卡龍！", "點心時間到了嗎？" } },
            { "dirty", new[] { "身上都是糖霜了～想洗澡！" } },
            { "sleepy", new[] { "呼啊～吃飽飽想睡覺了…" } },
            { "chat", new[] { "嗯嗯！", "真的嗎？好厲害！", "原來如此～", "那要不要一起吃點心？", "嘿嘿～", "再多說一點嘛！", "Chico 有在聽喔！" } },
            { "wish", new[] { "希望每天都有吃不完的蛋糕！", "希望馬卡龍山出現～", "流星流星～給我糖果雨！", "希望大家都甜甜的！" } },
        };

        public ChicoRig Rig { get; private set; }
        public double U, G;
        readonly Func<double, double, Work> workFn;
        public readonly Random Rng = new Random();

        public double[] P = new double[2];
        double[] lastP = new double[2];
        public double Rot, Sx = 1, Sy = 1, SqueezeX = 1, SqueezeY = 1, Yaw, ViewRot;
        public string View = "front";
        public double Gait, Stride;
        double jellyX, jellyV;
        public double T, Dt = 1 / 30.0;
        public Work Work;
        Co action;
        public bool Auto = true;
        string lastKind = "idle";
        public bool Dragging;
        double mx, my, mPrevX, mPrevY, mVx, mVy, rotV, grabOx, grabOy;
        public int EyesX, EyesY;
        (int, int)? eyesOverride;
        bool happyEyes;
        double blinkT, blinkLeft;
        public readonly List<Particle> ParticlesList = new List<Particle>();
        public string SpeechText;
        double speechUntil;
        public bool Sleeping;
        public bool LookEnabled = true, FollowEnabled = true;
        public (double x, double y)? Cursor;
        (double x, double y)? cursorLast;
        double cursorMovedT = -99;
        bool busyLook, inAir, flying;
        string headView;
        double airImpact, airVx;   // airborne() 的回傳值

        // ---- 第二階段：照顧、道具、玩具、零食、視窗平台、聲音
        public Care Care;
        /// <summary>畫在她身上的道具：名字 → (圖, x, 底部 y, 是否在她後面)。</summary>
        public readonly Dictionary<string, (PixBuf img, double x, double by, bool back)> Props = new Dictionary<string, (PixBuf, double, double, bool)>();
        double? clipY;
        double quiltFrac;
        double? bedX;
        public bool WakeReq;
        public readonly List<Toy> Toys = new List<Toy>();
        public Action<double, double, double, double> OnSnack;   // 扔出一個零食 (x, y, vx, vy)
        public Action<string> OnSound;                           // 播放／停止音樂（null = 停）
        bool musicOn;
        public Platform Plat;                                    // 站在某個視窗頂端
        public Func<IntPtr, Win32.RECT?> WinRectFn;
        public Func<List<(IntPtr hwnd, Win32.RECT rect)>> WindowsFn;
        public Work BaseWork;

        public class Platform
        {
            public IntPtr Hwnd;
            public Win32.RECT Rect;
        }

        public class Particle
        {
            public string Kind;
            public double X, Y, Vx, Vy, Gr, Life, Age, Ph;
        }

        public PetBrain(ChicoRig rig, Func<double, double, Work> workFn)
        {
            this.workFn = workFn;
            SetRig(rig);
            var w = workFn(0, 0);
            P[0] = (w.L + w.R) / 2;
            P[1] = w.T + (w.B - w.T) * 0.35;
            lastP = (double[])P.Clone();
            Work = workFn(P[0], P[1]);
            blinkT = Uniform(BlinkMin, BlinkMax);
            Run(ActFall(0, 0, 0));
        }

        public void SetRig(ChicoRig rig)
        {
            Rig = rig;
            U = rig.U;
            G = 9.0 * rig.U;
        }

        // ---------------------------------------------------------- 小工具
        public double Uniform(double a, double b) => a + Rng.NextDouble() * (b - a);
        public T1 Choice<T1>(IList<T1> xs) => xs[Rng.Next(xs.Count)];
        static double Ease(double p) => p * p * (3 - 2 * p);
        static double PyMod(double a, double m) => a - m * Math.Floor(a / m);
        static double Wrap180(double a) => PyMod(a + 180.0, 360.0) - 180.0;
        static int PyRound(double v) => (int)Math.Round(v, MidpointRounding.ToEven);

        static (double, double) Rot2(double x, double y, double deg)
        {
            double r = deg * Math.PI / 180.0, c = Math.Cos(r), s = Math.Sin(r);
            return (x * c - y * s, x * s + y * c);
        }

        IEnumerable<double> Over(double dur)
        {
            double t = 0.0;
            while (t < dur)
            {
                yield return t / dur;
                t += Dt;
            }
            yield return 1.0;
        }

        // ---------------------------------------------------------- 幾何
        public (double, double) TotalScale() => (Sx * SqueezeX * (1 + 0.7 * jellyX), Sy * SqueezeY * (1 - jellyX));

        public (double lo, double hi) Extent()
        {
            var (sxT, syT) = TotalScale();
            double df = Rig.Df, dh = Rig.Dh, hw = Rig.Hw;
            var pts = new (double, double)[]
            {
                (0, df), (0, -dh), (hw, 0), (-hw, 0), (hw * 0.7, df * 0.8), (-hw * 0.7, df * 0.8),
                (hw * 0.8, -dh * 0.6), (-hw * 0.8, -dh * 0.6),
            };
            double lo = double.MaxValue, hi = double.MinValue;
            foreach (var (x, y) in pts)
            {
                double yy = Rot2(x * sxT, y * syT, Rot).Item2;
                lo = Math.Min(lo, yy);
                hi = Math.Max(hi, yy);
            }
            return (lo, hi);
        }

        (double, double) FeetVec()
        {
            var (_, syT) = TotalScale();
            return Rot2(0, Rig.Df * syT, Rot);
        }

        void PlaceFeet(double fx, double fy)
        {
            var (vx, vy) = FeetVec();
            P[0] = fx - vx;
            P[1] = fy - vy;
        }

        void Ground(double lift = 0.0)
        {
            double hw = Rig.Hw;
            P[0] = Math.Min(Math.Max(P[0], Work.L + hw), Work.R - hw);
            P[1] = Work.B - lift - Extent().hi;
        }

        bool Grounded() => P[1] + Extent().hi >= Work.B - 3;

        void SetYaw(double y)
        {
            Yaw = PyMod(y, 360.0);
            View = YawViews[((PyRound(Yaw / 45.0) % 8) + 8) % 8];
            ViewRot = 0.0;
            SqueezeX = 0.72 + 0.28 * Math.Abs(Math.Cos(4 * Yaw * Math.PI / 180));
        }

        void Kick(double impactVy, double scale = 1.0)
        {
            jellyV += Math.Min(Math.Abs(impactVy) / U * 0.75, 3.6) * scale;
        }

        int Facing() => View == "right" ? 1 : -1;

        // ---------------------------------------------------------- 每格更新
        public void Step(double dt)
        {
            Dt = dt;
            T += dt;
            UpdatePlatform();
            lastP = (double[])P.Clone();
            // 果凍彈簧（落地壓扁、起跳拉長）
            jellyV += (260 * (0.0 - jellyX) - 9 * jellyV) * dt;
            jellyX += jellyV * dt;
            jellyX = Math.Max(-0.3, Math.Min(0.35, jellyX));

            if (Dragging) DragStep();
            else
            {
                if (action == null) action = NextAction();
                if (!action.Step()) action = null;
            }
            UpdateLook(dt);
            UpdateParticles(dt);
            blinkT -= dt;
            blinkLeft = Math.Max(0.0, blinkLeft - dt);
            if (blinkT <= 0)
            {
                blinkLeft = 0.13;
                blinkT = Uniform(BlinkMin, BlinkMax);
            }
            if (Cursor.HasValue)
            {
                var c = Cursor.Value;
                if (!cursorLast.HasValue || Math.Abs(c.x - cursorLast.Value.x) + Math.Abs(c.y - cursorLast.Value.y) > 4)
                    cursorMovedT = T;
                cursorLast = c;
            }
            if (SpeechText != null && T > speechUntil) SpeechText = null;
            Care?.Tick(dt, Sleeping);
        }

        public ChicoRig.Params Params()
        {
            var e = eyesOverride ?? (EyesX, EyesY);
            return new ChicoRig.Params
            {
                HeadView = headView,
                Gait = Gait,
                Stride = Stride,
                Ex = e.Item1,
                Ey = e.Item2,
                Blink = Sleeping || blinkLeft > 0 || happyEyes,
            };
        }

        /// <summary>產生這一格的畫面（原生 WinN×WinN），回傳要貼到螢幕的左上角。</summary>
        public (int wx, int wy) Frame(PixBuf into)
        {
            int W = Rig.W;
            double ox = P[0] - W / 2.0, oy = P[1] - W / 2.0;
            int wx = (int)Math.Floor(ox), wy = (int)Math.Floor(oy);
            var (sxT, syT) = TotalScale();
            Rig.Render(View, Params(), Rot + ViewRot, sxT, syT, into);
            if (clipY.HasValue)   // 躺在床裡：床墊以下不畫
            {
                int cut = PyRound((clipY.Value - P[1]) / Rig.S + ChicoRig.WinN / 2.0);
                if (cut < ChicoRig.WinN)
                    for (int y = Math.Max(cut, 0); y < ChicoRig.WinN; y++)
                        for (int x = 0; x < ChicoRig.WinN; x++) into.C[y * ChicoRig.WinN + x].a = 0;
                if (Props.ContainsKey("bed") && quiltFrac > 0) DrawQuilt(into, cut);
            }
            if (Props.Count > 0 || ParticlesList.Count > 0) ComposeExtras(into);
            return (wx, wy);
        }

        PixBuf extrasTmp;

        void ComposeExtras(PixBuf img)
        {
            double s = Rig.S, half = ChicoRig.WinN / 2.0;
            (int, int) At(PixBuf spr, double x, double y) =>
                (PyRound((x - P[0]) / s + half - spr.W / 2.0), PyRound((y - P[1]) / s + half - spr.H));
            bool anyBack = false;
            foreach (var v in Props.Values) anyBack |= v.back;
            if (anyBack)
            {
                // 後層道具先畫，她蓋在上面
                if (extrasTmp == null) extrasTmp = new PixBuf(img.W, img.H);
                Array.Clear(extrasTmp.C, 0, extrasTmp.C.Length);
                foreach (var v in Props.Values)
                    if (v.back)
                    {
                        var (ax, ay) = At(v.img, v.x, v.by);
                        extrasTmp.PasteMasked(v.img, ax, ay);
                    }
                extrasTmp.PasteMasked(img, 0, 0);
                Array.Copy(extrasTmp.C, img.C, img.C.Length);
            }
            foreach (var v in Props.Values)
                if (!v.back)
                {
                    var (ax, ay) = At(v.img, v.x, v.by);
                    img.PasteMasked(v.img, ax, ay);
                }
            foreach (var q in ParticlesList)
            {
                if (q.Age > q.Life * 0.7 && ((int)(q.Age * 14)) % 2 == 1) continue;
                var spr = Particles.Get(q.Kind);
                int nx = PyRound((q.X - P[0]) / s + half - spr.W / 2.0);
                int ny = PyRound((q.Y - P[1]) / s + half - spr.H / 2.0);
                img.PasteMasked(spr, nx, ny);
            }
        }

        // ---------------------------------------------------------- 動作排程
        void ResetPose()
        {
            Sx = Sy = 1.0;
            SqueezeY = 1.0;
            ViewRot = 0.0;
            Stride = 0.0;
            SqueezeX = 1.0;
            flying = inAir = busyLook = false;
            clipY = null;
            if (musicOn) OnSound?.Invoke(null);
            musicOn = false;
            foreach (var toy in Toys)   // 被打斷時把抱著的玩具放下
                if (toy.Carried)
                {
                    toy.Carried = false;
                    toy.X = P[0] + 0.3 * U;
                    toy.Y = Work.B;
                }
            quiltFrac = 0.0;
            eyesOverride = null;
            happyEyes = false;
            Props.Clear();
            Sleeping = false;
            SetYaw(PyRound(Yaw / 45.0) * 45.0);
        }

        IEnumerator Chain(IEnumerator gen)
        {
            if (!Grounded() || Math.Abs(Wrap180(Rot)) > 5)
            {
                SetYaw(Yaw);
                yield return ActFall(0, 0, 0, true);
            }
            ResetPose();
            yield return gen;
        }

        public void Run(IEnumerator gen)
        {
            Dragging = false;
            action = new Co(Chain(gen));
        }

        Co NextAction()
        {
            if (!Auto) return new Co(Chain(ActIdle(2.0, false)));
            if (FollowWant())
            {
                lastKind = "follow";
                return new Co(Chain(ActFollow()));
            }
            var c = Care;
            if (c != null && c.V["energy"] < 15 && Plat == null)
            {
                lastKind = "sleep";
                return new Co(Chain(ActSleep()));
            }
            if (lastKind != "idle")
            {
                lastKind = "idle";
                if (c != null && c.V["hunger"] < 20 && Rng.NextDouble() < 0.35) Say(Choice(Lines["hungry"]));
                else if (c != null && c.V["clean"] < 20 && Rng.NextDouble() < 0.3) Say(Choice(Lines["dirty"]));
                else if (c != null && c.V["energy"] < 25 && Rng.NextDouble() < 0.3) Say(Choice(Lines["sleepy"]));
                else if (Rng.NextDouble() < ChatterChance)
                    Say(Choice(Art.IsNight() && Rng.NextDouble() < 0.5 ? Lines["night"] : Lines["idle"]));
                return new Co(Chain(ActIdle(Uniform(1.5, 4.0))));
            }
            List<(string, double, Func<IEnumerator>)> choices;
            if (Plat != null)
                choices = new List<(string, double, Func<IEnumerator>)>
                {
                    ("walk", 4.0, () => ActWalk()),
                    ("look", 1.2, ActLook),
                    ("spin", 0.8, () => ActSpin()),
                    ("bounce", 0.6, () => ActBounce(new[] { 0.45, 0.2 })),
                    ("jump_down", 1.4, () => ActJumpDown()),
                };
            else
            {
                choices = new List<(string, double, Func<IEnumerator>)>
                {
                    ("walk", 4.0, () => ActWalk()),
                    ("look", 1.2, ActLook),
                    ("spin", 1.0, () => ActSpin()),
                    ("bounce", 1.2, () => ActBounce()),
                    ("frontflip", 0.7, ActFrontflip),
                    ("somersault", 0.7, () => ActSomersault()),
                    ("hang", 0.8, () => ActHang()),
                };
                if (WindowsFn != null) choices.Add(("climb", 0.9, ActClimb));
                choices.Add(("dance", 0.5, ActDance));
                if (Toys.Count > 0)
                {
                    choices.Add(("plush", 1.0, ActHugPlush));
                    choices.Add(("toss", 0.7, ActTossPlush));
                }
                choices.Add(("snack", 0.4, ActPlant));
            }
            double total = 0;
            foreach (var ch in choices) total += ch.Item2;
            double r = Uniform(0, total);
            var pick = choices[choices.Count - 1];
            foreach (var ch in choices)
            {
                r -= ch.Item2;
                if (r <= 0) { pick = ch; break; }
            }
            lastKind = pick.Item1;
            return new Co(Chain(pick.Item3()));
        }

        // ---------------------------------------------------------- 基本動作
        IEnumerator TurnTo(double target, double per45 = 0.1)
        {
            double cur = Yaw;
            double diff = Wrap180(target - cur);
            if (Math.Abs(diff) < 1) yield break;
            foreach (var p in Over(per45 * Math.Abs(diff) / 45))
            {
                SetYaw(cur + diff * Ease(p));
                Ground();
                yield return null;
            }
            SetYaw(target);
        }

        IEnumerator Settle(double dur = 0.35)
        {
            double r0 = Wrap180(Rot), sx0 = Sx, sy0 = Sy;
            foreach (var p in Over(dur))
            {
                double e = Ease(p);
                Rot = r0 * (1 - e);
                Sx = sx0 + (1 - sx0) * e;
                Sy = sy0 + (1 - sy0) * e;
                Ground();
                yield return null;
            }
            Rot = 0.0;
        }

        IEnumerator Crouch(double dur = 0.16, double depth = 0.18)
        {
            foreach (var p in Over(dur))
            {
                double e = Ease(p);
                Sy = 1 - depth * e;
                Sx = 1 + depth * 0.7 * e;
                Ground();
                yield return null;
            }
            Sx = Sy = 1.0;
            jellyX = -depth * 0.8;   // 起跳拉長
        }

        IEnumerator Airborne(double vx, double vy, double spin = 0.0, Action<double> cb = null)
        {
            double T0 = 0.0;
            double hw = Rig.Hw;
            inAir = true;
            while (true)
            {
                double dt = Dt;
                vy += G * dt;
                P[0] += vx * dt;
                P[1] += vy * dt;
                Rot += spin * dt;
                if (P[0] < Work.L + hw) { P[0] = Work.L + hw; vx = Math.Abs(vx) * 0.6; }
                else if (P[0] > Work.R - hw) { P[0] = Work.R - hw; vx = -Math.Abs(vx) * 0.6; }
                cb?.Invoke(T0);
                T0 += dt;
                var (lo, hi) = Extent();
                if (P[1] + lo < Work.T && vy < 0) { P[1] = Work.T - lo; vy = Math.Abs(vy) * 0.4; }
                if (vy > 0 && P[1] + hi >= Work.B)
                {
                    P[1] = Work.B - hi;
                    inAir = false;
                    airImpact = vy;
                    airVx = vx;
                    yield break;
                }
                yield return null;
            }
        }

        // ---------------------------------------------------------- 動作
        public IEnumerator ActIdle(double dur, bool face = true)
        {
            if (face) yield return TurnTo(0);
            foreach (var _ in Over(dur))
            {
                if (FollowWant()) yield break;
                Ground();
                yield return null;
            }
        }

        public IEnumerator ActLook()
        {
            yield return TurnTo(0);
            foreach (var target in new double[] { 315, 0, 45, 0 })
            {
                yield return TurnTo(target, 0.14);
                yield return ActIdle(Uniform(0.5, 1.0), false);
            }
        }

        public IEnumerator ActWalk(int direction = 0, double dist = 0, bool faceFront = true, bool events = true)
        {
            if (direction == 0)
            {
                double roomR = Work.R - P[0], roomL = P[0] - Work.L;
                direction = Rng.NextDouble() < roomR / Math.Max(roomR + roomL, 1) ? 1 : -1;
            }
            if (dist <= 0) dist = Uniform(1.5, 5.0) * U;
            yield return TurnTo(direction > 0 ? 90 : 270);
            double speed = WalkSpeed * U, phase = 0.0, moved = 0.0, hw = Rig.Hw;
            // 隨機邊走邊扔零食／跌倒
            double snackAt = events && OnSnack != null && Rng.NextDouble() < SnackChance ? Uniform(0.25, 0.75) * dist : -1;
            double tripAt = events && Rng.NextDouble() < TripChance ? Uniform(0.2, 0.9) * dist : -1;
            while (moved < dist)
            {
                if (snackAt >= 0 && snackAt <= moved)   // 不停下來，直接往身後扔
                {
                    snackAt = -1;
                    ThrowSnack(-direction);
                }
                if (tripAt >= 0 && tripAt <= moved)
                {
                    Stride = 0.0;
                    yield return ActTrip();
                    yield break;
                }
                double nx = P[0] + speed * Dt * direction;
                if (nx > Work.R - hw || nx < Work.L + hw)
                {
                    Stride = 0.0;
                    if (!events) break;
                    if (Plat != null && Rng.NextDouble() < 0.5)
                    {
                        yield return ActJumpDown(direction);
                        yield break;
                    }
                    direction = -direction;
                    yield return TurnTo(direction > 0 ? 90 : 270, 0.08);
                    continue;
                }
                P[0] = nx;
                moved += speed * Dt;
                phase += Dt * 2 * Math.PI * WalkStepHz;
                Gait = phase;
                Stride = WalkStride;
                Ground(Math.Abs(Math.Cos(phase)) * 0.016 * U);
                yield return null;
            }
            Stride = 0.0;
            foreach (var _ in Over(0.12))
            {
                Ground();
                yield return null;
            }
            if (faceFront) yield return TurnTo(0);
        }

        public IEnumerator ActSpin(int turns = 0)
        {
            if (turns == 0) turns = Choice(new[] { 1, 1, 2 });
            int d = Choice(new[] { 1, -1 });
            double start = Yaw, dur = 0.8 * turns;
            foreach (var p in Over(dur))
            {
                SetYaw(start + d * 360 * turns * Ease(p));
                Ground(4 * 0.12 * U * p * (1 - p));
                yield return null;
            }
            SetYaw(start);
            Kick(0.6 * U);
            yield return ActIdle(0.3, false);
        }

        public IEnumerator ActBounce() => ActBounce(new[] { 0.75, 0.45, 0.22 });

        public IEnumerator ActBounce(double[] heights)
        {
            yield return Crouch();
            foreach (var h in heights)
            {
                double v0 = Math.Sqrt(2 * G * h * U);
                yield return Airborne(0, -v0);
                Kick(airImpact);
            }
            yield return Settle(0.4);
        }

        public IEnumerator ActFrontflip()
        {
            yield return TurnTo(0);
            yield return Crouch(0.2, 0.22);
            double v0 = Math.Sqrt(2 * G * 1.3 * U);
            double tAir = 2 * v0 / G;
            yield return Airborne(0, -v0, 0, T0 =>
            {
                double p = Math.Min(1.0, T0 / (tAir * 0.9));
                double phi = 360 * Ease(p);
                var (view, vrot) = FlipViews[((PyRound(phi / 90.0) % 4) + 4) % 4];
                View = view;
                ViewRot = vrot;
                SqueezeY = 0.55 + 0.45 * Math.Abs(Math.Cos(2 * phi * Math.PI / 180));
            });
            SqueezeY = 1.0;
            SetYaw(0);
            Kick(airImpact);
            yield return Settle(0.45);
        }

        public IEnumerator ActSomersault(int direction = 0)
        {
            if (direction == 0) direction = Choice(new[] { 1, -1 });
            yield return TurnTo(direction > 0 ? 90 : 270);
            yield return Crouch(0.18, 0.2);
            double v0 = Math.Sqrt(2 * G * 1.0 * U);
            double tAir = 2 * v0 / G;
            double spin = direction * 360 / (tAir * 0.85);
            yield return Airborne(direction * 0.55 * U, -v0, spin, _ =>
            {
                if (Math.Abs(Rot) >= 360) Rot = 360.0 * direction;
            });
            Rot = Wrap180(Rot);
            Kick(airImpact);
            yield return Settle(0.3);
            yield return TurnTo(0);
        }

        public IEnumerator ActHang(bool fromDrag = false)
        {
            double targetY = Work.T + Rig.Dh + 0.03 * U;
            if (!fromDrag)
            {
                yield return TurnTo(0);
                yield return Crouch(0.18, 0.15);
                double vy = 0.0, x0 = P[0], t0 = T;
                flying = true;
                while (P[1] > targetY)
                {
                    vy = Math.Min(vy + 3.0 * U * Dt, 2.4 * U);
                    P[1] = Math.Max(targetY, P[1] - vy * Dt);
                    P[0] = x0 + Math.Sin((T - t0) * 4) * 0.04 * U;
                    yield return null;
                }
            }
            // 翻成倒立
            double r0 = Wrap180(Rot);
            double targetRot = r0 >= 0 ? 180.0 : -180.0;
            double y0 = P[1];
            foreach (var p in Over(0.45))
            {
                double e = Ease(p);
                Rot = r0 + (targetRot - r0) * e;
                P[1] = y0 + (targetY - y0) * e;
                yield return null;
            }
            Rot = 180.0;
            flying = false;
            var fv = FeetVec();
            double fx = P[0] + fv.Item1, fy = P[1] + fv.Item2;
            double top = Work.T;
            foreach (var p in Over(0.18))
            {
                PlaceFeet(fx, fy + (top - fy) * Ease(p));
                yield return null;
            }
            Kick(0.8 * U, 0.6);
            // 倒吊擺盪
            double T1 = 0.0;
            double dur = Uniform(5.0, 8.0);
            foreach (var p in Over(dur))
            {
                T1 += Dt;
                double amp = 4 + 12 * Math.Exp(-T1 * 0.6);
                Rot = 180 + amp * Math.Sin(T1 * 2 * Math.PI / 1.5);
                if (0.35 < p && p < 0.5) SetYaw(315);
                else if (0.55 < p && p < 0.7) SetYaw(45);
                else SetYaw(0);
                PlaceFeet(fx, top);
                yield return null;
            }
            SetYaw(0);
            // 放手：落下時半圈翻回正
            Rot = 180.0;
            double fallH = Math.Max(Work.B - P[1], 1);
            double tFall = Math.Sqrt(2 * fallH / G);
            double spin = 180 / Math.Max(tFall * 0.85, 0.15);
            yield return Airborne(0, 0, spin, _ =>
            {
                if (Rot >= 360) Rot = 360.0;
            });
            Rot = Wrap180(Rot);
            Kick(airImpact);
            yield return Settle(0.35);
        }

        public IEnumerator ActFall(double vx, double vy, double spin, bool keepRot = false)
        {
            if (!keepRot) ResetPose();
            while (true)
            {
                yield return Airborne(vx, vy, spin);
                double impact = airImpact;
                vx = airVx;
                Kick(impact);
                if (impact > 1.6 * U)
                {
                    vy = -impact * 0.42;
                    vx *= 0.7;
                    spin *= 0.5;
                }
                else break;
            }
            yield return Settle(0.4);
            yield return TurnTo(0);
        }

        public IEnumerator ActTrip()
        {
            if (!Rig.HasLegs(View)) yield return TurnTo(Choice(new[] { 90.0, 270.0 }));
            int d = Facing();
            Say("哇！", 1.0);
            foreach (var p in Over(0.3))   // 往前撲倒
            {
                Rot = d * 90 * Ease(p);
                P[0] += d * 0.5 * U * Dt;
                Ground(0.1 * U * Math.Sin(Math.PI * p));
                yield return null;
            }
            Rot = d * 90.0;
            Kick(1.4 * U);
            for (int i = 0; i < 6; i++)
                Spawn("dust", P[0] + d * 0.3 * U + Uniform(-0.25, 0.25) * U, Work.B - 2,
                    Uniform(-0.4, 0.4) * U, -Uniform(0.2, 0.5) * U, 1.5 * U, 0.6);
            foreach (var _ in Over(1.1))
            {
                Ground();
                yield return null;
            }
            Say(Choice(Lines["trip"]));
            yield return Settle(0.45);
            yield return TurnTo(0);
        }

        /// <summary>被點到的反應：轉過來、開心地跳一下、冒愛心。</summary>
        public IEnumerator ActTilt()
        {
            yield return TurnTo(0, 0.06);
            Spawn("heart", P[0], P[1] - 0.45 * U, 0, -0.3 * U, 0, 1.0);
            yield return Crouch(0.1, 0.1);
            double v0 = Math.Sqrt(2 * G * 0.3 * U);
            yield return Airborne(0, -v0);
            Kick(airImpact, 0.6);
            yield return Settle(0.25);
            yield return ActIdle(0.6, false);
        }

        /// <summary>換好衣服：轉一圈、冒星光。</summary>
        public IEnumerator ActChange()
        {
            for (int i = 0; i < 10; i++)
                Spawn("spark", P[0] + Uniform(-0.35, 0.35) * U, P[1] + Uniform(-0.45, 0.35) * U, 0, -0.12 * U, 0, 1.0);
            yield return ActSpin(1);
            Say("換好了！好看嗎？");
            yield return ActIdle(0.8, false);
        }

        bool FollowWant()
        {
            if (!(FollowEnabled && Auto) || !Cursor.HasValue || Dragging || Sleeping) return false;
            if (T - cursorMovedT > 1.2) return false;
            var (cx, cy) = Cursor.Value;
            if (!(Work.L <= cx && cx <= Work.R && Work.T - 50 <= cy && cy <= Work.B + 50)) return false;
            return Math.Abs(cx - P[0]) > FollowStart * U;
        }

        /// <summary>默默地左右走到滑鼠下面，停下來盯著看。</summary>
        IEnumerator ActFollow()
        {
            double hw = Rig.Hw, phase = 0.0;
            int direction = 0;
            if (Rng.NextDouble() < 0.15) Say(Choice(Lines["follow"]), 1.2);
            while (Cursor.HasValue && FollowEnabled)
            {
                double dx = Cursor.Value.x - P[0];
                if (Math.Abs(dx) < FollowStop * U || T - cursorMovedT > FollowIdleS) break;
                int d = dx > 0 ? 1 : -1;
                if (d != direction)
                {
                    Stride = 0.0;
                    yield return TurnTo(d > 0 ? 90 : 270, 0.07);
                    direction = d;
                }
                double nx = P[0] + FollowSpeed * U * Dt * d;
                if (nx > Work.R - hw || nx < Work.L + hw) break;
                P[0] = nx;
                phase += Dt * 2 * Math.PI * FollowStepHz;
                Gait = phase;
                Stride = WalkStride;
                Ground(Math.Abs(Math.Cos(phase)) * 0.016 * U);
                yield return null;
            }
            Stride = 0.0;
            yield return TurnTo(0);
            yield return ActIdle(0.6, false);
        }

        // ---------------------------------------------------------- 說話、粒子、視線
        public void Say(string text, double dur = 0)
        {
            SpeechText = text;
            speechUntil = T + (dur > 0 ? dur : 1.8 + 0.13 * text.Length);
        }

        public void Spawn(string kind, double x, double y, double vx = 0, double vy = 0, double g = 0, double life = 1.0)
        {
            if (ParticlesList.Count < 90)
                ParticlesList.Add(new Particle { Kind = kind, X = x, Y = y, Vx = vx, Vy = vy, Gr = g, Life = life, Ph = Uniform(0, 6.28) });
        }

        void UpdateParticles(double dt)
        {
            for (int i = ParticlesList.Count - 1; i >= 0; i--)
            {
                var q = ParticlesList[i];
                q.Age += dt;
                if (q.Age > q.Life)
                {
                    ParticlesList.RemoveAt(i);
                    continue;
                }
                q.Vy += q.Gr * dt;
                q.X += q.Vx * dt;
                q.Y += q.Vy * dt;
                if (q.Kind == "bubble" || q.Kind == "z") q.X += Math.Sin(q.Age * 5 + q.Ph) * 0.06 * U * dt;
            }
        }

        /// <summary>視線跟著滑鼠：眼睛位移；滑鼠離很遠時整個人轉向斜側。</summary>
        void UpdateLook(double dt)
        {
            string hv = null;
            bool ok = LookEnabled && !busyLook && Cursor.HasValue && !Dragging && Stride == 0 && !Sleeping
                      && View == "front" && Math.Abs(Wrap180(Rot)) < 3 && SqueezeY == 1.0;
            double dx = 0, dy = 0;
            if (ok)
            {
                dx = Cursor.Value.x - P[0];
                dy = Cursor.Value.y - (P[1] - 0.3 * U);
                double enter = 0.9 * U, leave = 0.6 * U;
                if (headView == "fl" && dx < -leave) hv = "fl";
                else if (headView == "fr" && dx > leave) hv = "fr";
                else if (dx < -enter) hv = "fl";
                else if (dx > enter) hv = "fr";
            }
            headView = hv;
            if (ok)
            {
                EyesX = Math.Abs(dx) < 0.2 * U ? 0 : (dx > 0 ? 1 : -1);
                EyesY = dy < -0.4 * U ? -1 : (dy > 0.35 * U ? 1 : 0);
            }
            else EyesX = EyesY = 0;
        }

        // ---------------------------------------------------------- 拖曳
        public void Grab(double x, double y)
        {
            action = null;
            Dragging = true;
            ResetPose();
            Plat = null;
            var (gx, gy) = Rot2(P[0] - x, P[1] - y, -Rot);
            grabOx = gx;
            grabOy = gy;
            mx = mPrevX = x;
            my = mPrevY = y;
            mVx = mVy = 0;
            rotV = 0;
        }

        public void DragTo(double x, double y)
        {
            mx = x;
            my = y;
        }

        void DragStep()
        {
            double dt = Dt;
            double nvx = (mx - mPrevX) / dt, nvy = (my - mPrevY) / dt;
            mPrevX = mx;
            mPrevY = my;
            double ovx = mVx, ovy = mVy;
            mVx = ovx + (nvx - ovx) * 0.5;
            mVy = ovy + (nvy - ovy) * 0.5;
            double ax = Math.Max(-9000, Math.Min(9000, (mVx - ovx) / dt));
            double ay = Math.Max(-9000, Math.Min(9000, (mVy - ovy) / dt));
            double L = Math.Max(Math.Sqrt(grabOx * grabOx + grabOy * grabOy), 0.15 * U);
            var (wx, wy) = Rot2(grabOx, grabOy, Rot);
            double beta = Wrap180(Math.Atan2(wy, wx) * 180 / Math.PI - 90) * Math.PI / 180;
            double gEff = G - ay;
            double acc = (-(gEff / L) * Math.Sin(beta) + (ax / L) * Math.Cos(beta)) * 57.2958 - 3.5 * rotV;
            rotV += acc * dt;
            rotV = Math.Max(-1500, Math.Min(1500, rotV));
            Rot += rotV * dt;
            (wx, wy) = Rot2(grabOx, grabOy, Rot);
            P[0] = mx + wx;
            P[1] = my + wy;
        }

        public void Release()
        {
            if (!Dragging) return;
            Dragging = false;
            double vx = Math.Max(-4 * U, Math.Min(4 * U, mVx));
            double vy = Math.Max(-5 * U, Math.Min(4 * U, mVy));
            double spin = Math.Max(-720, Math.Min(720, rotV * 0.6 + vx * 0.15));
            var (lo, _) = Extent();
            if (P[1] + lo - Work.T < 0.15 * U && Math.Abs(vy) < 1.5 * U) action = new Co(ActHang(true));
            else action = new Co(ActFall(vx, vy, spin, true));
        }
    }
}
