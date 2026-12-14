using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace BrokenOpener
{
    /// <summary>CD'deki bir ses parçası: hangi dosyada, nereden nereye.</summary>
    class AudioTrack
    {
        public int No;
        public string File;
        public long Offset, Length;     // dosya içinde bayt
        public int Sector = 2352;       // 2448: her sektörün sonunda 96 bayt alt kanal var
        public string Title = "", Performer = "";
    }

    /// <summary>
    /// Disk kalıbının içindeki veri alanını bulur ve gerekirse düz ISO'ya çevirir.
    /// Her biçimin başlığını ayrı ayrı çözmek yerine ISO 9660 / UDF imzaları aranır: imzanın yeri ve iki imza arasındaki
    /// uzaklık, verinin nereden başladığını ve sektör boyunu verir (BIN, MDF, NRG, IMG, CDI, B5T, PDI… hepsinde çalışır).
    /// CUE / CCD / MDS / NRG başlıkları yalnızca ses parçalarını bulmak için okunur.
    /// </summary>
    class DiscImage
    {
        public string Source, DataFile;
        public bool HasData;
        public long Base;             // ilk sektörün kullanıcı verisi dosyada nerede
        public int Stride;            // sektörler arası uzaklık (2048 = düz)
        public int Lead;              // 2352'lik sektörlerde veriden önceki başlık (Mod 1: 16, Mod 2: 24); yoksa 0
        public long Sectors;
        public long BaseLba;          // çok oturumlu disklerde verinin diskteki yeri
        public bool Udf;
        public long Declared;         // diskin kendi yazdığı boy (sektör)
        public bool Short { get { return Packed == null && Declared > Sectors + 400; } }
        public Isz Packed;            // ISZ ise
        public string Album;          // CUE bir FLAC/WAV/APE dosyasını gösteriyorsa
        public string Error;
        public readonly List<AudioTrack> Audio = new List<AudioTrack>();

        /// <summary>Çevirmeden, olduğu gibi takılabilir mi?</summary>
        public bool Plain { get { return HasData && Packed == null && Stride == 2048 && Base == 0 && BaseLba == 0; } }
        public long IsoSize { get { return Packed != null ? Packed.Size : (BaseLba + Sectors) * 2048; } }

        static readonly string[] Sigs = { "CD001", "BEA01", "NSR02", "NSR03", "BOOT2", "TEA01", "CDW02" };
        static readonly int[] Strides = { 2048, 2352, 2448, 2336, 2056, 2332, 2340, 2368 };

        // ------------------------------------------------------------------ Tanıma
        public static DiscImage Probe(string path)
        {
            var d = new DiscImage();
            d.Source = path;
            string ext = Detect.Ext(path);
            var head = Detect.Head(path, 16);
            if (Detect.Is(head, 0, "IsZ!"))
            {
                d.Packed = Isz.Open(path, out d.Error);
                d.HasData = d.Packed != null;
                return d;
            }
            try
            {
                if (ext == ".cue") { d.ReadCue(path); return d; }
                if (ext == ".ccd") { d.ReadCcd(path); return d; }
                if (ext == ".mds" || Detect.Is(head, 0, "MEDIA DESCRIPTOR")) { d.ReadMds(path); return d; }
                if (ext == ".b5i" || ext == ".b6i" || ext == ".bwi") { path = Sibling(path, ".b5t", ".b6t", ".bwt") ?? path; d.Source = path; }
                if (ext == ".nrg") d.ReadNrg(path);
                d.FindData(path, 0, 0);
            }
            catch (IOException ex) { d.Error = ex.Message; }
            catch (UnauthorizedAccessException ex) { d.Error = ex.Message; }
            return d;
        }

        static string Sibling(string path, params string[] exts)
        {
            string stem = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path));
            foreach (var e in exts) if (File.Exists(stem + e)) return stem + e;
            return null;
        }

        static bool SigAt(byte[] b, int at)
        {
            if (at < 0 || at + 5 > b.Length) return false;
            foreach (var s in Sigs) if (Detect.Is(b, at, s)) return true;
            return false;
        }

        // from: aramanın başladığı yer (veri parçasının başı), end: parçanın sonu (0: dosya sonu)
        bool FindData(string file, long from, long end)
        {
            using (var f = Detect.OpenRead(file))
            {
                if (end <= 0 || end > f.Length) end = f.Length;
                const int window = 4 << 20, overlap = 4096;
                var buf = new byte[window];
                long limit = Math.Min(end, from + (32L << 20));      // öndeki boşluk / ses parçası payı
                for (long at = from; at < limit; at += window - overlap)
                {
                    int n = ReadAt(f, at, buf, 0, (int)Math.Min(window, end - at));
                    for (int i = 1; i + 6 < n; i++)
                    {
                        if (buf[i] != 'C' && buf[i] != 'B') continue;
                        bool cd = Detect.Is(buf, i, "CD001");
                        if (!cd && !Detect.Is(buf, i, "BEA01")) continue;
                        if (cd && buf[i - 1] != 1 && buf[i - 1] != 0) continue;
                        if (!cd && buf[i - 1] != 0) continue;
                        foreach (int s in Strides)
                        {
                            if (i + s + 5 > n || !SigAt(buf, i + s)) continue;
                            long b = at + i - 1 - 16L * s;
                            if (b < 0) continue;
                            DataFile = file;
                            Base = b;
                            Stride = s;
                            Udf = !cd;
                            Lead = 0;
                            if (s >= 2352)
                            {
                                if (Sync(buf, i - 1 - 16)) Lead = 16;
                                else if (Sync(buf, i - 1 - 24)) Lead = 24;
                            }
                            Sectors = (end - Base - 2048) / s + 1;      // son sektörün kuyruğu eksik olabilir
                            HasData = Sectors > 16;
                            if (HasData && cd) FindLba(f);
                            return HasData;
                        }
                    }
                    if (n < window) break;
                }
            }
            return false;
        }

        static bool Sync(byte[] b, int at)
        {
            if (at < 0 || at + 12 > b.Length || b[at] != 0 || b[at + 11] != 0) return false;
            for (int i = 1; i < 11; i++) if (b[at + i] != 0xFF) return false;
            return true;
        }

        static int ReadAt(Stream f, long pos, byte[] b, int off, int len)
        {
            f.Position = pos;
            int got = 0, n;
            while (got < len && (n = f.Read(b, off + got, len - got)) > 0) got += n;
            return got;
        }

        // Çok oturumlu disklerde (ör. müzik + veri) adresler diskin başından sayılır. Kök klasör kaydı kendi adresini
        // içerdiği için verinin gerçek başlangıcı oradan bulunur.
        void FindLba(Stream f)
        {
            var b = new byte[2048];
            if (ReadAt(f, Base + 16L * Stride, b, 0, 2048) < 2048 || !Detect.Is(b, 1, "CD001")) return;
            Declared = BitConverter.ToUInt32(b, 80);
            long root = BitConverter.ToUInt32(b, 158);
            if (root < 17) return;
            if (RootAt(f, root, root, b)) return;
            for (long i = 17; i < Math.Min(Sectors, 3000); i++)
                if (RootAt(f, i, root, b)) { if (root > i) { BaseLba = root - i; Declared = 0; } return; }
        }

        bool RootAt(Stream f, long sector, long root, byte[] b)
        {
            if (sector >= Sectors || ReadAt(f, Base + sector * Stride, b, 0, 64) < 64) return false;
            return b[0] >= 34 && BitConverter.ToUInt32(b, 2) == root && b[32] == 1 && b[33] == 0;
        }

        // ------------------------------------------------------------------ Düz ISO'ya çevirme
        public void Convert(string dest, Action<double> progress, Func<bool> cancelled)
        {
            if (Packed != null) { Packed.Unpack(dest, progress, cancelled); return; }
            using (var f = Detect.OpenRead(DataFile))
            using (var o = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20))
            {
                if (BaseLba > 0) { SetSparse(o.SafeFileHandle); o.SetLength((BaseLba + Sectors) * 2048); o.Position = BaseLba * 2048; }
                const int batch = 512;
                var src = new byte[batch * Stride];
                var dst = new byte[batch * 2048];
                long i = 0;
                bool end = false;
                while (i < Sectors && !end)
                {
                    if (cancelled()) throw new OperationCanceledException();
                    int n = (int)Math.Min(batch, Sectors - i);
                    int got = ReadAt(f, Base - Lead + i * Stride, src, 0, n * Stride), k = 0;
                    for (; k < n; k++)
                    {
                        int at = k * Stride;
                        if (at + Lead + 2048 > got) { end = true; break; }
                        if (Lead > 0 && !Sync(src, at)) { end = true; break; }       // veri parçası bitti (ses başlıyor)
                        Buffer.BlockCopy(src, at + Lead, dst, k * 2048, 2048);
                    }
                    o.Write(dst, 0, k * 2048);
                    i += k;
                    if (progress != null) progress((double)i / Sectors);
                }
                o.SetLength((BaseLba + i) * 2048);
                if (BaseLba > 40)
                {
                    // sürücü tanımlayıcıları diskin başında da olmalı
                    var s = new byte[2048];
                    for (int d = 16; d < 32; d++)
                    {
                        if (ReadAt(f, Base + (long)d * Stride, s, 0, 2048) < 2048 || !SigAt(s, 1)) break;
                        o.Position = d * 2048L;
                        o.Write(s, 0, 2048);
                        if (s[0] == 255) break;
                    }
                }
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr inb, int inl, IntPtr outb, int outl, out int ret, IntPtr ov);
        static void SetSparse(SafeFileHandle h) { int r; DeviceIoControl(h, 0x000900C4, IntPtr.Zero, 0, IntPtr.Zero, 0, out r, IntPtr.Zero); }

        // ------------------------------------------------------------------ Ses parçaları → WAV
        public long AudioSize { get { long s = 0; foreach (var t in Audio) s += t.Length / t.Sector * 2352; return s; } }

        public void ExtractAudio(string dir, Action<double> progress, Func<bool> cancelled)
        {
            Directory.CreateDirectory(dir);
            long total = Math.Max(1, AudioSize), done = 0;
            foreach (var t in Audio)
            {
                string title = t.Title == "" ? L.T("Parça", "Track") : (t.Performer == "" ? "" : t.Performer + " - ") + t.Title;
                foreach (char c in Path.GetInvalidFileNameChars()) title = title.Replace(c, '_');
                using (var f = Detect.OpenRead(t.File))
                using (var o = File.Create(Path.Combine(dir, t.No.ToString("00") + " - " + title + ".wav")))
                {
                    long sectors = t.Length / t.Sector;
                    bool swap = BigEndian(f, t);
                    WavHeader(o, sectors * 2352);
                    var b = new byte[t.Sector * 256];
                    for (long i = 0; i < sectors; )
                    {
                        if (cancelled()) throw new OperationCanceledException();
                        int n = (int)Math.Min(256, sectors - i);
                        int got = ReadAt(f, t.Offset + i * t.Sector, b, 0, n * t.Sector);
                        for (int k = 0; k < n && (k + 1) * t.Sector <= got; k++)
                        {
                            int at = k * t.Sector;
                            if (swap) for (int x = at; x < at + 2352; x += 2) { byte v = b[x]; b[x] = b[x + 1]; b[x + 1] = v; }
                            o.Write(b, at, 2352);
                        }
                        if (got < n * t.Sector) break;
                        i += n;
                        done += n * 2352L;
                        if (progress != null) progress((double)done / total);
                    }
                }
            }
        }

        static void WavHeader(Stream o, long len)
        {
            var w = new BinaryWriter(o);
            uint n = (uint)Math.Min(len, uint.MaxValue - 44);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(n + 36); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(44100); w.Write(176400); w.Write((short)4); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n);
            w.Flush();
        }

        // Bazı kalıplar sesi ters bayt sırasıyla saklar. Doğru sırada ses dalgası yumuşaktır: hangisi daha yumuşaksa o.
        static bool BigEndian(Stream f, AudioTrack t)
        {
            var b = new byte[2352 * 20];
            double le = 0, be = 0;
            for (int part = 1; part <= 3; part++)
            {
                long at = t.Offset + t.Length / t.Sector * part / 4 * t.Sector;
                int n = ReadAt(f, at, b, 0, Math.Min(b.Length, t.Sector));
                for (int i = 4; i + 1 < Math.Min(n, 2352); i += 2)
                {
                    le += Math.Abs((short)(b[i] | b[i + 1] << 8) - (short)(b[i - 4] | b[i - 3] << 8));
                    be += Math.Abs((short)(b[i + 1] | b[i] << 8) - (short)(b[i - 3] | b[i - 4] << 8));
                }
            }
            return be * 1.5 < le;
        }

        // ------------------------------------------------------------------ CUE
        class CueTrack { public int No, Size; public bool Data; public long I0 = -1, I1 = -1; public string Title = "", Performer = ""; }

        static string ReadText(string path)
        {
            var b = File.ReadAllBytes(path);
            try { return new UTF8Encoding(false, true).GetString(b).TrimStart('﻿'); }
            catch (ArgumentException) { return Encoding.Default.GetString(b); }
        }

        void ReadCue(string cue)
        {
            string dir = Path.GetDirectoryName(cue), file = null, albumPerformer = "";
            var group = new List<CueTrack>();
            bool missing = false;
            foreach (var raw in ReadText(cue).Split('\n'))
            {
                string line = raw.Trim();
                var m = Regex.Match(line, "^FILE\\s+(?:\"([^\"]+)\"|(\\S+))\\s*(\\S*)", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    Flush(file, group);
                    string name = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                    file = FindBin(dir, cue, name);
                    if (file == null) { missing = true; Error = string.Format(L.T("CUE dosyasının gösterdiği \"{0}\" bulunamadı. CUE sadece birkaç satırlık bir tarif; asıl veri bu dosyada. İkisi aynı klasörde olmalı.", "\"{0}\", which the CUE file points to, wasn't found. A CUE is only a few lines of description; the data is in that file. Keep both in the same folder."), Path.GetFileName(name)); continue; }
                    string e = Detect.Ext(file);
                    if (Detect.In(Detect.AudioExt, e)) { if (Album == null) Album = file; file = null; }
                    continue;
                }
                m = Regex.Match(line, @"^TRACK\s+(\d+)\s+(\S+)", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    var t = new CueTrack();
                    t.No = int.Parse(m.Groups[1].Value);
                    string mode = m.Groups[2].Value.ToUpperInvariant();
                    t.Data = mode != "AUDIO" && mode != "CDG";
                    t.Size = mode == "CDG" ? 2448 : 2352;
                    int sl = mode.IndexOf('/'), sz;
                    if (sl > 0 && int.TryParse(mode.Substring(sl + 1), out sz) && sz >= 2048 && sz <= 2448) t.Size = sz;
                    t.Performer = albumPerformer;
                    group.Add(t);
                    continue;
                }
                var cur = group.Count > 0 ? group[group.Count - 1] : null;
                m = Regex.Match(line, @"^INDEX\s+(\d+)\s+(\d+):(\d+):(\d+)", RegexOptions.IgnoreCase);
                if (m.Success && cur != null)
                {
                    long lba = (long.Parse(m.Groups[2].Value) * 60 + long.Parse(m.Groups[3].Value)) * 75 + long.Parse(m.Groups[4].Value);
                    int ix = int.Parse(m.Groups[1].Value);
                    if (ix == 0) cur.I0 = lba; else if (ix == 1) cur.I1 = lba;
                    continue;
                }
                m = Regex.Match(line, "^(TITLE|PERFORMER)\\s+\"?([^\"]*)\"?", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    bool title = m.Groups[1].Value.Equals("TITLE", StringComparison.OrdinalIgnoreCase);
                    if (cur == null) { if (!title) albumPerformer = m.Groups[2].Value.Trim(); }
                    else if (title) cur.Title = m.Groups[2].Value.Trim();
                    else cur.Performer = m.Groups[2].Value.Trim();
                }
            }
            Flush(file, group);
            if (HasData && !missing) Error = null;
        }

        static string FindBin(string dir, string cue, string name)
        {
            string p = Path.Combine(dir, Path.GetFileName(name.Replace('/', '\\')));
            if (File.Exists(p)) return p;
            // ad değiştirilmiş olabilir: CUE ile aynı adlı, yoksa klasördeki tek BIN
            foreach (var e in new[] { ".bin", ".img", ".iso", ".flac", ".ape", ".wav", ".wv" })
            {
                string s = Path.Combine(dir, Path.GetFileNameWithoutExtension(cue) + e);
                if (File.Exists(s)) return s;
            }
            var bins = Directory.GetFiles(dir, "*.bin");
            return bins.Length == 1 ? bins[0] : null;
        }

        // Aynı dosyadaki parçaların bayt yerleri (her parçanın sektör boyu farklı olabilir)
        void Flush(string file, List<CueTrack> g)
        {
            if (file != null && g.Count > 0)
            {
                long len = new FileInfo(file).Length, pos = 0, prev = 0;
                var start = new long[g.Count + 1];
                var edge = new long[g.Count + 1];
                for (int i = 0; i < g.Count; i++)
                {
                    long one = Math.Max(0, g[i].I1), b = g[i].I0 >= 0 ? g[i].I0 : one;
                    pos += (b - prev) * (i == 0 ? g[0].Size : g[i - 1].Size);
                    prev = b;
                    edge[i] = pos;
                    start[i] = pos + (one - b) * g[i].Size;
                }
                edge[g.Count] = len;
                for (int i = 0; i < g.Count; i++)
                {
                    long end = i + 1 < g.Count ? edge[i + 1] : len;
                    if (g[i].Data) { if (!HasData) FindData(file, edge[i], end); }
                    else if (end - start[i] >= g[i].Size * 75L)
                    {
                        var a = new AudioTrack();
                        a.No = g[i].No; a.File = file; a.Offset = start[i]; a.Length = end - start[i]; a.Sector = g[i].Size;
                        a.Title = g[i].Title; a.Performer = g[i].Performer;
                        Audio.Add(a);
                    }
                }
            }
            g.Clear();
        }

        // ------------------------------------------------------------------ CCD
        void ReadCcd(string ccd)
        {
            string img = Sibling(ccd, ".img", ".bin");
            if (img == null) { Error = L.T("CCD'nin yanında aynı adlı .img dosyası olmalı; bulunamadı. Asıl veri orada.", "A .img file with the same name must be next to the CCD; it wasn't found. The data is in there."); return; }
            long len = new FileInfo(img).Length;
            var tracks = new List<long[]>();   // no, mod, lba
            foreach (var raw in ReadText(ccd).Split('\n'))
            {
                string line = raw.Trim();
                var m = Regex.Match(line, @"^\[TRACK\s+(\d+)\]", RegexOptions.IgnoreCase);
                if (m.Success) { tracks.Add(new[] { long.Parse(m.Groups[1].Value), 1L, 0L }); continue; }
                if (line.StartsWith("[")) { if (tracks.Count > 0 && !line.StartsWith("[TRACK", StringComparison.OrdinalIgnoreCase)) tracks.Add(new[] { -1L, 1L, 0L }); continue; }
                if (tracks.Count == 0) continue;
                var t = tracks[tracks.Count - 1];
                m = Regex.Match(line, @"^MODE\s*=\s*(\d+)", RegexOptions.IgnoreCase);
                if (m.Success) t[1] = long.Parse(m.Groups[1].Value);
                m = Regex.Match(line, @"^INDEX\s+1\s*=\s*(\d+)", RegexOptions.IgnoreCase);
                if (m.Success) t[2] = long.Parse(m.Groups[1].Value);
            }
            tracks.RemoveAll(delegate (long[] t) { return t[0] < 0; });
            for (int i = 0; i < tracks.Count; i++)
            {
                long from = tracks[i][2] * 2352, end = i + 1 < tracks.Count ? tracks[i + 1][2] * 2352 : len;
                if (tracks[i][1] != 0) { if (!HasData) FindData(img, from, end); }
                else if (end - from >= 2352 * 75) Audio.Add(new AudioTrack { No = (int)tracks[i][0], File = img, Offset = from, Length = end - from });
            }
            if (!HasData && tracks.TrueForAll(delegate (long[] t) { return t[1] != 0; })) FindData(img, 0, 0);
        }

        // ------------------------------------------------------------------ MDS (Alcohol)
        void ReadMds(string mds)
        {
            string mdf = Sibling(mds, ".mdf", ".iso", ".bin");
            if (mdf == null) { Error = L.T("MDS'nin yanında aynı adlı .mdf dosyası olmalı; bulunamadı. Asıl veri orada.", "A .mdf file with the same name must be next to the MDS; it wasn't found. The data is in there."); return; }
            var b = File.ReadAllBytes(mds);
            long len = new FileInfo(mdf).Length;
            var starts = new List<long[]>();   // no, ses mi, başlangıç, sektör
            try
            {
                int sessions = BitConverter.ToUInt16(b, 0x14), so = BitConverter.ToInt32(b, 0x50);
                for (int s = 0; s < sessions; s++)
                {
                    int sb = so + s * 24, blocks = b[sb + 10], to = BitConverter.ToInt32(b, sb + 20);
                    for (int i = 0; i < blocks; i++)
                    {
                        int t = to + i * 80, point = b[t + 4];
                        if (point < 1 || point > 99) continue;
                        starts.Add(new[] { point, (b[t] & 7) == 1 ? 1L : 0L, BitConverter.ToInt64(b, t + 0x28), BitConverter.ToUInt16(b, t + 0x10) });
                    }
                }
            }
            catch (ArgumentException) { starts.Clear(); }
            catch (IndexOutOfRangeException) { starts.Clear(); }
            for (int i = 0; i < starts.Count; i++)
            {
                long end = i + 1 < starts.Count ? starts[i + 1][2] : len;
                if (starts[i][2] < 0 || end > len || end <= starts[i][2]) continue;
                if (starts[i][1] == 0) { if (!HasData) FindData(mdf, starts[i][2], end); }
                else if (starts[i][3] == 2352 || starts[i][3] == 2448)
                    Audio.Add(new AudioTrack { No = (int)starts[i][0], File = mdf, Offset = starts[i][2], Length = end - starts[i][2], Sector = (int)starts[i][3] });
            }
            if (!HasData && Audio.Count == 0) FindData(mdf, 0, 0);
        }

        // ------------------------------------------------------------------ NRG (Nero): sadece ses parçaları
        static long Be(byte[] b, int at, int n) { long v = 0; for (int i = 0; i < n; i++) v = v << 8 | b[at + i]; return v; }

        void ReadNrg(string nrg)
        {
            using (var f = Detect.OpenRead(nrg))
            {
                if (f.Length < 4096) return;
                var t = new byte[12];
                ReadAt(f, f.Length - 12, t, 0, 12);
                long at = Detect.Is(t, 0, "NER5") ? Be(t, 4, 8) : Detect.Is(t, 4, "NERO") ? Be(t, 8, 4) : -1;
                if (at < 0 || at > f.Length - 8) return;
                int no = 0;
                for (int guard = 0; guard < 400 && at + 8 <= f.Length; guard++)
                {
                    var h = new byte[8];
                    ReadAt(f, at, h, 0, 8);
                    string id = Encoding.ASCII.GetString(h, 0, 4);
                    long size = Be(h, 4, 4);
                    if (id == "END!" || size < 0 || at + 8 + size > f.Length) break;
                    if (size < 1 << 20 && (id == "DAOX" || id == "DAOI" || id == "ETN2" || id == "ETNF"))
                    {
                        var c = new byte[size];
                        ReadAt(f, at + 8, c, 0, c.Length);
                        bool wide = id == "DAOX" || id == "ETN2", dao = id[0] == 'D';
                        int w = wide ? 8 : 4, step = dao ? 18 + 3 * w : wide ? 32 : 20;
                        for (int o = dao ? 22 : 0; o + step <= c.Length; o += step)
                        {
                            no++;
                            int mode = dao ? c[o + 14] : (int)Be(c, o + 2 * w, 4), sector = mode == 0x10 ? 2448 : 2352;
                            if (mode != 0x07 && mode != 0x10) continue;
                            long from = dao ? Be(c, o + 18 + w, w) : Be(c, o, w), end = dao ? Be(c, o + 18 + 2 * w, w) : from + Be(c, o + w, w);
                            if (from < 0 || end > f.Length || end - from < sector * 75) continue;
                            Audio.Add(new AudioTrack { No = no, File = nrg, Offset = from, Length = end - from, Sector = sector });
                        }
                    }
                    at += 8 + size;
                }
            }
        }
    }
}
