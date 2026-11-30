using System;
using System.Collections.Generic;
using UnityEngine;

namespace Chico.Pet
{
    /// <summary>
    /// 點陣畫圖工具（對應 PIL 的 ImageDraw：點、線、矩形、圓角矩形、橢圓、多邊形、弧、扇形）。
    /// 座標跟 PIL 一樣：box 的兩個角都包含在內。只要看起來一樣，不追求逐像素相同。
    /// </summary>
    public class Draw
    {
        readonly PixBuf b;
        public Draw(PixBuf b) { this.b = b; }

        public static Color32 C(int r, int g, int b, int a = 255) => new Color32((byte)r, (byte)g, (byte)b, (byte)a);

        public void Point(double x, double y, Color32 c)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            if (ix >= 0 && iy >= 0 && ix < b.W && iy < b.H) b.C[iy * b.W + ix] = c;
        }

        public void Line(double x0, double y0, double x1, double y1, Color32 c, int width = 1)
        {
            int ax = (int)Math.Round(x0), ay = (int)Math.Round(y0), bx = (int)Math.Round(x1), by = (int)Math.Round(y1);
            int dx = Math.Abs(bx - ax), dy = -Math.Abs(by - ay);
            int sx = ax < bx ? 1 : -1, sy = ay < by ? 1 : -1, err = dx + dy;
            while (true)
            {
                Point(ax, ay, c);
                if (width > 1)
                {
                    // 粗線：往垂直於主要方向的一側加寬
                    for (int k = 1; k < width; k++)
                    {
                        if (dx >= -dy) Point(ax, ay + k, c);
                        else Point(ax + k, ay, c);
                    }
                }
                if (ax == bx && ay == by) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; ax += sx; }
                if (e2 <= dx) { err += dx; ay += sy; }
            }
        }

        public void Rect(int x0, int y0, int x1, int y1, Color32? fill, Color32? outline = null)
        {
            if (fill.HasValue)
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++) Point(x, y, fill.Value);
            if (outline.HasValue)
            {
                for (int x = x0; x <= x1; x++) { Point(x, y0, outline.Value); Point(x, y1, outline.Value); }
                for (int y = y0; y <= y1; y++) { Point(x0, y, outline.Value); Point(x1, y, outline.Value); }
            }
        }

        /// <summary>把形狀遮罩畫出來：內部填色，邊緣（4 鄰居有外面的點）畫外框。</summary>
        void Shape(int x0, int y0, int x1, int y1, Func<int, int, bool> inside, Color32? fill, Color32? outline)
        {
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    if (!inside(x, y)) continue;
                    bool edge = !inside(x - 1, y) || !inside(x + 1, y) || !inside(x, y - 1) || !inside(x, y + 1);
                    if (edge && outline.HasValue) Point(x, y, outline.Value);
                    else if (fill.HasValue) Point(x, y, fill.Value);
                }
        }

        static Func<int, int, bool> EllipseTest(double x0, double y0, double x1, double y1)
        {
            double cx = (x0 + x1 + 1) / 2.0, cy = (y0 + y1 + 1) / 2.0;
            double rx = Math.Max((x1 - x0 + 1) / 2.0, 0.5), ry = Math.Max((y1 - y0 + 1) / 2.0, 0.5);
            return (x, y) =>
            {
                double u = (x + 0.5 - cx) / rx, v = (y + 0.5 - cy) / ry;
                return u * u + v * v <= 1.0;
            };
        }

        public void Ellipse(double x0, double y0, double x1, double y1, Color32? fill, Color32? outline = null)
        {
            var t = EllipseTest(x0, y0, x1, y1);
            Shape((int)Math.Floor(x0) - 1, (int)Math.Floor(y0) - 1, (int)Math.Ceiling(x1) + 1, (int)Math.Ceiling(y1) + 1, t, fill, outline);
        }

        public void RoundRect(int x0, int y0, int x1, int y1, int r, Color32? fill, Color32? outline = null)
        {
            bool In(int x, int y)
            {
                if (x < x0 || x > x1 || y < y0 || y > y1) return false;
                int cx = x < x0 + r ? x0 + r : (x > x1 - r ? x1 - r : x);
                int cy = y < y0 + r ? y0 + r : (y > y1 - r ? y1 - r : y);
                double dx = x - cx, dy = y - cy;
                return dx * dx + dy * dy <= (r + 0.5) * (r + 0.5);
            }
            Shape(x0, y0, x1, y1, In, fill, outline);
        }

        /// <summary>實心多邊形（掃描線、取像素中心）＋外框。</summary>
        public void Polygon(IList<(double x, double y)> pts, Color32? fill, Color32? outline = null)
        {
            double minY = double.MaxValue, maxY = double.MinValue;
            foreach (var p in pts) { minY = Math.Min(minY, p.y); maxY = Math.Max(maxY, p.y); }
            if (fill.HasValue)
                for (int y = (int)Math.Floor(minY); y <= (int)Math.Ceiling(maxY); y++)
                {
                    double yc = y + 0.5;
                    var xs = new List<double>();
                    for (int i = 0; i < pts.Count; i++)
                    {
                        var a = pts[i];
                        var c = pts[(i + 1) % pts.Count];
                        if ((a.y <= yc && c.y > yc) || (c.y <= yc && a.y > yc))
                            xs.Add(a.x + (yc - a.y) / (c.y - a.y) * (c.x - a.x));
                    }
                    xs.Sort();
                    for (int k = 0; k + 1 < xs.Count; k += 2)
                        for (int x = (int)Math.Ceiling(xs[k] - 0.5); x <= (int)Math.Floor(xs[k + 1] - 0.5); x++)
                            Point(x, y, fill.Value);
                }
            if (outline.HasValue)
                for (int i = 0; i < pts.Count; i++)
                {
                    var a = pts[i];
                    var c = pts[(i + 1) % pts.Count];
                    Line(a.x, a.y, c.x, c.y, outline.Value);
                }
        }

        static bool InAngle(double x, double y, double cx, double cy, double a0, double a1)
        {
            double ang = Math.Atan2(y - cy, x - cx) * 180 / Math.PI;
            if (ang < 0) ang += 360;
            return a0 <= a1 ? ang >= a0 && ang <= a1 : ang >= a0 || ang <= a1;
        }

        /// <summary>橢圓弧（角度跟 PIL 一樣：0 = 右邊、順時針）。</summary>
        public void Arc(double x0, double y0, double x1, double y1, double a0, double a1, Color32 c, int width = 1)
        {
            double cx = (x0 + x1 + 1) / 2.0, cy = (y0 + y1 + 1) / 2.0;
            var outer = EllipseTest(x0, y0, x1, y1);
            var inner = EllipseTest(x0 + width, y0 + width, x1 - width, y1 - width);
            for (int y = (int)Math.Floor(y0) - 1; y <= (int)Math.Ceiling(y1) + 1; y++)
                for (int x = (int)Math.Floor(x0) - 1; x <= (int)Math.Ceiling(x1) + 1; x++)
                    if (outer(x, y) && !inner(x, y) && InAngle(x + 0.5, y + 0.5, cx, cy, a0, a1)) Point(x, y, c);
        }

        public void PieSlice(double x0, double y0, double x1, double y1, double a0, double a1, Color32? fill, Color32? outline = null)
        {
            double cx = (x0 + x1 + 1) / 2.0, cy = (y0 + y1 + 1) / 2.0;
            var e = EllipseTest(x0, y0, x1, y1);
            Shape((int)Math.Floor(x0) - 1, (int)Math.Floor(y0) - 1, (int)Math.Ceiling(x1) + 1, (int)Math.Ceiling(y1) + 1,
                (x, y) => e(x, y) && InAngle(x + 0.5, y + 0.5, cx, cy, a0, a1), fill, outline);
        }
    }
}
