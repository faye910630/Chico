using System;
using System.Collections.Generic;
using UnityEngine;

namespace Chico.Pet
{
    /// <summary>
    /// 桌寵上的點陣面板（畫在透明視窗裡，可以拖標題列移動）：
    /// 夢幻甜點屋（雙擊她）、跟她說話。按鈕、輸入框都是 Cubic 11 點陣字＋藍綠檸檬點陣框。
    /// 甜點屋是 RPG 畫面：整片場景當背景，左上狀態、右上輸入框、左邊選單、右邊半身立繪、下方對話框。
    /// </summary>
    public partial class PetApp
    {
        // 藍綠＋檸檬黃
        static readonly Color32 UiBg = new Color32(0xd8, 0xf4, 0xee, 255);
        static readonly Color32 UiFill = new Color32(0xff, 0xf9, 0xe0, 255);
        static readonly Color32 UiLine = new Color32(0x3a, 0xa8, 0x9a, 255);
        static readonly Color32 UiLine2 = new Color32(0xc8, 0xef, 0xe6, 255);
        static readonly Color32 UiHover = new Color32(0xff, 0xe9, 0xa0, 255);
        static readonly Color32 UiText = new Color32(0x1f, 0x5f, 0x5a, 255);
        static readonly Color32 UiHi = new Color32(0xc9, 0xa0, 0x14, 255);
        static readonly Color32 UiBarBg = new Color32(200, 239, 230, 255);

        class Panel
        {
            public string Title;
            public Rect R;   // 視窗座標
            public bool Open;
        }

        readonly Panel home = new Panel { Title = "夢幻甜點屋 — Chico" };
        readonly Panel chat = new Panel { Title = "跟Chico說話" };
        Panel draggingPanel;
        Vector2 dragOffset;
        GUIStyle sBtn, sBtnOn, sEntry, sEntryLg, sLabel, sTitle, sClose;
        GUIStyle hBox, hBtn, hBtnOn, hEntry, hText, hName, hTag;
        string homeText = "", chatText = "";

        const int TitleH = 20;
        const int VW = 200, VH = 125, HS = 4;          // 場景 200×125，放大 4 倍 = 800×500
        const int CW = VW * HS, CH = VH * HS;
        PixBuf scene;
        Texture2D sceneTex;
        Color32[] sceneScratch;
        (double x, double y)? homeDrag;   // （保留：在甜點屋裡抓著她）

        // 選單：主選單 → 子選單（子選單第一個是「返回」）
        static readonly (string label, (string label, string act)[] items)[] HomeMenu =
        {
            ("說話", null),
            ("照顧", new[] { ("餵食", "eat"), ("洗澡", "bath"), ("睡覺", "sleep"), ("叫醒", "wake"), ("許願", "wish") }),
            ("一起玩", new[] { ("跳舞", "dance"), ("扔零食", "plant"), ("抱狸貓", "plush"), ("拋狸貓", "toss"), ("收玩具", "toys_off"),
                              ("爬視窗", "climb"), ("跳下來", "jump_down"), ("跌倒", "trip") }),
            ("小遊戲", new[] { ("泡泡射擊", "game"), ("接點心", "stars") }),
            ("換裝", null),
            ("音樂", null),
        };
        int homeSub = -1;

        static readonly string[] DreamTalk =
        {
            "我最喜歡的是檸檬起司蛋糕！上面的檸檬皮要留到最後吃～",
            "馬卡龍我最愛薄荷口味！跟我的頭髮一樣顏色喔～",
            "小狸貓最喜歡餅乾，每次都偷偷吃掉我的那一塊！",
            "甜點屋的屋頂是藍綠糖霜，太陽一晒會閃閃發亮～",
            "昨天夢到下了一場甜甜圈雨！好想再夢一次～",
            "下次來我家，我烤一整盤餅乾請你吃！",
            "門口的台階是馬卡龍喔！踩上去軟軟的～",
        };

        static readonly Dictionary<string, Color32> BarColors = new Dictionary<string, Color32>
        {
            { "hunger", new Color32(255, 210, 90, 255) }, { "clean", new Color32(96, 210, 196, 255) },
            { "mood", new Color32(255, 226, 120, 255) }, { "energy", new Color32(70, 170, 160, 255) },
        };

