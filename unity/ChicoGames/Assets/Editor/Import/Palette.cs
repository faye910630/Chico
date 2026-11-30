using System;
using System.Collections.Generic;
using System.Linq;

namespace Chico.Import
{
    /// <summary>
    /// 調色盤：用 Pillow 的 median cut（Quant.c）從像素挑 n 色；
    /// 對應色時跟 Pillow 一樣，先把 RGB 各取 4 的倍數，再找最近的顏色（同距離取編號小的）。
    /// </summary>
    public class Palette
    {
        public readonly List<(byte r, byte g, byte b)> Colors = new List<(byte, byte, byte)>();
        readonly Dictionary<int, (byte, byte, byte)> cache = new Dictionary<int, (byte, byte, byte)>();

        public (byte r, byte g, byte b) Nearest(byte r, byte g, byte b)
        {
            int qr = r & ~3, qg = g & ~3, qb = b & ~3;
            int key = (qr << 16) | (qg << 8) | qb;
            if (cache.TryGetValue(key, out var hit)) return hit;
            int best = 0;
            long bd = long.MaxValue;
            for (int i = 0; i < Colors.Count; i++)
            {
                long dr = qr - Colors[i].r, dg = qg - Colors[i].g, db = qb - Colors[i].b;
                long d = dr * dr + dg * dg + db * db;
                if (d < bd) { bd = d; best = i; }
            }
            var c = Colors.Count > 0 ? Colors[best] : ((byte)0, (byte)0, (byte)0);
            cache[key] = c;
            return c;
        }

        class Box
        {
            public List<(int color, int count)> Items;
            public int PixelCount;
            public Box L, R;     // 切開後的兩半（L 是數值較大的那半）
        }

        static void CollectLeaves(Box b, List<Box> outList)
        {
            if (b.L != null && b.R != null)
            {
                CollectLeaves(b.L, outList);
                CollectLeaves(b.R, outList);
            }
            else outList.Add(b);
        }

        /// <summary>make_palette：所有圖 alpha &gt; 110 的像素，median cut 成 n 色。</summary>
        public static Palette FromImages(IEnumerable<RgbaImage> raws, int n)
        {
            var counts = new Dictionary<int, int>();
            var order = new List<int>();
            int total = 0;
            foreach (var r in raws)
                for (int i = 0; i < r.W * r.H; i++)
                {
                    if (r.P[i * 4 + 3] <= 110) continue;
                    int c = (r.P[i * 4] << 16) | (r.P[i * 4 + 1] << 8) | r.P[i * 4 + 2];
                    if (counts.TryGetValue(c, out int k)) counts[c] = k + 1;
                    else { counts[c] = 1; order.Add(c); }
                    total++;
                }
            var pal = new Palette();
            if (total == 0) return pal;

            var root = new Box { Items = order.Select(c => (c, counts[c])).ToList(), PixelCount = total };
            // 跟 Pillow QuantHeap.c 一樣的二元堆積（從 1 開始編號），像素最多的箱子先切；同數量時的順序也一樣
            var heap = new List<Box> { null };
            int Cmp(Box a, Box b) => a.PixelCount - b.PixelCount;
            void Add(Box v)
            {
                heap.Add(null);
                int k = heap.Count - 1;
                while (k != 1)
                {
                    if (Cmp(v, heap[k / 2]) <= 0) break;
                    heap[k] = heap[k / 2];
                    k >>= 1;
                }
                heap[k] = v;
            }
            Box Remove()
            {
                int count = heap.Count - 1;
                if (count == 0) return null;
                var res = heap[1];
                var v = heap[count];
                heap.RemoveAt(count);
                count--;
                int k = 1, l;
                for (; k * 2 <= count; k = l)
                {
                    l = k * 2;
                    if (l < count && Cmp(heap[l], heap[l + 1]) < 0) l++;
                    if (Cmp(v, heap[l]) > 0) break;
                    heap[k] = heap[l];
                }
                if (count > 0) heap[k] = v;
                return res;
            }
            Add(root);
            int remaining = n;
            while (--remaining > 0)
            {
                Box node;
                do
                {
                    node = Remove();
                } while (node != null && Volume(node) == 1);
                if (node == null) break;
                var (l, r) = Split(node);
                node.L = l;
                node.R = r;
                Add(l);
                Add(r);
            }
            // 調色盤順序 = 切割樹的葉子由左到右（跟 Pillow 一樣），同距離時取前面的顏色
            var leaves = new List<Box>();
            CollectLeaves(root, leaves);
            foreach (var bx in leaves)
            {
                double sr = 0, sg = 0, sb = 0;
                long cnt = 0;
                foreach (var (c, k) in bx.Items)
                {
                    sr += ((c >> 16) & 255) * (double)k;
                    sg += ((c >> 8) & 255) * (double)k;
                    sb += (c & 255) * (double)k;
                    cnt += k;
                }
                if (cnt == 0) continue;
                pal.Colors.Add(((byte)(int)(0.5 + sr / cnt), (byte)(int)(0.5 + sg / cnt), (byte)(int)(0.5 + sb / cnt)));
            }
            return pal;
        }

