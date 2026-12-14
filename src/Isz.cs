using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace BrokenOpener
{
    /// <summary>
    /// Sıkıştırılmış ISO (UltraISO'nun ISZ biçimi). EZB Systems'in yayımladığı "ISZ File Format Specification" belgesine göre:
    /// 64 baytlık başlık, parça tablosu, sonra zlib / bzip2 / düz / sıfır parçalar. Çok dosyalı setler .isz, .i01, .i02…
    /// </summary>
    class Isz
    {
        static readonly byte[] Key = { 0xB6, 0x8C, 0xA5, 0xDE };   // tablolar "IsZ!"nin tersiyle karıştırılır

        struct Segment { public long Size; public int Count, First, Offset, Left; }

        string path;
        int block;
        long dataOffset;
        uint[] chunks;                     // üst 2 bit tür, alt 22 bit uzunluk
        readonly List<Segment> segs = new List<Segment>();
        public long Size { get; private set; }

        public static Isz Open(string path, out string error)
        {
            error = null;
            try
            {
                using (var f = Detect.OpenRead(path))
                {
                    var r = new BinaryReader(f);
                    r.ReadBytes(4);
                    int headerSize = r.ReadByte();
                    r.ReadByte(); r.ReadUInt32();
                    int sector = r.ReadUInt16();
                    uint sectors = r.ReadUInt32();
                    int crypt = r.ReadByte();
                    r.ReadInt64();
                    uint count = r.ReadUInt32(), blockSize = r.ReadUInt32();
                    int ptrLen = r.ReadByte();
                    r.ReadByte();
                    uint ptrOffset = r.ReadUInt32(), segOffset = r.ReadUInt32(), data = r.ReadUInt32();
                    if (crypt != 0) { error = L.T("Bu ISZ parolayla şifrelenmiş; şifreli ISZ açılamıyor.", "This ISZ is encrypted with a password; encrypted ISZ files can't be opened."); return null; }
                    if (sector == 0 || blockSize == 0 || blockSize > 64 << 20 || count > 50000000 || headerSize < 48) throw new InvalidDataException();

                    var z = new Isz();
                    z.path = path;
                    z.Size = (long)sector * sectors;
                    z.block = (int)blockSize;
                    z.dataOffset = data;
                    if (segOffset != 0)
                    {
                        f.Position = segOffset;
                        for (int i = 0; i < 100; i++)
                        {
                            var b = r.ReadBytes(24);
                            if (b.Length < 24) break;
                            for (int k = 0; k < 24; k++) b[k] ^= Key[k & 3];
                            var s = new Segment();
                            s.Size = BitConverter.ToInt64(b, 0);
                            s.Count = BitConverter.ToInt32(b, 8); s.First = BitConverter.ToInt32(b, 12);
                            s.Offset = BitConverter.ToInt32(b, 16); s.Left = BitConverter.ToInt32(b, 20);
                            if (s.Size == 0) break;
                            z.segs.Add(s);
                        }
                    }
                    if (z.segs.Count == 0) z.segs.Add(new Segment { Count = (int)count, Offset = (int)data });
                    if (ptrOffset != 0)
                    {
                        if (ptrLen != 3) throw new InvalidDataException();
                        f.Position = ptrOffset;
                        var t = r.ReadBytes((int)count * 3);
                        if (t.Length < count * 3) throw new InvalidDataException();
                        z.chunks = new uint[count];
                        for (int i = 0; i < t.Length; i++) t[i] ^= Key[i & 3];
                        for (int i = 0; i < count; i++) z.chunks[i] = (uint)(t[i * 3] | t[i * 3 + 1] << 8 | t[i * 3 + 2] << 16);
                    }
                    return z;
                }
            }
            catch (Exception)
            {
                if (error == null) error = L.T("ISZ başlığı okunamadı; dosya bozuk ya da yarım inmiş olabilir.", "Couldn't read the ISZ header; the file may be damaged or incomplete.");
                return null;
            }
        }

        string PartPath(int i) { return i == 0 ? path : Path.ChangeExtension(path, ".i" + i.ToString("00")); }

        public void Unpack(string dest, Action<double> progress, Func<bool> cancelled)
        {
            using (var o = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20))
            {
                var parts = new List<FileStream>();
                try
                {
                    for (int i = 0; i < segs.Count; i++)
                    {
                        if (!File.Exists(PartPath(i))) throw new FileNotFoundException(string.Format(L.T("ISZ setinin bir parçası eksik: {0}", "A part of the ISZ set is missing: {0}"), Path.GetFileName(PartPath(i))));
                        parts.Add(Detect.OpenRead(PartPath(i)));
                    }
                    if (chunks == null)
                    {
                        // tablo yok: veri sıkıştırılmadan duruyor
                        parts[0].Position = dataOffset;
                        var b = new byte[1 << 20];
                        long left = Size;
                        int n;
                        while (left > 0 && (n = parts[0].Read(b, 0, (int)Math.Min(b.Length, left))) > 0)
                        {
                            if (cancelled()) throw new OperationCanceledException();
                            o.Write(b, 0, n);
                            left -= n;
                            progress(1 - (double)left / Size);
                        }
                        return;
                    }
                    var outb = new byte[block];
                    for (int s = 0; s < segs.Count; s++)
                    {
                        long at = segs[s].Offset;
                        for (int k = 0; k < segs[s].Count; k++)
                        {
                            if (cancelled()) throw new OperationCanceledException();
                            int c = segs[s].First + k;
                            if (c >= chunks.Length) break;
                            uint type = chunks[c] >> 22;
                            int len = (int)(chunks[c] & 0x3FFFFF);
                            int want = (int)Math.Min(block, Size - (long)c * block);
                            Array.Clear(outb, 0, outb.Length);
                            if (type != 0)
                            {
                                var d = new byte[len];
                                int left = k == segs[s].Count - 1 ? segs[s].Left : 0;   // son parça sonraki dosyada devam ediyor olabilir
                                Fill(parts[s], at, d, 0, len - left);
                                if (left > 0) Fill(parts[s + 1], segs[s + 1].Offset - left, d, len - left, left);
                                if (type == 1) Buffer.BlockCopy(d, 0, outb, 0, Math.Min(len, want));
                                else if (type == 2) Inflate(d, outb, want);
                                else
                                {
                                    d[0] = (byte)'B'; d[1] = (byte)'Z'; d[2] = (byte)'h';   // ISZ bu üç baytı değiştirir
                                    BZip2.Decode(d, outb, want);
                                }
                                at += len;
                            }
                            o.Write(outb, 0, want);
                            progress((double)(c + 1) / chunks.Length);
                        }
                    }
                }
                finally { foreach (var p in parts) p.Dispose(); }
            }
        }

        static void Fill(Stream f, long at, byte[] b, int off, int len)
        {
            f.Position = at;
            int n;
            while (len > 0 && (n = f.Read(b, off, len)) > 0) { off += n; len -= n; }
            if (len > 0) throw new InvalidDataException(L.T("ISZ yarım: veri beklenenden önce bitti.", "The ISZ is incomplete: the data ended early."));
        }

        static void Inflate(byte[] d, byte[] o, int want)
        {
            using (var z = new DeflateStream(new MemoryStream(d, 2, d.Length - 2), CompressionMode.Decompress))
            {
                int got = 0, n;
                while (got < want && (n = z.Read(o, got, want - got)) > 0) got += n;
                if (got < want) throw new InvalidDataException();
            }
        }
    }

    /// <summary>Küçük bzip2 çözücü (ISZ parçaları için; .bz2 dosyalarını 7-Zip açar).</summary>
    class BZip2
    {
        readonly byte[] d;
        int pos, bit;

        BZip2(byte[] data) { d = data; }

        public static void Decode(byte[] data, byte[] o, int want)
        {
            int n = new BZip2(data).Run(o, want);
            if (n < want) throw new InvalidDataException();
        }

        int Bits(int n)
        {
            int v = 0;
            while (n-- > 0)
            {
                if (pos >= d.Length) throw new InvalidDataException();
                v = v << 1 | (d[pos] >> (7 - bit) & 1);
                if (++bit == 8) { bit = 0; pos++; }
            }
            return v;
        }

        int Run(byte[] o, int want)
        {
            if (Bits(8) != 'B' || Bits(8) != 'Z' || Bits(8) != 'h') throw new InvalidDataException();
            int max = (Bits(8) - '0') * 100000, at = 0;
            if (max < 100000 || max > 900000) throw new InvalidDataException();
            var tt = new int[max];
            while (at < want)
            {
                int a = Bits(24), b = Bits(24);
                if (a == 0x177245 && b == 0x385090) break;                 // akışın sonu
                if (a != 0x314159 || b != 0x265359) throw new InvalidDataException();
                Bits(32);                                                   // blok CRC'si
                at = Block(tt, o, at, want);
            }
            return at;
        }

        int Block(int[] tt, byte[] o, int at, int want)
        {
            if (Bits(1) != 0) throw new InvalidDataException();             // eski "randomised" blok
            int orig = Bits(24), used = Bits(16), nsym = 0;
            var map = new byte[256];
            for (int i = 0; i < 16; i++)
                if ((used >> (15 - i) & 1) != 0)
                {
                    int m = Bits(16);
                    for (int j = 0; j < 16; j++) if ((m >> (15 - j) & 1) != 0) map[nsym++] = (byte)(i * 16 + j);
                }
            int groups = Bits(3), nsel = Bits(15), alpha = nsym + 2;
            if (groups < 2 || groups > 6 || nsel < 1) throw new InvalidDataException();
            var mtf = new int[groups];
            for (int i = 0; i < groups; i++) mtf[i] = i;
            var sel = new byte[nsel];
            for (int i = 0; i < nsel; i++)
            {
                int j = 0;
                while (Bits(1) != 0) if (++j >= groups) throw new InvalidDataException();
                int v = mtf[j];
                for (; j > 0; j--) mtf[j] = mtf[j - 1];
                mtf[0] = v;
                sel[i] = (byte)v;
            }
            int[][] limit = new int[groups][], bas = new int[groups][], perm = new int[groups][];
            for (int t = 0; t < groups; t++)
            {
                var len = new int[alpha];
                int l = Bits(5);
                for (int i = 0; i < alpha; i++)
                {
                    while (true)
                    {
                        if (l < 1 || l > 20) throw new InvalidDataException();
                        if (Bits(1) == 0) break;
                        l += Bits(1) == 0 ? 1 : -1;
                    }
                    len[i] = l;
                }
                // kanonik Huffman tabloları
                limit[t] = new int[22]; bas[t] = new int[22]; perm[t] = new int[alpha];
                int p = 0, code = 0;
                for (int n = 1; n <= 20; n++)
                {
                    bas[t][n] = p - code;
                    for (int i = 0; i < alpha; i++) if (len[i] == n) { perm[t][p++] = i; code++; }
                    limit[t][n] = code - 1;
                    code <<= 1;
                }
            }
            var sym = new byte[256];
            for (int i = 0; i < 256; i++) sym[i] = (byte)i;
            var counts = new int[256];
            int count = 0, si = 0, left = 0, g = 0, run = 0, weight = 1;
            while (true)
            {
                if (left == 0) { if (si >= nsel) throw new InvalidDataException(); g = sel[si++]; left = 50; }
                left--;
                int c = 0, n = 0;
                do { if (++n > 20) throw new InvalidDataException(); c = c << 1 | Bits(1); } while (c > limit[g][n] || limit[g][n] + bas[g][n] < 0);
                int s = perm[g][c + bas[g][n]];
                if (s < 2) { run += weight << s; weight <<= 1; continue; }
                if (run > 0)
                {
                    byte v = map[sym[0]];
                    if (count + run > tt.Length) throw new InvalidDataException();
                    counts[v] += run;
                    while (run-- > 0) tt[count++] = v;
                    run = 0; weight = 1;
                }
                if (s == alpha - 1) break;
                int at2 = s - 1;
                byte m = sym[at2];
                Buffer.BlockCopy(sym, 0, sym, 1, at2);
                sym[0] = m;
                if (count >= tt.Length) throw new InvalidDataException();
                counts[map[m]]++;
                tt[count++] = map[m];
            }
            if (orig >= count) throw new InvalidDataException();
            // Burrows-Wheeler'ı geri al
            int sum = 0;
            for (int i = 0; i < 256; i++) { int c = counts[i]; counts[i] = sum; sum += c; }
            for (int i = 0; i < count; i++) tt[counts[tt[i] & 0xFF]++] |= i << 8;
            int ptr = tt[orig] >> 8, same = 0, last = -1;
            for (int i = 0; i < count && at < want; i++)
            {
                int v = tt[ptr];
                ptr = v >> 8;
                int c = v & 0xFF;
                if (same == 4) { for (int k = 0; k < c && at < want; k++) o[at++] = (byte)last; same = 0; last = -1; continue; }
                same = c == last ? same + 1 : 1;
                last = c;
                o[at++] = (byte)c;
            }
            return at;
        }
    }
}
