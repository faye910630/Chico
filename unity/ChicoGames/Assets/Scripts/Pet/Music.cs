using System;
using System.Collections.Generic;
using UnityEngine;

namespace Chico.Pet
{
    /// <summary>程式合成的原創舞曲「草莓糖霜波卡」（F 大調、132 BPM）。</summary>
    public static class Music
    {
        public const int SampleRate = 22050;
        public const double DanceBpm = 132;

        static double Freq(int m) => 440.0 * Math.Pow(2, (m - 69) / 12.0);

        static float[] Tone(int m, double dur, string kind)
        {
            int n = (int)(SampleRate * dur);
            var o = new float[n];
            double f = Freq(m);
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / SampleRate, w, env;
                switch (kind)
                {
                    case "pluck":   // 輕快的撥奏（柔和的方波）
                        w = Math.Tanh(2.5 * Math.Sin(2 * Math.PI * f * t)) * 0.6 + 0.25 * Math.Sin(4 * Math.PI * f * t);
                        env = Math.Exp(-t * 6.0);
                        break;
                    case "pop":     // 泡泡「啵」：音高往下滑的短音
                        w = Math.Sin(2 * Math.PI * f * (t + 0.04 * (1 - Math.Exp(-t / 0.04))));
                        env = Math.Exp(-t * 28.0);
                        break;
                    case "box":     // 音樂盒
                        w = Math.Sin(2 * Math.PI * f * t) + 0.35 * Math.Sin(2 * Math.PI * f * 4 * t);
                        env = Math.Exp(-t * 4.0);
                        break;
                    default:        // bass
                        w = Math.Sin(2 * Math.PI * f * t) + 0.2 * Math.Sin(4 * Math.PI * f * t);
                        env = Math.Exp(-t * 2.5);
                        break;
                }
                o[i] = (float)(w * env * Math.Min(1.0, t / 0.006));
            }
            return o;
        }

        static AudioClip dance;

        public static AudioClip Dance()
        {
            if (dance != null) return dance;
            int R = -1;
            int[][] mel =
            {
                new[] { 72, R, 69, 72, 77, 76, 74, 72 }, new[] { 74, R, 72, 69, 65, 67, 69, R },
                new[] { 70, 74, 77, 74, 70, 74, 77, 79 }, new[] { 76, R, 79, 76, 72, R, 74, 76 },
                new[] { 77, R, 81, 77, 72, 74, 77, R }, new[] { 76, 72, 69, 72, 76, 79, 81, 79 },
                new[] { 77, 74, 70, 74, 77, 74, 79, 77 }, new[] { 76, 72, 79, 76, 77, R, R, R },
            };
            int[][] bass =
            {
                new[] { 41, 48, 41, 48 }, new[] { 38, 45, 38, 45 }, new[] { 46, 41, 46, 41 }, new[] { 48, 43, 48, 43 },
                new[] { 41, 48, 41, 48 }, new[] { 45, 40, 45, 40 }, new[] { 46, 41, 46, 41 }, new[] { 48, 43, 41, 41 },
            };
            int[][] chord =
            {
                new[] { 65, 69, 72 }, new[] { 62, 65, 69 }, new[] { 62, 65, 70 }, new[] { 64, 67, 72 },
                new[] { 65, 69, 72 }, new[] { 64, 69, 72 }, new[] { 62, 65, 70 }, new[] { 64, 67, 72 },
            };
            var ev = new List<(double beat, int m, double dur, string kind, double vol)>();
            for (int i = 0; i < 8; i++)
            {
                int b0 = i * 4;
                for (int k = 0; k < 8; k++) if (mel[i][k] > 0) ev.Add((b0 + k * 0.5, mel[i][k], 0.5, "pluck", 0.75));
                for (int k = 0; k < 4; k++) ev.Add((b0 + k, bass[i][k], 1, "bass", 0.55));
                foreach (int k in new[] { 1, 3 }) foreach (int m in chord[i]) ev.Add((b0 + k + 0.5, m, 0.5, "box", 0.16));
                foreach (double k in new[] { 0.5, 1.5, 2.5, 3.5 }) ev.Add((b0 + k, 96 + (i + (int)k) % 3 * 2, 0.25, "pop", 0.22));
            }
            double sec = 60.0 / DanceBpm;
            int total = (int)(SampleRate * (32 * sec + 1.5));
            var buf = new float[total];
            foreach (var e in ev)
            {
                int st = (int)(SampleRate * e.beat * sec);
                var tone = Tone(e.m, Math.Max(e.dur * sec, 0.6) + 0.8, e.kind);
                for (int i = 0; i < tone.Length && st + i < total; i++) buf[st + i] += (float)(tone[i] * e.vol);
            }
            float peak = 1e-6f;
            foreach (var v in buf) peak = Math.Max(peak, Math.Abs(v));
            for (int i = 0; i < total; i++) buf[i] = buf[i] / peak * 0.55f;
            dance = AudioClip.Create("dance", total, 1, SampleRate, false);
            dance.SetData(buf, 0);
            return dance;
        }
    }
}
