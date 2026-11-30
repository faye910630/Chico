using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Chico.Import
{
    /// <summary>
    /// 最小的 PSD 讀取器：只支援 8-bit RGB、未壓縮或 RLE 的圖層（Chico 的 PSD 都是這種）。
    /// 每個圖層貼到整張畫布大小的 RGBA，位置 = max(0, 偏移)，跟原本 psd-tools 的拆法一樣。
    /// </summary>
    public static class PsdReader
    {
        public class Layer
        {
            public string Name;
            public RgbaImage Image;   // 畫布大小
        }

        public static List<Layer> Read(string path)
        {
            using (var fs = File.OpenRead(path))
            using (var r = new BigEndianReader(fs))
            {
                if (r.ReadAscii(4) != "8BPS") throw new InvalidDataException("不是 PSD：" + path);
                int version = r.ReadU16();
                if (version != 1) throw new InvalidDataException("只支援 PSD（不支援 PSB）：" + path);
                r.Skip(6);
                int channels = r.ReadU16();
                int height = (int)r.ReadU32();
                int width = (int)r.ReadU32();
                int depth = r.ReadU16();
                int mode = r.ReadU16();
                if (depth != 8 || mode != 3) throw new InvalidDataException($"只支援 8-bit RGB（{path}: depth={depth}, mode={mode}）");

                r.Skip(r.ReadU32());   // color mode data
                r.Skip(r.ReadU32());   // image resources

                long lmLen = r.ReadU32();
                long lmEnd = fs.Position + lmLen;
                long liLen = r.ReadU32();
                long liEnd = fs.Position + liLen;
                int count = Math.Abs(r.ReadS16());

                var recs = new List<Record>();
                for (int i = 0; i < count; i++) recs.Add(ReadRecord(r, fs));

                var layers = new List<Layer>();
                foreach (var rec in recs)
                {
                    var chans = new Dictionary<int, byte[]>();
                    int w = rec.Right - rec.Left, h = rec.Bottom - rec.Top;
                    foreach (var (id, len) in rec.Channels)
                    {
                        long start = fs.Position;
                        int comp = r.ReadU16();
                        // 遮色片（-2、-3）尺寸不同，直接跳過
                        if (id < -1)
                        {
                            fs.Position = start + len;
                            continue;
                        }
                        chans[id] = ReadChannel(r, comp, w, h);
                        fs.Position = start + len;
                    }
                    if (rec.IsGroupMarker || w <= 0 || h <= 0) continue;
                    var img = new RgbaImage(width, height);
                    int ox = Math.Max(0, rec.Left), oy = Math.Max(0, rec.Top);
                    chans.TryGetValue(0, out var cr);
                    chans.TryGetValue(1, out var cg);
                    chans.TryGetValue(2, out var cb);
                    chans.TryGetValue(-1, out var ca);
                    for (int y = 0; y < h; y++)
                    {
                        int Y = oy + y;
                        if (Y >= height) break;
                        for (int x = 0; x < w; x++)
                        {
                            int X = ox + x;
                            if (X >= width) break;
                            int s = y * w + x;
                            int d = (Y * width + X) * 4;
                            img.P[d] = cr != null ? cr[s] : (byte)0;
                            img.P[d + 1] = cg != null ? cg[s] : (byte)0;
                            img.P[d + 2] = cb != null ? cb[s] : (byte)0;
                            img.P[d + 3] = ca != null ? ca[s] : (byte)255;
                        }
                    }
                    layers.Add(new Layer { Name = rec.Name, Image = img });
                }
                fs.Position = lmEnd;
                return layers;   // 由下往上
            }
        }

        class Record
        {
            public int Top, Left, Bottom, Right;
            public List<(int, long)> Channels = new List<(int, long)>();
            public string Name;
            public bool IsGroupMarker;
        }

        static Record ReadRecord(BigEndianReader r, Stream fs)
        {
            var rec = new Record
            {
                Top = r.ReadS32(),
                Left = r.ReadS32(),
                Bottom = r.ReadS32(),
                Right = r.ReadS32(),
            };
            int nch = r.ReadU16();
            for (int c = 0; c < nch; c++) rec.Channels.Add((r.ReadS16(), r.ReadU32()));
            r.ReadAscii(4);   // 8BIM
            r.ReadAscii(4);   // blend mode
            r.Skip(4);        // opacity, clipping, flags, filler
            long extraLen = r.ReadU32();
            long extraEnd = fs.Position + extraLen;
            r.Skip(r.ReadU32());   // mask data
            r.Skip(r.ReadU32());   // blending ranges
            int nameLen = fs.ReadByte();
            var nameBytes = r.ReadBytes(nameLen);
            int padded = (nameLen + 1 + 3) / 4 * 4;
            r.Skip(padded - nameLen - 1);
            rec.Name = Encoding.UTF8.GetString(nameBytes);
            while (fs.Position + 12 <= extraEnd)
            {
                string sig = r.ReadAscii(4);
                if (sig != "8BIM" && sig != "8B64") break;
                string key = r.ReadAscii(4);
                long len = r.ReadU32();
                long end = fs.Position + len;
                if (key == "luni")
                {
                    int n = (int)r.ReadU32();
                    var sb = new StringBuilder();
                    for (int i = 0; i < n; i++)
                    {
                        char ch = (char)r.ReadU16();
                        if (ch != 0) sb.Append(ch);
                    }
                    rec.Name = sb.ToString();
                }
                else if (key == "lsct" || key == "lsdk")
                {
                    int type = (int)r.ReadU32();
                    if (type == 1 || type == 2 || type == 3) rec.IsGroupMarker = true;
                }
                fs.Position = end + (len & 1);   // 對齊
                if (fs.Position > extraEnd) fs.Position = extraEnd;
            }
            fs.Position = extraEnd;
            return rec;
        }

        static byte[] ReadChannel(BigEndianReader r, int comp, int w, int h)
        {
            var data = new byte[Math.Max(0, w * h)];
            if (w <= 0 || h <= 0) return data;
            if (comp == 0)
            {
                var raw = r.ReadBytes(w * h);
                Buffer.BlockCopy(raw, 0, data, 0, raw.Length);
            }
            else if (comp == 1)
            {
                var lens = new int[h];
                for (int y = 0; y < h; y++) lens[y] = r.ReadU16();
                for (int y = 0; y < h; y++)
                {
                    var row = r.ReadBytes(lens[y]);
                    int i = 0, x = 0;
                    while (i < row.Length && x < w)
                    {
                        int n = (sbyte)row[i++];
                        if (n >= 0)
                        {
                            for (int k = 0; k <= n && x < w && i < row.Length; k++) data[y * w + x++] = row[i++];
                        }
                        else if (n != -128)
                        {
                            byte v = row[i++];
                            for (int k = 0; k < 1 - n && x < w; k++) data[y * w + x++] = v;
                        }
                    }
                }
            }
            else throw new InvalidDataException("不支援的 PSD 壓縮方式：" + comp);
            return data;
        }

        class BigEndianReader : IDisposable
        {
            readonly Stream s;
            readonly byte[] buf = new byte[8];
            public BigEndianReader(Stream s) { this.s = s; }

            void Fill(int n)
            {
                int got = 0;
                while (got < n)
                {
                    int k = s.Read(buf, got, n - got);
                    if (k <= 0) throw new EndOfStreamException();
                    got += k;
                }
            }

            public int ReadU16() { Fill(2); return (buf[0] << 8) | buf[1]; }
            public int ReadS16() { return (short)ReadU16(); }
            public long ReadU32() { Fill(4); return ((long)buf[0] << 24) | ((long)buf[1] << 16) | ((long)buf[2] << 8) | buf[3]; }
            public int ReadS32() { return (int)ReadU32(); }
            public void Skip(long n) { s.Position += n; }

            public byte[] ReadBytes(int n)
            {
                var b = new byte[n];
                int got = 0;
                while (got < n)
                {
                    int k = s.Read(b, got, n - got);
                    if (k <= 0) throw new EndOfStreamException();
                    got += k;
                }
                return b;
            }

            public string ReadAscii(int n) => Encoding.ASCII.GetString(ReadBytes(n));
            public void Dispose() { }
        }
    }
}
