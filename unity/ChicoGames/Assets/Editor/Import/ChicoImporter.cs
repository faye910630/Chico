using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Chico.Import
{
    /// <summary>
    /// 把 preview/ 的 PSD 點陣化，輸出到 Assets/Resources/Pixel（桌寵和小遊戲共用）。
    /// 選單：Chico → 匯入 PSD 素材；批次：-executeMethod Chico.Import.ChicoImporter.ImportBatch
    /// PSD 不在的時候（例如 git 沒有附 PSD），改讀 assets/layers/ 已經拆好的圖層 PNG。
    /// </summary>
    public static class ChicoImporter
    {
        // 衣服編號順序要跟 outfits.json、存檔一致：0 洋裝、1 水手服
        public static readonly (string key, string folder, string prefix, string display)[] Outfits =
        {
            ("dress", "dress_psd", "洋裝", "洋裝"),
            ("sailor", "sailor_psd", "水手", "水手服"),
        };

        public static readonly Dictionary<string, string> ViewNames = new Dictionary<string, string>
        {
            { "front", "正面" }, { "fr", "右前" }, { "right", "右側" }, { "br", "右後" },
            { "back", "背面" }, { "bl", "左後" }, { "left", "左側" }, { "fl", "左前" },
        };

        /// <summary>
        /// PSD 畫反的視角：(衣服, 視角) → 改用哪個視角左右翻轉。
        /// 水手服的「右側」PSD 臉朝左（跟「左側」同方向），往右走會像倒退，所以用「左側」鏡像。
        /// </summary>
        public static readonly Dictionary<(string outfit, string view), string> MirrorFrom = new Dictionary<(string, string), string>
        {
            { ("sailor", "right"), "left" },
        };

        static string RepoRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
        const string OutDir = "Assets/Resources/Pixel";

        [MenuItem("Chico/匯入 PSD 素材")]
        public static void ImportMenu()
        {
            var sw = Stopwatch.StartNew();
            Export(OutDir);
            AssetDatabase.Refresh();
            Debug.Log($"Chico：素材匯入完成（{sw.Elapsed.TotalSeconds:F1} 秒）");
        }

        public static void ImportBatch()
        {
            try
            {
                string dir = OutDir;
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-chicoOut");
                if (i >= 0 && i + 1 < args.Length) dir = args[i + 1];
                Export(dir);
                AssetDatabase.Refresh();
                Debug.Log("CHICO IMPORT OK -> " + dir);
            }
            catch (Exception e)
            {
                Debug.LogError("CHICO IMPORT FAILED: " + e);
                EditorApplication.Exit(1);
            }
        }

        public static void Export(string outDir)
        {
            Directory.CreateDirectory(outDir);
            for (int i = 0; i < Outfits.Length; i++)
            {
                var o = Outfits[i];
                EditorUtility.DisplayProgressBar("Chico", "點陣化：" + o.display, (float)i / (Outfits.Length + 1));
                var builder = new OutfitBuilder(LoadOutfitLayers(o.key, o.folder, o.prefix));
                string d = Path.Combine(outDir, "outfit" + i);
                Directory.CreateDirectory(d);
                foreach (var v in OutfitBuilder.Views)
                {
                    Save(builder.Full(v), Path.Combine(d, $"full_{v}.png"));
                    if (builder.HasEyes(v)) Save(builder.Full(v, 0, 0, true), Path.Combine(d, $"blink_{v}.png"));
                }
                foreach (var v in new[] { "front", "fl", "fr" })
                {
                    if (!builder.HasEyes(v)) continue;
                    for (int ex = -1; ex <= 1; ex++)
                        for (int ey = -1; ey <= 1; ey++)
                            if (ex != 0 || ey != 0)
                                Save(builder.Full(v, ex, ey), Path.Combine(d, $"eyes_{v}_{ex}_{ey}.png"));
                }
                foreach (var v in new[] { "left", "right" })
                {
                    Save(builder.Part(v, "legs"), Path.Combine(d, $"legs_{v}.png"));
                    Save(builder.Part(v, "upper"), Path.Combine(d, $"upper_{v}.png"));
                }
                // 甜點屋的半身立繪（從原圖點陣化，比較清楚）
                Save(builder.Portrait(), Path.Combine(d, "portrait_full.png"));
                if (builder.HasEyes("front")) Save(builder.Portrait(0, 0, true), Path.Combine(d, "portrait_blink.png"));
                // 小遊戲用的名字
                Save(builder.Full("front"), Path.Combine(d, "front.png"));
                Save(builder.Full("left"), Path.Combine(d, "left.png"));
                Save(builder.Full("right"), Path.Combine(d, "right.png"));
                Save(builder.Full("front", 0, 0, true), Path.Combine(d, "front_blink.png"));
            }
            EditorUtility.DisplayProgressBar("Chico", "小狸貓", Outfits.Length / (Outfits.Length + 1f));
            var tanuki = LoadTanukiLayers();
            var tpal = OutfitBuilder.TanukiPalette(tanuki["front"]);
            foreach (var kv in tanuki)
                Save(OutfitBuilder.Tanuki(kv.Value, tpal), Path.Combine(outDir, $"tanuki_{kv.Key}.png"));
            Save(OutfitBuilder.Tanuki(tanuki["front"], tpal), Path.Combine(outDir, "tanuki.png"));
            // 程式（exe／視窗）圖示：只有小狸貓的頭
            Save(OutfitBuilder.TanukiHead(tanuki["front"], tpal), Path.Combine(outDir, "icon.png"));
            foreach (var kv in Snacks.Patterns)
                Save(Snacks.Make(kv.Key), Path.Combine(outDir, $"snack_{kv.Key}.png"));
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(outDir.TrimEnd('/', '\\')), "outfits.json"),
                "{\"names\": [" + string.Join(", ", Outfits.Select(o => "\"" + o.display + "\"")) + "]}");
            EditorUtility.ClearProgressBar();
        }

        static Dictionary<string, List<(string, RgbaImage)>> LoadOutfitLayers(string key, string folder, string prefix)
        {
            var res = new Dictionary<string, List<(string, RgbaImage)>>();
            string layerDir = Path.Combine(RepoRoot, "assets", "layers", key);
            Dictionary<string, List<string>> index = null;
            foreach (var kv in ViewNames)
            {
                string psd = Path.Combine(RepoRoot, "preview", folder, $"{prefix}_{kv.Value}.psd");
                if (File.Exists(psd))
                {
                    res[kv.Key] = PsdReader.Read(psd).Select(l => (l.Name, l.Image)).ToList();
                    continue;
                }
                index = index ?? LoadIndex(key);
                if (index == null || !index.TryGetValue(kv.Key, out var names))
                    throw new FileNotFoundException("找不到 PSD，也沒有拆好的圖層：" + psd);
                res[kv.Key] = names.Select(n => (n, Load(Path.Combine(layerDir, kv.Key, n + ".png")))).ToList();
            }
            foreach (var fix in MirrorFrom)
                if (fix.Key.outfit == key && res.ContainsKey(fix.Value))
                    res[fix.Key.view] = res[fix.Value].Select(t => (t.Item1, PixelArt.FlipX(t.Item2))).ToList();
            return res;
        }

        /// <summary>assets/layers/index.json：{衣服: {視角: [圖層由下往上]}}。</summary>
        static Dictionary<string, List<string>> LoadIndex(string outfit)
        {
            string path = Path.Combine(RepoRoot, "assets", "layers", "index.json");
            if (!File.Exists(path)) return null;
            string json = File.ReadAllText(path);
            int at = json.IndexOf("\"" + outfit + "\"", StringComparison.Ordinal);
            if (at < 0) return null;
            int open = json.IndexOf('{', at);
            int depth = 0, close = open;
            for (int i = open; i < json.Length; i++)
            {
                if (json[i] == '{') depth++;
                else if (json[i] == '}' && --depth == 0) { close = i; break; }
            }
            var body = json.Substring(open + 1, close - open - 1);
            var res = new Dictionary<string, List<string>>();
            int p = 0;
            while (true)
            {
                int k0 = body.IndexOf('"', p);
                if (k0 < 0) break;
                int k1 = body.IndexOf('"', k0 + 1);
                string view = body.Substring(k0 + 1, k1 - k0 - 1);
                int a0 = body.IndexOf('[', k1), a1 = body.IndexOf(']', a0);
                var names = body.Substring(a0 + 1, a1 - a0 - 1).Split(',')
                    .Select(s => s.Trim().Trim('"')).Where(s => s.Length > 0).ToList();
                res[view] = names;
                p = a1 + 1;
            }
            return res;
        }

        static Dictionary<string, RgbaImage> LoadTanukiLayers()
        {
            var res = new Dictionary<string, RgbaImage>();
            string psd = Path.Combine(RepoRoot, "preview", "raccoon_8view.psd");
            if (File.Exists(psd))
            {
                var byName = ViewNames.ToDictionary(kv => kv.Value, kv => kv.Key);
                foreach (var l in PsdReader.Read(psd))
                    if (byName.TryGetValue(l.Name, out var v)) res[v] = l.Image;
            }
            foreach (var v in OutfitBuilder.Views)
            {
                if (res.ContainsKey(v)) continue;
                string png = Path.Combine(RepoRoot, "assets", "layers", "tanuki", v + ".png");
                if (!File.Exists(png)) throw new FileNotFoundException("找不到小狸貓圖層：" + png);
                res[v] = Load(png);
            }
            return res;
        }

        public static RgbaImage Load(string path)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(File.ReadAllBytes(path))) throw new IOException("讀不到圖：" + path);
            var px = tex.GetPixels32();
            var img = new RgbaImage(tex.width, tex.height);
            for (int y = 0; y < tex.height; y++)
                for (int x = 0; x < tex.width; x++)
                {
                    var c = px[(tex.height - 1 - y) * tex.width + x];
                    img.Set(x, y, c.r, c.g, c.b, c.a);
                }
            UnityEngine.Object.DestroyImmediate(tex);
            return img;
        }

        public static void Save(RgbaImage img, string path)
        {
            var tex = new Texture2D(img.W, img.H, TextureFormat.RGBA32, false);
            var px = new Color32[img.W * img.H];
            for (int y = 0; y < img.H; y++)
                for (int x = 0; x < img.W; x++)
                {
                    int i = (y * img.W + x) * 4;
                    px[(img.H - 1 - y) * img.W + x] = new Color32(img.P[i], img.P[i + 1], img.P[i + 2], img.P[i + 3]);
                }
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }

    /// <summary>手繪點陣零食（對應 sprites.SNACKS）。</summary>
    public static class Snacks
    {
        static readonly Dictionary<char, byte[]> Colors = new Dictionary<char, byte[]>
        {
            { 'o', new byte[] { 38, 46, 48, 255 } },
            { 'W', new byte[] { 255, 255, 255, 255 } },
            { 'P', new byte[] { 246, 140, 178, 255 } }, { 'p', new byte[] { 255, 196, 218, 255 } }, { 'r', new byte[] { 220, 82, 120, 255 } },
            { 'Y', new byte[] { 255, 226, 120, 255 } }, { 'C', new byte[] { 214, 156, 92, 255 } }, { 'c', new byte[] { 238, 192, 124, 255 } },
            { 'D', new byte[] { 110, 66, 44, 255 } },
            { 'M', new byte[] { 130, 220, 196, 255 } }, { 'm', new byte[] { 196, 244, 228, 255 } },
            { 'S', new byte[] { 232, 226, 214, 255 } },
            { 'R', new byte[] { 232, 60, 76, 255 } },
            { 'B', new byte[] { 120, 170, 255, 255 } },
            { 'G', new byte[] { 110, 200, 120, 255 } },
        };

        public static readonly Dictionary<string, string[]> Patterns = new Dictionary<string, string[]>
        {
            { "lollipop", new[] { "..ooooo..", ".oPPpWMo.", "oPWMMMPMo", "oMPPpWPPo", "oWMPMMPMo", "oPMWPPPWo", ".oPMMWMo.", "..ooooo..", "....oSo..", "....oSo..", "....oSo..", "....oSo..", ".....o..." } },
            { "cookie", new[] { "...ooooo...", "..occCcco..", ".occDcccCo.", "occcccDccco", "oCcDccccCco", "occccCccDco", "ocDccccccco", ".occcDccCo.", "..oCcccco..", "...ooooo..." } },
            { "cake", new[] { "....oRo....", "...oRRRo...", "..oWWGWWo..", ".oWWWWWWWo.", "oWWWWWWWWWo", "oPPPPPPPPPo", "oYYYYYYYYYo", "oWWWWWWWWWo", "oYYYYYYYYYo", "oCCCCCCCCCo", ".ooooooooo." } },
            { "donut", new[] { "...ooooo...", "..oPpPBPo..", ".oPWPPPYPo.", "oPBPoooPPpo", "oPPo...oBPo", "oYPo...oPPo", "oPPPoooPWco", ".ocPBPPPco.", "..occccco..", "...ooooo..." } },
            { "candy", new[] { "oo.......oo", "oPo.ooo.oPo", "oPPoMMMoPPo", "oPpMmMMMpPo", "oPPMMWMMPPo", "oPpMMMMmpPo", "oPPoMMMoPPo", "oPo.ooo.oPo", "oo.......oo" } },
            { "macaron", new[] { "..ooooooo..", ".oppPPPPPo.", "oPpPPPPPPPo", "oPPPPPPPPro", "orrrrrrrrro", "oWWWWWWWWWo", "orrrrrrrrro", "oPpPPPPPPPo", ".oPPPPPPro.", "..ooooooo.." } },
        };

        public static RgbaImage Make(string kind)
        {
            var rows = Patterns[kind];
            int w = rows.Max(r => r.Length);
            var a = new RgbaImage(w, rows.Length);
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                    if (Colors.TryGetValue(rows[y][x], out var c)) a.Set(x, y, c[0], c[1], c[2], c[3]);
            return a;
        }
    }
}