        static int Ch(int c, int axis) => (c >> (16 - 8 * axis)) & 255;

        static int Volume(Box b)
        {
            int v = 1;
            for (int a = 0; a < 3; a++)
            {
                int lo = 255, hi = 0;
                foreach (var (c, _) in b.Items)
                {
                    int x = Ch(c, a);
                    if (x < lo) lo = x;
                    if (x > hi) hi = x;
                }
                v *= hi - lo + 1;
            }
            return v;
        }

        static (Box, Box) Split(Box node)
        {
            var lo = new int[3];
            var hi = new int[3];
            for (int a = 0; a < 3; a++)
            {
                lo[a] = 255;
                hi[a] = 0;
                foreach (var (c, _) in node.Items)
                {
                    int x = Ch(c, a);
                    if (x < lo[a]) lo[a] = x;
                    if (x > hi[a]) hi[a] = x;
                }
            }
            // 以亮度權重比較三個軸的範圍
            int[] f = { (hi[0] - lo[0]) * 77, (hi[1] - lo[1]) * 150, (hi[2] - lo[2]) * 29 };
            int axis = 0;
            for (int i = 1; i < 3; i++)
                if (f[i] > f[axis]) axis = i;
            // 由大到小排序（穩定排序）
            var sorted = node.Items.Select((it, idx) => (it, idx))
                .OrderByDescending(t => Ch(t.it.color, axis)).ThenBy(t => t.idx).Select(t => t.it).ToList();
            var left = new List<(int, int)>();
            var right = new List<(int, int)>();
            long acc = 0;
            int i0 = 0;
            for (; i0 < sorted.Count;)
            {
                acc += sorted[i0].count;
                left.Add(sorted[i0]);
                i0++;
                if (acc * 2 > node.PixelCount) break;
            }
            if (i0 < sorted.Count)
            {
                int split = Ch(sorted[i0 - 1].color, axis);
                while (i0 < sorted.Count && Ch(sorted[i0].color, axis) == split)
                {
                    left.Add(sorted[i0]);
                    i0++;
                }
            }
            for (; i0 < sorted.Count; i0++) right.Add(sorted[i0]);
            if (right.Count == 0)
            {
                int split = Ch(sorted[sorted.Count - 1].color, axis);
                while (left.Count > 0 && Ch(left[left.Count - 1].Item1, axis) == split)
                {
                    right.Insert(0, left[left.Count - 1]);
                    left.RemoveAt(left.Count - 1);
                }
            }
            // 子箱子裡維持原本的項目順序
            var leftSet = new HashSet<int>(left.Select(t => t.Item1));
            var l = new Box { Items = node.Items.Where(t => leftSet.Contains(t.color)).ToList() };
            var r = new Box { Items = node.Items.Where(t => !leftSet.Contains(t.color)).ToList() };
            l.PixelCount = l.Items.Sum(t => t.count);
            r.PixelCount = r.Items.Sum(t => t.count);
            return (l, r);
        }
    }
}
