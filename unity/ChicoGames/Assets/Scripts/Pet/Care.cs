using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Chico.Pet
{
    /// <summary>
    /// 照顧數值：飽食／清潔／心情／體力（0~100）。存在 %APPDATA%\ChicoPet\state.json，
    /// 格式跟 Python 版一樣：{"v": {...}, "t": 秒}；關著的時間也會照比例下降（最多算 48 小時）。
    /// </summary>
    public class Care
    {
        public static readonly string[] Keys = { "hunger", "clean", "mood", "energy" };
        public static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            { "hunger", "飽食" }, { "clean", "清潔" }, { "mood", "心情" }, { "energy", "體力" },
        };
        static readonly Dictionary<string, double> Decay = new Dictionary<string, double>
        {
            { "hunger", 10.0 }, { "clean", 6.0 }, { "mood", 5.0 }, { "energy", 8.0 },   // 每小時下降
        };
        const double SleepEnergyPerS = 0.9;

        public readonly Dictionary<string, double> V = new Dictionary<string, double>();
        readonly string path;
        double saveT;

        static double Now => (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;

        public Care(string path)
        {
            this.path = path;
            foreach (var k in Keys) V[k] = 80.0;
            try
            {
                string s = File.ReadAllText(path);
                foreach (var k in Keys)
                {
                    var m = Regex.Match(s, "\"" + k + "\"\\s*:\\s*(-?[0-9.eE+-]+)");
                    if (m.Success) V[k] = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                }
                var mt = Regex.Match(s, "\"t\"\\s*:\\s*(-?[0-9.eE+-]+)");
                if (mt.Success)
                {
                    double t = double.Parse(mt.Groups[1].Value, CultureInfo.InvariantCulture);
                    DecayBy(Math.Min(Math.Max(Now - t, 0), 48 * 3600), false);
                }
            }
            catch (Exception) { }
        }

        void DecayBy(double sec, bool sleeping)
        {
            double h = sec / 3600;
            foreach (var k in Keys)
            {
                if (k == "energy" && sleeping) continue;
                V[k] -= Decay[k] * h;
            }
            int low = 0;
            foreach (var k in new[] { "hunger", "clean", "energy" }) if (V[k] < 25) low++;
            V["mood"] -= low * 3 * h;
            if (sleeping) V["energy"] += SleepEnergyPerS * sec;
            foreach (var k in Keys) V[k] = Math.Max(0.0, Math.Min(100.0, V[k]));
        }

        public void Tick(double dt, bool sleeping)
        {
            DecayBy(dt, sleeping);
            saveT += dt;
            if (saveT > 30) Save();
        }

        public void Add(string k, double n) => V[k] = Math.Max(0.0, Math.Min(100.0, V[k] + n));

        public void Save()
        {
            saveT = 0.0;
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var inv = CultureInfo.InvariantCulture;
                string v = string.Join(", ", Array.ConvertAll(Keys, k => $"\"{k}\": {V[k].ToString("R", inv)}"));
                File.WriteAllText(path, "{\"v\": {" + v + "}, \"t\": " + Now.ToString("R", inv) + "}");
            }
            catch (Exception) { }
        }
    }
}