        // 對話框（打字機效果）
        string dialogText = "歡迎來夢幻甜點屋！剛好烤好餅乾了～";
        string lastSpeech;
        float dialogStart;

        bool PanelAt(int x, int y)
        {
            var p = new Vector2(x + 0.5f, y + 0.5f);
            return (home.Open && home.R.Contains(p)) || (chat.Open && chat.R.Contains(p));
        }

        void ShiftPanels(int dx, int dy)
        {
            foreach (var pn in new[] { home, chat })
            {
                pn.R.x += dx;
                pn.R.y += dy;
                ClampPanel(pn);
            }
        }

        void ClampPanel(Panel pn)
        {
            float w = wa.Right - wa.Left, h = wa.Bottom - wa.Top;
            pn.R.x = Mathf.Clamp(pn.R.x, 0, Mathf.Max(0, w - pn.R.width));
            pn.R.y = Mathf.Clamp(pn.R.y, 0, Mathf.Max(0, h - pn.R.height));
        }

        /// <summary>點陣風雙框（9 宮格貼圖）：外框、隔一格、內框、填色。k = 每格幾個像素。</summary>
        static Texture2D BoxTex(Color32 fill, Color32 outer, Color32 inner, int k = 1)
        {
            int n = 7 * k;
            var b = new PixBuf(n, n);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int ring = Math.Min(Math.Min(x, y), Math.Min(n - 1 - x, n - 1 - y)) / k;
                    b[x, y] = ring == 0 ? outer : ring == 2 ? inner : fill;
                }
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            b.Upload(t, new Color32[n * n]);
            return t;
        }

        static GUIStyle Make(Font font, int size, Texture2D bg, Color32 fg, Texture2D hoverBg = null, Color32? hoverFg = null, int border = 3)
        {
            var s = new GUIStyle
            {
                font = font, fontSize = size, alignment = TextAnchor.MiddleCenter, border = new RectOffset(border, border, border, border),
                padding = new RectOffset(4, 4, 2, 2), clipping = TextClipping.Clip,
            };
            s.normal.background = bg;
            s.normal.textColor = fg;
            s.hover.background = hoverBg ?? bg;
            s.hover.textColor = hoverFg ?? fg;
            s.active.background = hoverBg ?? bg;
            s.active.textColor = hoverFg ?? fg;
            s.focused.background = bg;
            s.focused.textColor = fg;
            return s;
        }

        void InitStyles()
        {
            if (sBtn != null) return;
            var font = Resources.Load<Font>("Fonts/Cubic_11");
            var normal = BoxTex(UiFill, UiLine, UiLine2);
            var hover = BoxTex(UiHover, UiLine, UiLine2);
            sBtn = Make(font, 11, normal, UiText, hover, UiHi);
            sBtnOn = Make(font, 11, hover, UiHi);
            sEntry = Make(font, 11, normal, UiText);
            sEntry.alignment = TextAnchor.MiddleLeft;
            sEntryLg = Make(font, 22, normal, UiText);
            sEntryLg.alignment = TextAnchor.MiddleLeft;
            sLabel = new GUIStyle { font = font, fontSize = 11, alignment = TextAnchor.MiddleLeft };
            sLabel.normal.textColor = UiText;
            sTitle = new GUIStyle(sLabel) { padding = new RectOffset(6, 0, 0, 0) };
            sClose = Make(font, 11, normal, UiText, hover, UiHi);
            sClose.padding = new RectOffset(0, 0, 0, 0);

            // 甜點屋（2 倍點陣：字 22px、框線 2px；面板稍微透出背景）
            var fillA = new Color32(UiFill.r, UiFill.g, UiFill.b, 235);
            var box = BoxTex(fillA, UiLine, UiLine, 2);
            var btn = BoxTex(UiFill, UiLine, UiLine2, 2);
            var btnHover = BoxTex(UiHover, UiLine, UiLine2, 2);
            hBox = Make(font, 22, box, UiText, border: 6);
            hBtn = Make(font, 22, btn, UiText, btnHover, UiHi, 6);
            hBtn.alignment = TextAnchor.MiddleLeft;
            hBtn.padding = new RectOffset(10, 6, 0, 0);
            hBtnOn = Make(font, 22, btnHover, UiHi, border: 6);
            hBtnOn.alignment = TextAnchor.MiddleLeft;
            hBtnOn.padding = hBtn.padding;
            hEntry = Make(font, 22, btn, UiText, border: 6);
            hEntry.alignment = TextAnchor.MiddleLeft;
            hEntry.padding = new RectOffset(8, 8, 0, 0);
            hText = new GUIStyle { font = font, fontSize = 22, alignment = TextAnchor.UpperLeft, wordWrap = true, richText = false };
            hText.normal.textColor = UiText;
            hName = new GUIStyle(hText) { wordWrap = false };
            hName.normal.textColor = UiHi;
            hTag = Make(font, 22, BoxTex(UiFill, UiLine, UiLine, 2), UiHi, border: 6);
        }

