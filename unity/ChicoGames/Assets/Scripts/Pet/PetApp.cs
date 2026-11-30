using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Chico.Pet
{
    /// <summary>
    /// 桌寵模式：一個蓋住「她所在螢幕」工作區、透明、置頂、平常可以點穿的視窗。
    /// 滑鼠移到 Chico、零食、小狸貓或面板上時才接收點擊；她被拖到別的螢幕時，視窗跟著搬過去。
    /// 在 Unity 編輯器裡執行時不動視窗，直接在 Game 視窗裡跑（方便測試）。
    /// </summary>
    public partial class PetApp : MonoBehaviour
    {
        public static readonly string[] OutfitNames = { "洋裝", "水手服" };

        IntPtr hwnd;
        Win32.RECT wa;               // 視窗在螢幕上的位置（= 她所在螢幕的工作區）
        bool desktop;                // 真的在桌面上（不是在編輯器裡）
        bool clickThrough;
        ChicoRig rig;
        PetBrain pet;
        PixBuf frame;
        Texture2D tex;
        Color32[] scratch;
        int frameX, frameY;
        int outfit;
        float topmostT, gameCheckT;
        int showFrames = -1;   // 視窗改大小後先藏著，等幾格透明畫面畫好再顯示（不然會閃一整片白）
        float showT;
        Care care;
        SnackField snacks;
        ToyBox toybox;
        AudioSource audioSrc;
        bool soundOn = true;

        // 滑鼠
        bool leftPrev, rightPrev, hitPrev;
        (int x, int y)? press;
        bool dragged, skipRelease;
        float lastClickTime = -10f;
        (int x, int y) lastClickPos;
        (int x, int y) cursor;

        // 說話泡泡
        GUIStyle bubbleStyle, bubbleStyle2x;
        readonly Dictionary<int, (string text, Texture2D tex, List<string> lines, int w, int h)> bubbles =
            new Dictionary<int, (string, Texture2D, List<string>, int, int)>();

        // 小遊戲（同一個執行檔，用 -game 參數開另一個視窗）
        Process gameProc;

        static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChicoPet");

        Work WorkAt(double x, double y)
        {
            if (!desktop) return new Work(0, 0, Screen.width, Screen.height);
            var r = Win32.WorkAreaAt((int)Math.Round(x), (int)Math.Round(y), out _);
            return new Work(r.Left, r.Top, r.Right, r.Bottom);
        }

        void Start()
        {
            Application.targetFrameRate = 30;
            QualitySettings.vSyncCount = 0;
            Application.runInBackground = true;
            Application.logMessageReceived += LogError;
            Input.imeCompositionMode = IMECompositionMode.On;   // 輸入框可以打中文

            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.cullingMask = 0;
            cam.orthographic = true;
            cam.gameObject.AddComponent<AudioListener>();   // 沒有 AudioListener 會聽不到跳舞的音樂
            audioSrc = cam.gameObject.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false;

            desktop = !Application.isEditor;
            if (desktop) SetupWindow();
            else wa = new Win32.RECT { Left = 0, Top = 0, Right = Screen.width, Bottom = Screen.height };

            outfit = LoadOutfit();
            rig = new ChicoRig(outfit);
            care = new Care(Path.Combine(DataDir, "state.json"));
            pet = new PetBrain(rig, WorkAt) { Care = care };
            snacks = new SnackField(Path.Combine(DataDir, "snacks.json"), WorkAt);
            toybox = new ToyBox(pet, WorkAt);
            pet.OnSnack = (x, y, vx, vy) => snacks.Add(x, y, vx, vy);
            pet.OnSound = PlaySound;
            if (desktop)
            {
                pet.WindowsFn = Win32.ListWindows;
                pet.WinRectFn = Win32.WinRect;
            }
            frame = new PixBuf(ChicoRig.WinN, ChicoRig.WinN);
            scratch = new Color32[frame.C.Length];
            tex = new Texture2D(ChicoRig.WinN, ChicoRig.WinN, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };

            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "--home") >= 0) Invoke(nameof(OpenHome), 0.6f);
            if (Array.IndexOf(args, "--noauto") >= 0) pet.Auto = pet.FollowEnabled = false;   // 測試用：不自己亂跑
            int di = Array.IndexOf(args, "--do");
            if (di >= 0 && di + 1 < args.Length) Invoke(nameof(DoFromArgs), 2.5f);
        }

        void DoFromArgs()
        {
            var args = Environment.GetCommandLineArgs();
            DoAction(args[Array.IndexOf(args, "--do") + 1]);
        }

        // ---------------------------------------------------------- 視窗
        /// <summary>Unity 一建立視窗就先藏起來：預設的 480×720 視窗和還沒變透明的畫面都不要讓人看到。</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void HideAtLaunch()
        {
            if (Application.isEditor || Array.IndexOf(Environment.GetCommandLineArgs(), "-game") >= 0) return;
            var h = Win32.FindMainWindow();
            if (h != IntPtr.Zero) Win32.ShowWindow(h, Win32.SW_HIDE);
        }

        void SetupWindow()
        {
            hwnd = Win32.FindMainWindow();
            if (hwnd == IntPtr.Zero)
            {
                Debug.LogError("找不到 Unity 主視窗，桌寵無法變透明");
                return;
            }
            clickThrough = true;
            ApplyTransparency();
            MoveWindowTo(Win32.PrimaryWorkArea(), force: true);
        }

        void ApplyTransparency()
        {
            Win32.SetWindowLongPtr(hwnd, Win32.GWL_STYLE, new IntPtr(unchecked((int)Win32.WS_POPUP)));
            var m = new Win32.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            Win32.DwmExtendFrameIntoClientArea(hwnd, ref m);
            SetClickThrough(clickThrough, force: true);
        }

        void MoveWindowTo(Win32.RECT r, bool force = false)
        {
            wa = r;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (!force && Screen.width == w && Screen.height == h && showFrames < 0)
            {
                // 解析度沒變：只要把無邊框樣式和位置補回來，不用藏起來
                ApplyTransparency();
                PlaceWindow();
            }
            else
            {
                // 先藏起來再改大小：新擴出來的區域在 Unity 畫出透明畫面前是白的
                Win32.ShowWindow(hwnd, Win32.SW_HIDE);
                if (force) Screen.SetResolution(w - 1, h, FullScreenMode.Windowed);
                Screen.SetResolution(w, h, FullScreenMode.Windowed);
                PlaceWindow();
                showFrames = 4;
                showT = 0.3f;
            }
            Debug.Log($"Chico 桌寵視窗：({r.Left},{r.Top})-({r.Right},{r.Bottom})");
        }

        void PlaceWindow() =>
            Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, wa.Left, wa.Top, wa.Right - wa.Left, wa.Bottom - wa.Top,
                               Win32.SWP_FRAMECHANGED | Win32.SWP_NOACTIVATE);

        /// <summary>她跑到別的螢幕時，把透明視窗搬到那個螢幕。</summary>
        void FollowMonitor()
        {
            if (!desktop || hwnd == IntPtr.Zero) return;
            var r = Win32.WorkAreaAt((int)pet.P[0], (int)pet.P[1], out _);
            if (r.Left != wa.Left || r.Top != wa.Top || r.Right != wa.Right || r.Bottom != wa.Bottom)
            {
                var old = wa;
                MoveWindowTo(r);
                ShiftPanels(old.Left - r.Left, old.Top - r.Top);
            }
        }

        void SetClickThrough(bool on, bool force = false)
        {
            if (!desktop || hwnd == IntPtr.Zero || (on == clickThrough && !force)) return;
            clickThrough = on;
            uint ex = Win32.WS_EX_LAYERED | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST;
            if (on) ex |= Win32.WS_EX_TRANSPARENT;
            Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(unchecked((int)ex)));
            // 分層視窗一定要設過屬性才會顯示；整體不透明度 255，透明與否交給 DWM 看每個像素的 alpha
            Win32.SetLayeredWindowAttributes(hwnd, 0, 255, Win32.LWA_ALPHA);
        }

        (int x, int y) CursorPos()
        {
            if (desktop)
            {
                Win32.GetCursorPos(out var p);
                return (p.X, p.Y);
            }
            var mp = Input.mousePosition;
            return ((int)mp.x, Screen.height - 1 - (int)mp.y);
        }

        bool LeftDown() => desktop ? Win32.KeyDown(Win32.VK_LBUTTON) : Input.GetMouseButton(0);
        bool RightDown() => desktop ? Win32.KeyDown(Win32.VK_RBUTTON) : Input.GetMouseButton(1);

        /// <summary>游標下是不是 Chico 不透明的點。</summary>
        bool OverPet(int x, int y)
        {
            int W = rig.W;
            int lx = x - frameX, ly = y - frameY;
            if (lx < 0 || ly < 0 || lx >= W || ly >= W) return false;
            int nx = (int)((lx + 0.5) * ChicoRig.WinN / W), ny = (int)((ly + 0.5) * ChicoRig.WinN / W);
            return frame[nx, ny].a > 0;
        }

        bool OverPanel(int x, int y) => PanelAt(x - wa.Left, y - wa.Top);

        // ---------------------------------------------------------- 每格
        void Update()
        {
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 1 / 240f, 1 / 15f);
            if (desktop && hwnd != IntPtr.Zero)
            {
                if (showFrames > 0)
                {
                    showFrames--;
                    showT -= Time.unscaledDeltaTime;
                    if (showFrames <= 0 && showT > 0) showFrames = 1;
                    if (showFrames == 0)
                    {
                        showFrames = -1;
                        // Screen.SetResolution 會把 Unity 的標題列樣式加回去、DWM 透明也會掉：顯示前重設
                        ApplyTransparency();
                        PlaceWindow();
                        Win32.ShowWindow(hwnd, Win32.SW_SHOWNOACTIVATE);
                    }
                }
                // 按「顯示桌面」(Win+D) 會把她縮到最小，自己還原回來（還原後大小會亂掉，重新蓋滿工作區）
                else if (Win32.IsIconic(hwnd))
                {
                    Win32.ShowWindow(hwnd, Win32.SW_HIDE);
                    Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
                    Win32.ShowWindow(hwnd, Win32.SW_HIDE);
                    MoveWindowTo(wa, force: true);   // 跟啟動時一樣重設一次（藏著改大小、畫好再顯示）
                }
            }
            cursor = CursorPos();
            pet.Cursor = (cursor.x, cursor.y);
            HandleMouse(cursor);
            toybox.Update(dt);
            snacks.Update(dt, pet.G);
            pet.Step(dt);
            FollowMonitor();
            (frameX, frameY) = pet.Frame(frame);
            frame.Upload(tex, scratch);

            bool hit = OverPanel(cursor.x, cursor.y) || OverPet(cursor.x, cursor.y) ||
                       toybox.Hit(cursor.x, cursor.y) != null || snacks.Hit(cursor.x, cursor.y) != null;
            // 按著滑鼠（拖曳中）時不要切成點穿，否則放開的事件會跑到別的視窗
            SetClickThrough(!(hit || press.HasValue || pet.Dragging || toybox.Dragging != null || homeDrag.HasValue));
            hitPrev = hit;

            topmostT += dt;
            if (desktop && topmostT > 2f)
            {
                topmostT = 0f;
                Win32.SetWindowPos(hwnd, Win32.HWND_TOPMOST, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
            }
            gameCheckT += dt;
            if (gameCheckT > 0.15f)
            {
                gameCheckT = 0f;
                CheckGame();
            }
        }

        void HandleMouse((int x, int y) cur)
        {
            bool left = LeftDown(), right = RightDown();
            float now = Time.unscaledTime;
            // 按下：只有游標原本就在可以點的東西上才算（那時視窗不是點穿的，點擊是給我們的）
            if (left && !leftPrev && hitPrev && !OverPanel(cur.x, cur.y))
            {
                if (OverPet(cur.x, cur.y))
                {
                    bool dbl = now - lastClickTime < Win32Safe.DoubleClickSeconds &&
                               Math.Abs(cur.x - lastClickPos.x) + Math.Abs(cur.y - lastClickPos.y) < 8;
                    lastClickTime = now;
                    lastClickPos = cur;
                    press = cur;
                    dragged = false;
                    if (dbl) OnDouble();
                }
                else
                {
                    var toy = toybox.Hit(cur.x, cur.y);
                    if (toy != null) toybox.Press(toy, cur.x, cur.y, now);
                    else
                    {
                        var sn = snacks.Hit(cur.x, cur.y);
                        if (sn != null) snacks.Remove(sn);
                    }
                }
            }
            if (left && toybox.Dragging != null) toybox.Motion(cur.x, cur.y, now);
            if (!left && leftPrev) toybox.Release();
            if (left && press.HasValue)
            {
                if (!dragged)
                {
                    var p = press.Value;
                    if (Math.Abs(cur.x - p.x) + Math.Abs(cur.y - p.y) >= 5)
                    {
                        dragged = true;
                        pet.Grab(p.x, p.y);
                        pet.Say("哇～飛起來了！", 1.4);
                    }
                }
                if (dragged) pet.DragTo(cur.x, cur.y);
            }
            if (!left && leftPrev && press.HasValue)
            {
                press = null;
                if (dragged) pet.Release();
                else if (skipRelease) skipRelease = false;
                else if (pet.Sleeping) pet.WakeReq = true;
                else
                {
                    pet.Say(pet.Choice(PetBrain.Lines["click"]));
                    care.Add("mood", 2);
                    pet.Run(pet.ActTilt());
                }
                dragged = false;
            }
            if (right && !rightPrev && OverPet(cur.x, cur.y) && !OverPanel(cur.x, cur.y) && !press.HasValue) ShowMenu(cur);
            leftPrev = left;
            rightPrev = right;
        }

        void OnDouble()
        {
            skipRelease = true;
            OpenHome();
        }

        // ---------------------------------------------------------- 畫面
        void OnGUI()
        {
            if (Event.current.type == EventType.Repaint && tex != null)
            {
                foreach (var it in snacks.Items)
                {
                    if (SnackField.Hidden(it)) continue;
                    var r = snacks.ScreenRect(it);
                    GUI.DrawTexture(new Rect(Mathf.Round(r.x) - wa.Left, Mathf.Round(r.y) - wa.Top, r.width, r.height), it.Tex);
                }
                foreach (var t in pet.Toys)
                {
                    if (t.Carried) continue;
                    var r = toybox.ScreenRect(t);
                    GUI.DrawTexture(new Rect(Mathf.Round(r.x) - wa.Left, Mathf.Round(r.y) - wa.Top, r.width, r.height), toybox.Tex(t));
                }
                int W = rig.W;
                GUI.DrawTexture(new Rect(frameX - wa.Left, frameY - wa.Top, W, W), tex);
                if (pet.SpeechText != null)
                {
                    var b = Bubble(pet.SpeechText, 1);
                    int x = (int)Math.Min(Math.Max(pet.P[0] - b.w / 2.0, wa.Left), wa.Right - b.w);
                    int y = (int)Math.Max(pet.P[1] + pet.Extent().lo - (b.h + 4) + 4, wa.Top);
                    DrawBubble(pet.SpeechText, 1, x - wa.Left, y - wa.Top);
                }
            }
            DrawPanels();
        }

        // ---------------------------------------------------------- 說話泡泡
        const int BubbleLh = 13;

        GUIStyle BubbleStyle(int k)
        {
            if (bubbleStyle == null)
            {
                var font = Resources.Load<Font>("Fonts/Cubic_11");
                bubbleStyle = new GUIStyle { font = font, fontSize = 11, wordWrap = false, richText = false };
                bubbleStyle.normal.textColor = new Color32(52, 46, 64, 255);
                bubbleStyle2x = new GUIStyle(bubbleStyle) { fontSize = 22 };
            }
            return k == 2 ? bubbleStyle2x : bubbleStyle;
        }

        /// <summary>白底、深色外框、下方小尾巴的泡泡；k = 放大倍率。回傳原生尺寸（不含尾巴）。</summary>
        (string text, Texture2D tex, List<string> lines, int w, int h) Bubble(string text, int k)
        {
            if (bubbles.TryGetValue(k, out var b) && b.text == text) return b;
            if (b.tex != null) Destroy(b.tex);
            var lines = new List<string>();
            for (int i = 0; i < text.Length; i += 14) lines.Add(text.Substring(i, Math.Min(14, text.Length - i)));
            if (lines.Count == 0) lines.Add("");
            int tw = 0;
            foreach (var ln in lines) tw = Math.Max(tw, Mathf.CeilToInt(BubbleStyle(1).CalcSize(new GUIContent(ln)).x));
            int w = tw + 8, h = BubbleLh * lines.Count + 5;
            b = (text, MakeBubble(w, h), lines, w, h);
            bubbles[k] = b;
            return b;
        }

        void DrawBubble(string text, int k, int x, int y)
        {
            var b = Bubble(text, k);
            GUI.DrawTexture(new Rect(x, y, b.w * k, (b.h + 4) * k), b.tex);
            for (int i = 0; i < b.lines.Count; i++)
                GUI.Label(new Rect(x + 4 * k, y + (2 + i * BubbleLh) * k, b.w * k, (BubbleLh + 2) * k), b.lines[i], BubbleStyle(k));
        }

        static Texture2D MakeBubble(int w, int h)
        {
            var b = new PixBuf(w, h + 4);
            var fill = new Color32(250, 250, 252, 255);
            var o = new Color32(38, 46, 48, 255);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if ((x >= 1 && x <= w - 2) || (y >= 1 && y <= h - 2)) b[x, y] = fill;
            for (int x = 2; x <= w - 3; x++) { b[x, 0] = o; b[x, h - 1] = o; }
            for (int y = 2; y <= h - 3; y++) { b[0, y] = o; b[w - 1, y] = o; }
            b[1, 1] = o; b[w - 2, 1] = o; b[1, h - 2] = o; b[w - 2, h - 2] = o;
            int cx = w / 2;
            var tail = new[] { (-2, 2), (-1, 1), (0, 0) };
            for (int i = 0; i < 3; i++)
            {
                int y = h - 1 + i;
                for (int x = cx + tail[i].Item1; x <= cx + tail[i].Item2; x++) b[x, y] = fill;
                b[cx + tail[i].Item1 - 1, y] = o;
                b[cx + tail[i].Item2 + 1, y] = o;
            }
            b[cx, h + 2] = o;
            var t = new Texture2D(w, h + 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            b.Upload(t, new Color32[b.C.Length]);
            return t;
        }

        // ---------------------------------------------------------- 聲音
        void PlaySound(string name)
        {
            if (name == null || !soundOn)
            {
                audioSrc.Stop();
                return;
            }
            audioSrc.clip = Music.Dance();
            audioSrc.Play();
        }

        // ---------------------------------------------------------- 右鍵選單
        enum Cmd
        {
            None, Home = 1, Chat, Bubble, Stars,
            Eat = 10, Bath, Sleep, Wake, Climb, JumpDown, Trip, Dance, Wish,
            ToyOut = 30, Plush, Toss, ToysOff,
            WalkL = 40, WalkR, Spin, Look, Bounce, Frontflip, Somersault, Hang, Plant,
            ClearSnacks = 60,
            Outfit0 = 100, Look2 = 200, Sound, Follow, Auto, Autostart, Quit = 300,
        }

        void ShowMenu((int x, int y) cur)
        {
            if (!desktop)
            {
                DoAction("spin");
                return;
            }
            var menu = Win32.CreatePopupMenu();
            void Item(IntPtr m, Cmd id, string text, bool check = false) =>
                Win32.AppendMenu(m, Win32.MF_STRING | (check ? Win32.MF_CHECKED : 0), (UIntPtr)(uint)id, text);
            void Sep(IntPtr m) => Win32.AppendMenu(m, Win32.MF_SEPARATOR, UIntPtr.Zero, null);
            void Sub(IntPtr m, IntPtr sub, string text) => Win32.AppendMenu(m, Win32.MF_POPUP, (UIntPtr)(ulong)sub.ToInt64(), text);
            Item(menu, Cmd.Home, "打開夢幻甜點屋");
            Item(menu, Cmd.Chat, "跟她說話…");
            Item(menu, Cmd.Bubble, "小遊戲：泡泡射擊");
            Item(menu, Cmd.Stars, "小遊戲：接點心");
            Sep(menu);
            Item(menu, Cmd.Eat, "餵食");
            Item(menu, Cmd.Bath, "洗澡");
            Item(menu, Cmd.Sleep, "睡覺");
            Item(menu, Cmd.Wake, "叫醒");
            Item(menu, Cmd.Climb, "爬視窗");
            Item(menu, Cmd.JumpDown, "從視窗跳下來");
            Item(menu, Cmd.Trip, "跌倒");
            Item(menu, Cmd.Dance, "跳舞");
            Item(menu, Cmd.Wish, "許願");
            var toys = Win32.CreatePopupMenu();
            Item(toys, Cmd.ToyOut, "拿出小狸貓");
            Item(toys, Cmd.Plush, "抱小狸貓");
            Item(toys, Cmd.Toss, "拋小狸貓");
            Sep(toys);
            Item(toys, Cmd.ToysOff, "收起玩具");
            Sub(menu, toys, "玩具");
            Sep(menu);
            var more = Win32.CreatePopupMenu();
            Item(more, Cmd.WalkL, "往左走");
            Item(more, Cmd.WalkR, "往右走");
            Item(more, Cmd.Spin, "轉一圈");
            Item(more, Cmd.Look, "東張西望");
            Item(more, Cmd.Bounce, "彈跳");
            Item(more, Cmd.Frontflip, "前空翻");
            Item(more, Cmd.Somersault, "側翻");
            Item(more, Cmd.Hang, "倒吊");
            Item(more, Cmd.Plant, "扔零食");
            Sub(menu, more, "更多動作");
            var wardrobe = Win32.CreatePopupMenu();
            for (int i = 0; i < OutfitNames.Length; i++) Item(wardrobe, Cmd.Outfit0 + i, OutfitNames[i], i == outfit);
            Sub(menu, wardrobe, "換裝");
            Item(menu, Cmd.ClearSnacks, "清掉地上的零食");
            Sep(menu);
            Item(menu, Cmd.Look2, "視線跟著滑鼠", pet.LookEnabled);
            Item(menu, Cmd.Sound, "聲音", soundOn);
            Item(menu, Cmd.Follow, "跟著滑鼠走", pet.FollowEnabled);
            Item(menu, Cmd.Auto, "自動行動", pet.Auto);
            Item(menu, Cmd.Autostart, "開機自動啟動", Autostart.Enabled);
            Sep(menu);
            Item(menu, Cmd.Quit, "關閉");

            Win32.SetForegroundWindow(hwnd);
            var cmd = (Cmd)Win32.TrackPopupMenuEx(menu, Win32.TPM_RETURNCMD | Win32.TPM_RIGHTBUTTON, cur.x, cur.y, hwnd, IntPtr.Zero);
            Win32.PostMessage(hwnd, Win32.WM_NULL, IntPtr.Zero, IntPtr.Zero);
            Win32.DestroyMenu(menu);   // 子選單會一起刪掉
            // 選單是模態的，期間收不到放開按鍵；重設狀態避免誤判成點擊
            leftPrev = Win32.KeyDown(Win32.VK_LBUTTON);
            rightPrev = Win32.KeyDown(Win32.VK_RBUTTON);
            press = null;

            switch (cmd)
            {
                case Cmd.Home: OpenHome(); break;
                case Cmd.Chat: OpenChat(); break;
                case Cmd.Bubble: OpenGame("bubble"); break;
                case Cmd.Stars: OpenGame("stars"); break;
                case Cmd.Eat: DoAction("eat"); break;
                case Cmd.Bath: DoAction("bath"); break;
                case Cmd.Sleep: DoAction("sleep"); break;
                case Cmd.Wake: DoAction("wake"); break;
                case Cmd.Climb: DoAction("climb"); break;
                case Cmd.JumpDown: DoAction("jump_down"); break;
                case Cmd.Trip: DoAction("trip"); break;
                case Cmd.Dance: DoAction("dance"); break;
                case Cmd.Wish: DoAction("wish"); break;
                case Cmd.ToyOut: DoAction("toy_plush"); break;
                case Cmd.Plush: DoAction("plush"); break;
                case Cmd.Toss: DoAction("toss"); break;
                case Cmd.ToysOff: DoAction("toys_off"); break;
                case Cmd.WalkL: DoAction("walk_l"); break;
                case Cmd.WalkR: DoAction("walk_r"); break;
                case Cmd.Spin: DoAction("spin"); break;
                case Cmd.Look: DoAction("look"); break;
                case Cmd.Bounce: DoAction("bounce"); break;
                case Cmd.Frontflip: DoAction("frontflip"); break;
                case Cmd.Somersault: DoAction("somersault"); break;
                case Cmd.Hang: DoAction("hang"); break;
                case Cmd.Plant: DoAction("plant"); break;
                case Cmd.ClearSnacks: snacks.Clear(); break;
                case Cmd.Look2: pet.LookEnabled = !pet.LookEnabled; break;
                case Cmd.Sound:
                    soundOn = !soundOn;
                    if (!soundOn) PlaySound(null);
                    break;
                case Cmd.Follow: pet.FollowEnabled = !pet.FollowEnabled; break;
                case Cmd.Auto: pet.Auto = !pet.Auto; break;
                case Cmd.Autostart:
                    bool on = !Autostart.Enabled;
                    if (Autostart.Set(on)) pet.Say(on ? "每天開機都能見到我囉！" : "好～", 1.6);
                    break;
                case Cmd.Quit: Application.Quit(); break;
                default:
                    if (cmd >= Cmd.Outfit0 && cmd < Cmd.Outfit0 + OutfitNames.Length) SetOutfit(cmd - Cmd.Outfit0);
                    break;
            }
        }

        public void DoAction(string name)
        {
            Debug.Log("Chico 動作：" + name);
            switch (name)
            {
                case "wake":
                    if (pet.Sleeping) pet.WakeReq = true;
                    else pet.Say("我醒著啦！");
                    return;
                case "talk":
                    OpenHome();
                    pet.Say("歡迎來我家！剛好烤好餅乾了～", 2.2);
                    return;
                case "toys_off": toybox.Clear(); return;
                case "toy_plush": toybox.Add(); return;
                case "outfit": SetOutfit((outfit + 1) % OutfitNames.Length); return;
                case "game": OpenGame("bubble"); return;
                case "stars": OpenGame("stars"); return;
            }
            if (name == "sleep" && pet.Sleeping) return;
            if ((name == "plush" || name == "toss") && pet.Toys.Count == 0) toybox.Add();
            if (name == "jump_down" && !pet.OnPlatform)
            {
                pet.Say("我已經在地上了～");
                return;
            }
            if (name == "climb" && pet.OnPlatform)
            {
                pet.Say("我已經在上面了！");
                return;
            }
            switch (name)
            {
                case "eat": pet.Run(pet.ActEat()); break;
                case "bath": pet.Run(pet.ActBath()); break;
                case "sleep": pet.Run(pet.ActSleep()); break;
                case "climb": pet.Run(pet.ActClimb()); break;
                case "jump_down": pet.Run(pet.ActJumpDown()); break;
                case "dance": pet.Run(pet.ActDance()); break;
                case "wish": pet.Run(pet.ActWish()); break;
                case "plush": pet.Run(pet.ActHugPlush()); break;
                case "toss": pet.Run(pet.ActTossPlush()); break;
                case "plant": pet.Run(pet.ActPlant()); break;
                case "walk": pet.Run(pet.ActWalk()); break;
                case "walk_l": pet.Run(pet.ActWalk(-1, 4 * pet.U)); break;
                case "walk_r": pet.Run(pet.ActWalk(1, 4 * pet.U)); break;
                case "spin": pet.Run(pet.ActSpin(1)); break;
                case "look": pet.Run(pet.ActLook()); break;
                case "bounce": pet.Run(pet.ActBounce()); break;
                case "frontflip": pet.Run(pet.ActFrontflip()); break;
                case "somersault": pet.Run(pet.ActSomersault()); break;
                case "hang": pet.Run(pet.ActHang()); break;
                case "trip": pet.Run(pet.ActTrip()); break;
            }
        }

        /// <summary>跟她說話：回一句話，關鍵字會讓她做對應的動作。</summary>
        void SayTo(string text)
        {
            var (reply, act) = Talk.Respond(text, pet.Rng);
            pet.Say(reply);
            care.Add("mood", 1);
            if (act != null) StartCoroutine(Later(0.9f, () => DoAction(act)));
        }

        static System.Collections.IEnumerator Later(float sec, Action a)
        {
            yield return new WaitForSecondsRealtime(sec);
            a();
        }

        // ---------------------------------------------------------- 換裝
        void SetOutfit(int i, bool animate = true)
        {
            outfit = i;
            rig = new ChicoRig(i);
            pet.SetRig(rig);
            try
            {
                Directory.CreateDirectory(DataDir);
                File.WriteAllText(Path.Combine(DataDir, "outfit.json"), "{\"outfit\": \"" + OutfitNames[i] + "\"}");
            }
            catch (Exception e) { Debug.LogWarning("存換裝失敗：" + e.Message); }
            if (animate) pet.Run(pet.ActChange());
        }

        static int LoadOutfit()
        {
            try
            {
                var m = Regex.Match(File.ReadAllText(Path.Combine(DataDir, "outfit.json")), "\"outfit\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                if (m.Success)
                {
                    int i = Array.IndexOf(OutfitNames, Regex.Unescape(m.Groups[1].Value));
                    if (i >= 0) return i;
                }
            }
            catch (Exception) { }
            return 0;
        }

        // ---------------------------------------------------------- 小遊戲
        [Serializable] class Round { public string game; public int score; public int stars; public bool reached; }
        [Serializable] class Rounds { public List<Round> rounds = new List<Round>(); }

        string ResultPath => Path.Combine(DataDir, "unity_result.json");

        void OpenGame(string kind)
        {
            if (gameProc != null && !gameProc.HasExited)
            {
                pet.Say("已經在玩了啦～", 1.4);
                return;
            }
            if (Application.isEditor)
            {
                pet.Say("建置之後才能開小遊戲喔～", 1.8);
                return;
            }
            try
            {
                Directory.CreateDirectory(DataDir);
                if (File.Exists(ResultPath)) File.Delete(ResultPath);
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                var psi = new ProcessStartInfo(exe,
                    $"-game {kind} -outfit {outfit} -result \"{ResultPath}\" -logFile \"{Path.Combine(DataDir, "game.log")}\"")
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(exe),
                };
                gameProc = Process.Start(psi);
                pet.Say(kind == "bubble" ? "來射泡泡吧！" : "一起接點心！", 1.4);
            }
            catch (Exception e)
            {
                Debug.LogError("開小遊戲失敗：" + e);
                pet.Say("小遊戲打不開耶…", 1.8);
            }
        }

        void CheckGame()
        {
            if (gameProc == null || !gameProc.HasExited) return;
            gameProc.Dispose();
            gameProc = null;
            Rounds r = null;
            try
            {
                if (File.Exists(ResultPath)) r = JsonUtility.FromJson<Rounds>(File.ReadAllText(ResultPath));
            }
            catch (Exception) { }
            if (r == null || r.rounds == null || r.rounds.Count == 0) return;
            int mood = 0;
            foreach (var x in r.rounds)
            {
                if (x.game == "bubble") mood += 2 + x.score / 300;
                else
                {
                    mood += 2 + x.score / 4;
                    care.Add("hunger", Math.Min(10, x.score / 3));
                }
            }
            care.Add("mood", Math.Min(20, mood));
            var last = r.rounds[r.rounds.Count - 1];
            if (last.game == "bubble")
                pet.Say($"拿到 {last.score} 分！" + (r.rounds.Exists(x => x.reached) ? "全部清光光～" : "下次會更好！"));
            else
                pet.Say($"接到 {last.score} 個點心！好飽～");
        }

        // ---------------------------------------------------------- 結束、錯誤記錄
        void OnApplicationQuit()
        {
            PlaySound(null);
            snacks?.Save();
            care?.Save();
        }

        static void LogError(string msg, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            try
            {
                Directory.CreateDirectory(DataDir);
                File.AppendAllText(Path.Combine(DataDir, "error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + msg + "\n" + stack + "\n");
            }
            catch (Exception) { }
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= LogError;
        }
    }

    static class Win32Safe
    {
        static float? dbl;

        public static float DoubleClickSeconds
        {
            get
            {
                if (dbl == null)
                {
                    try { dbl = Win32.GetDoubleClickTime() / 1000f; }
                    catch (Exception) { dbl = 0.5f; }
                }
                return dbl.Value;
            }
        }
    }

    /// <summary>開機自動啟動：在 Windows 啟動資料夾放（或移除）一個執行 Chico.exe 的捷徑。</summary>
    static class Autostart
    {
        static string Lnk => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Chico 桌寵.lnk");

        public static bool Enabled => File.Exists(Lnk);

        public static bool Set(bool on)
        {
            try
            {
                if (!on)
                {
                    if (File.Exists(Lnk)) File.Delete(Lnk);
                    return true;
                }
                if (Application.isEditor) return false;
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                string Q(string s) => s.Replace("'", "''");
                string ps = $"$s=New-Object -ComObject WScript.Shell; $l=$s.CreateShortcut('{Q(Lnk)}'); " +
                            $"$l.TargetPath='{Q(exe)}'; $l.WorkingDirectory='{Q(Path.GetDirectoryName(exe))}'; " +
                            $"$l.IconLocation='{Q(exe)},0'; $l.Description='Chico 桌寵'; $l.Save()";
                var psi = new ProcessStartInfo("powershell", "-NoProfile -Command \"" + ps.Replace("\"", "\\\"") + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                using (var p = Process.Start(psi)) p.WaitForExit(10000);
                return Enabled;
            }
            catch (Exception e)
            {
                Debug.LogWarning("設定開機自動啟動失敗：" + e.Message);
                return false;
            }
        }
    }
}