        static Texture2D solid;

        static void Fill(Rect r, Color32 c)
        {
            if (solid == null) solid = Texture2D.whiteTexture;
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, solid);
            GUI.color = old;
        }

        /// <summary>面板外框＋標題列；拖標題列可以移動。回傳是否按了關閉。</summary>
        bool PanelFrame(Panel pn)
        {
            var r = pn.R;
            Fill(r, UiLine);
            Fill(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), UiBg);
            Fill(new Rect(r.x + 1, r.y + 1, r.width - 2, TitleH - 1), UiLine2);
            GUI.Label(new Rect(r.x, r.y, r.width - 24, TitleH), pn.Title, sTitle);
            bool close = GUI.Button(new Rect(r.xMax - 20, r.y + 2, 17, TitleH - 4), "×", sClose);
            var e = Event.current;
            var bar = new Rect(r.x, r.y, r.width - 22, TitleH);
            if (e.type == EventType.MouseDown && e.button == 0 && bar.Contains(e.mousePosition))
            {
                draggingPanel = pn;
                dragOffset = e.mousePosition - new Vector2(r.x, r.y);
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && draggingPanel == pn)
            {
                pn.R.position = e.mousePosition - dragOffset;
                ClampPanel(pn);
                e.Use();
            }
            else if (e.type == EventType.MouseUp && draggingPanel == pn)
            {
                draggingPanel = null;
                e.Use();
            }
            return close;
        }

        /// <summary>輸入框：按 Enter 送出。</summary>
        bool Entry(string name, Rect r, ref string text, GUIStyle style)
        {
            var e = Event.current;
            bool send = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) &&
                        GUI.GetNameOfFocusedControl() == name;
            if (send) e.Use();
            GUI.SetNextControlName(name);
            text = GUI.TextField(r, text, 60, style);
            if (GUI.GetNameOfFocusedControl() == name)
                Input.compositionCursorPos = new Vector2(r.x + 8, r.yMax);   // 中文輸入法候選字窗的位置
            return send;
        }

        void DrawPanels()
        {
            if (!home.Open && !chat.Open) return;
            InitStyles();
            if (home.Open) DrawHome();
            if (chat.Open) DrawChat();
        }

        // ---------------------------------------------------------- 夢幻甜點屋
        public void OpenHome()
        {
            if (!home.Open)
            {
                home.Open = true;
                homeSub = -1;
                home.R = new Rect(0, 0, CW + 2, TitleH + CH + 1);
                float w = wa.Right - wa.Left, h = wa.Bottom - wa.Top;
                home.R.x = (w - home.R.width) / 2;
                home.R.y = (h - home.R.height) / 2;
                ClampPanel(home);
                Speak("歡迎來夢幻甜點屋！剛好烤好餅乾了～");
            }
            if (desktop) Win32.SetForegroundWindow(hwnd);
        }

        void Speak(string text)
        {
            dialogText = text;
            dialogStart = Time.unscaledTime;
        }

        /// <summary>RPG 半身立繪：匯入時從原圖點陣化的 82×78（portrait_*），放大 3 倍；只會眨眼。</summary>
        readonly Dictionary<string, Texture2D> portraitCache = new Dictionary<string, Texture2D>();

        Texture2D Portrait()
        {
            // 臉不做動態：眼睛不跟滑鼠，只會眨眼
            string name = pet.Params().Blink ? "portrait_blink" : "portrait_full";
            string key = outfit + "/" + name;
            if (!portraitCache.TryGetValue(key, out var t))
            {
                var b = PixBuf.Load($"outfit{outfit}/{name}") ?? PixBuf.Load($"outfit{outfit}/portrait_full") ?? new PixBuf(82, 78);
                t = new Texture2D(b.W, b.H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                b.Upload(t, new Color32[b.C.Length]);
                portraitCache[key] = t;
            }
            return t;
        }

        void DrawHome()
        {
            if (PanelFrame(home))
            {
                home.Open = false;
                return;
            }
            var e = Event.current;
            var c = new Rect(home.R.x + 1, home.R.y + TitleH, CW, CH);   // 場景（畫布座標原點）
            Rect At(float x, float y, float w, float h) => new Rect(c.x + x, c.y + y, w, h);

            if (pet.SpeechText != null && pet.SpeechText != lastSpeech) Speak(pet.SpeechText);
            lastSpeech = pet.SpeechText;

            // 背景與立繪
            var portraitArea = At(540, 170, 246, 234);   // 82×78 放大 3 倍，下半身藏在對話框後面
            if (e.type == EventType.Repaint)
            {
                if (scene == null)
                {
                    scene = new PixBuf(VW, VH);
                    sceneTex = new Texture2D(VW, VH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                    sceneScratch = new Color32[VW * VH];
                }
                Art.DrawSweets(scene, pet.T);
                scene.Upload(sceneTex, sceneScratch);
                GUI.DrawTexture(c, sceneTex);
                GUI.DrawTexture(portraitArea, Portrait());
            }
            // 點立繪：打招呼
            if (e.type == EventType.MouseDown && e.button == 0 && portraitArea.Contains(e.mousePosition) && !At(8, 384, 784, 108).Contains(e.mousePosition))
            {
                pet.Say(pet.Choice(PetBrain.Lines["click"]));
                care.Add("mood", 2);
                e.Use();
            }

            // 左上：名字、時間、狀態條
            GUI.Box(At(8, 8, 216, 150), GUIContent.none, hBox);
            GUI.Label(At(22, 14, 90, 28), "Chico", hName);
            GUI.Label(At(110, 14, 100, 28), DateTime.Now.ToString("HH:mm"), hText);
            for (int i = 0; i < Care.Keys.Length; i++)
            {
                float y = 44 + i * 27;
                GUI.Label(At(22, y, 60, 26), Care.Names[Care.Keys[i]], hText);
                var bar = At(76, y + 7, 134, 14);
                Fill(bar, UiBarBg);
                double v = care.V[Care.Keys[i]];
                if (v > 0) Fill(new Rect(bar.x, bar.y, Mathf.Round((float)(bar.width * v / 100)), bar.height), BarColors[Care.Keys[i]]);
            }

            // 右上：輸入框＋說
            GUI.Box(At(516, 8, 276, 46), GUIContent.none, hBox);
            if (Entry("homeEntry", At(524, 14, 208, 34), ref homeText, hEntry) |
                GUI.Button(At(736, 14, 50, 34), "說", hBtnOn))
                Send(ref homeText);

            // 左邊選單
            var items = new List<(string label, Action act, bool on)>();
            if (homeSub < 0)
            {
                for (int i = 0; i < HomeMenu.Length; i++)
                {
                    int k = i;
                    string label = HomeMenu[i].label == "音樂" ? (soundOn ? "音樂：開" : "音樂：關") : HomeMenu[i].label;
                    items.Add((label, () => HomeMain(k), false));
                }
            }
            else
            {
                items.Add(("← 返回", () => homeSub = -1, false));
                if (HomeMenu[homeSub].label == "換裝")
                    for (int i = 0; i < OutfitNames.Length; i++)
                    {
                        int k = i;
                        items.Add((OutfitNames[i], () => { if (k != outfit) SetOutfit(k); }, i == outfit));
                    }
                else
                    foreach (var (label, act) in HomeMenu[homeSub].items)
                    {
                        string a = act;
                        items.Add((label, () => DoAction(a), false));
                    }
            }
            int cols = items.Count > 6 ? 2 : 1;
            int rows = (items.Count + cols - 1) / cols;
            const float bh = 26, gap = 3;
            float menuH = rows * (bh + gap) + 11;
            float menuW = cols == 1 ? 216 : 300;
            var menu = At(8, 356 - menuH, menuW, menuH);
            GUI.Box(menu, GUIContent.none, hBox);
            float bw = (menuW - 16 - (cols - 1) * 4) / cols;
            for (int i = 0; i < items.Count; i++)
            {
                int col = i / rows, row = i % rows;
                var r = new Rect(menu.x + 8 + col * (bw + 4), menu.y + 7 + row * (bh + gap), bw, bh);
                if (GUI.Button(r, items[i].label, items[i].on ? hBtnOn : hBtn)) items[i].act();
            }

            // 下方對話框（名字標籤＋打字機效果）
            var dlg = At(8, 384, 784, 108);
            GUI.Box(dlg, GUIContent.none, hBox);
            GUI.Box(At(18, 360, 98, 32), "Chico", hTag);
            int shown = Mathf.Clamp((int)((Time.unscaledTime - dialogStart) * 30), 0, dialogText.Length);
            GUI.Label(new Rect(dlg.x + 18, dlg.y + 16, dlg.width - 36, dlg.height - 24), dialogText.Substring(0, shown), hText);
            if (shown >= dialogText.Length && ((int)(Time.unscaledTime * 2)) % 2 == 0)
                GUI.Label(new Rect(dlg.xMax - 30, dlg.yMax - 30, 20, 24), "▼", hName);
            // 點對話框：沒打完就直接顯示全部，打完了換她說一句甜點屋的話
            if (e.type == EventType.MouseDown && e.button == 0 && dlg.Contains(e.mousePosition))
            {
                if (shown < dialogText.Length) dialogStart = -999f;
                else pet.Say(pet.Choice(DreamTalk), 3.0);
                e.Use();
            }
        }

        void HomeMain(int i)
        {
            switch (HomeMenu[i].label)
            {
                case "說話":
                    pet.Say(pet.Choice(DreamTalk), 3.0);
                    care.Add("mood", 1);
                    break;
                case "音樂":
                    soundOn = !soundOn;
                    if (!soundOn) PlaySound(null);
                    Speak(soundOn ? "音樂打開囉～跳舞的時候會放歌！" : "好～安安靜靜的也不錯。");
                    break;
                default:
                    homeSub = i;
                    break;
            }
        }

        void Send(ref string text)
        {
            string t = text.Trim();
            text = "";
            if (t.Length > 0) SayTo(t);
        }

        // ---------------------------------------------------------- 跟她說話
        public void OpenChat()
        {
            if (!chat.Open)
            {
                chat.Open = true;
                chat.R = new Rect(0, 0, 340, TitleH + 44);
                chat.R.x = (float)(pet.P[0] - wa.Left - 160);
                chat.R.y = (float)(pet.P[1] - wa.Top - 2.2 * pet.U);
                ClampPanel(chat);
                chatFocus = true;
            }
            if (desktop) Win32.SetForegroundWindow(hwnd);
        }

        bool chatFocus;

        void DrawChat()
        {
            if (PanelFrame(chat))
            {
                chat.Open = false;
                return;
            }
            var r = chat.R;
            float y = r.y + TitleH + 6;
            if (Entry("chatEntry", new Rect(r.x + 8, y, r.width - 64, 32), ref chatText, sEntryLg) |
                GUI.Button(new Rect(r.xMax - 52, y, 44, 32), "說", sBtn))
                Send(ref chatText);
            if (chatFocus)
            {
                GUI.FocusControl("chatEntry");
                chatFocus = false;
            }
        }
    }
}
