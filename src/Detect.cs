using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace BrokenOpener
{
    enum Kind { Unknown, Image, Archive, HardDisk, Program, Media, Document, Incomplete, Info }

    class FileType
    {
        public Kind Kind;
        public string Name = "";   // "RAR arşivi", "Nero disk kalıbı"…
        public string Note = "";   // açamıyorsak ya da bilmesi gereken bir şey varsa açıklaması
        public FileType(Kind k, string name) { Kind = k; Name = name; }
        public FileType(Kind k, string name, string note) { Kind = k; Name = name; Note = note; }
    }

    /// <summary>Dosyanın ne olduğunu uzantısına ve ilk baytlarına bakarak söyler (uzantı yanlış ya da eksik olabilir).</summary>
    static class Detect
    {
        public static readonly string[] ImageExt = { ".iso", ".cue", ".bin", ".img", ".mdf", ".mds", ".nrg", ".ccd", ".cdi", ".isz", ".b5t", ".b6t", ".b5i", ".b6i", ".bwt", ".bwi", ".pdi", ".gi", ".c2d", ".udf", ".toast" };
        public static readonly string[] ArchiveExt = { ".rar", ".7z", ".zip", ".r00", ".001", ".tar", ".gz", ".tgz", ".bz2", ".tbz2", ".tbz", ".xz", ".txz", ".zst", ".tzst", ".lzma", ".cab", ".arj", ".lzh", ".lha", ".z", ".wim", ".esd", ".swm", ".dmg", ".hfs", ".vmdk", ".vdi", ".qcow2", ".qcow", ".cpio", ".rpm", ".deb", ".xar", ".squashfs", ".zipx", ".cbr", ".cbz", ".cb7" };
        public static readonly string[] HardDiskExt = { ".vhd", ".vhdx" };
        public static readonly string[] ProgramExt = { ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle", ".msp", ".msu" };
        public static readonly string[] VideoExt = { ".mkv", ".mp4", ".avi", ".m4v", ".mov", ".wmv", ".ts", ".m2ts", ".mts", ".webm", ".flv", ".mpg", ".mpeg", ".vob", ".ogm", ".divx", ".rmvb", ".3gp" };
        public static readonly string[] AudioExt = { ".mp3", ".flac", ".m4a", ".m4b", ".ogg", ".opus", ".wav", ".ape", ".wma", ".aac", ".wv", ".ac3", ".dts", ".dsf", ".aiff" };
        static readonly string[] DocExt = { ".pdf", ".epub", ".mobi", ".azw3", ".djvu", ".txt", ".nfo", ".diz", ".htm", ".html", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".rtf", ".md", ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp" };
        static readonly string[] PartialExt = { ".!ut", ".!qb", ".!bt", ".bc!", ".part", ".crdownload", ".aria2", ".opdownload", ".download", ".td", ".xltd", ".fdmdownload", ".partial" };

        public static bool In(string[] set, string ext) { return Array.IndexOf(set, ext) >= 0; }

        public static string Ext(string path)
        {
            try { return Path.GetExtension(path).ToLowerInvariant(); } catch { return ""; }
        }

        // .r00 … .r99, .s00 … (eski RAR bölümleri), .001 …, .z01 …
        static readonly Regex OldPart = new Regex(@"^\.[r-y]\d\d$", RegexOptions.IgnoreCase);
        static readonly Regex NumPart = new Regex(@"^\.\d{3}$");
        static readonly Regex ZipPart = new Regex(@"^\.z\d\d$", RegexOptions.IgnoreCase);

        public static bool IsVolumeExt(string ext) { return OldPart.IsMatch(ext) || NumPart.IsMatch(ext) || ZipPart.IsMatch(ext); }

        public static FileType Look(string path)
        {
            string ext = Ext(path);
            if (In(PartialExt, ext))
                return new FileType(Kind.Incomplete, L.T("Yarım indirme", "Unfinished download"),
                    L.T("Bu dosyanın indirmesi daha bitmemiş. Torrent programında yüzde 100 olunca adı düzelir; o zaman aç.",
                        "This download isn't finished yet. Once your torrent app shows 100% the file gets its real name; open it then."));

            byte[] head = Head(path, 64);
            if (head == null)
                return new FileType(Kind.Unknown, L.T("Okunamayan dosya", "Unreadable file"), L.T("Dosya okunamadı. Başka bir program kilitlemiş olabilir ya da izin yok.", "The file couldn't be read. Another program may have locked it, or access is denied."));
            if (head.Length == 0)
                return new FileType(Kind.Incomplete, L.T("Boş dosya", "Empty file"), L.T("Dosyanın içi boş (0 bayt). İndirme başlamamış ya da yarıda kalmış olabilir.", "The file is empty (0 bytes). The download may not have started or may have stopped."));
            if (AllZero(head) && LooksUnwritten(path))
                return new FileType(Kind.Incomplete, L.T("Yarım indirme", "Unfinished download"),
                    L.T("Dosyanın içi baştan sona boş görünüyor: torrent programı yerini ayırmış ama daha indirmemiş. İndirme bitince aç.",
                        "The file looks empty throughout: the torrent app reserved its space but hasn't downloaded it yet. Open it when the download finishes."));

            // 1) Adı belli ama açmadıklarımız: ne olduğunu ve ne yapılacağını söyle
            var info = Known(ext);
            if (info != null) return info;

            // 2) İçerik: uzantı ne derse desin
            var m = Magic(path, head, ext);
            if (m != null) return m;

            // 3) Uzantı
            if (In(ImageExt, ext)) return new FileType(Kind.Image, ImageName(ext));
            if (In(HardDiskExt, ext)) return new FileType(Kind.HardDisk, L.T("Sanal hard disk", "Virtual hard disk"));
            if (In(ArchiveExt, ext) || IsVolumeExt(ext)) return new FileType(Kind.Archive, ArchiveName(ext));
            if (In(ProgramExt, ext)) return new FileType(Kind.Program, L.T("Windows programı", "Windows program"));
            if (In(VideoExt, ext)) return new FileType(Kind.Media, L.T("Video", "Video"));
            if (In(AudioExt, ext)) return new FileType(Kind.Media, L.T("Müzik", "Music"));
            if (In(DocExt, ext)) return new FileType(Kind.Document, L.T("Belge", "Document"));
            return new FileType(Kind.Unknown, ext.Length < 2 ? L.T("Uzantısız dosya", "File without extension") : ext.Substring(1).ToUpperInvariant());
        }

        static FileType Known(string ext)
        {
            switch (ext)
            {
                case ".torrent":
                    return new FileType(Kind.Info, L.T("Torrent dosyası", "Torrent file"), L.T("Bu indirilecek şeyin kendisi değil, adresi. Torrent programında (uTorrent, qBittorrent…) aç; inen dosyayı buraya bırak.", "This isn't the download itself, only its address. Open it in your torrent app (uTorrent, qBittorrent…) and drop the downloaded file here."));
                case ".apk": case ".xapk": case ".apks":
                    return new FileType(Kind.Info, L.T("Android uygulaması", "Android app"), L.T("Bu dosya telefona kurulur. Android telefonuna kopyalayıp oradan aç.", "This installs on a phone. Copy it to your Android phone and open it there."));
                case ".ipa":
                    return new FileType(Kind.Info, L.T("iPhone uygulaması", "iPhone app"), L.T("Bu dosya Windows'ta çalışmaz; iPhone ve iPad içindir.", "This doesn't run on Windows; it's for iPhone and iPad."));
                case ".pkg":
                    return new FileType(Kind.Info, L.T("PlayStation ya da Mac paketi", "PlayStation or Mac package"), L.T("Windows'ta kurulamaz: PlayStation'a ya da Mac'e kurulan bir paket.", "Can't be installed on Windows: it's a package for a PlayStation or a Mac."));
                case ".nsp": case ".xci": case ".nsz": case ".xcz":
                    return new FileType(Kind.Info, L.T("Nintendo Switch dosyası", "Nintendo Switch file"), L.T("Bu bir Windows kurulumu değil, Nintendo Switch konsoluna ait.", "This isn't a Windows setup; it belongs to the Nintendo Switch console."));
                case ".chd": case ".cso": case ".wbfs": case ".rvz": case ".gcz": case ".wux": case ".cia": case ".3ds": case ".nds": case ".gba":
                    return new FileType(Kind.Info, L.T("Konsol oyunu kalıbı", "Console game image"), L.T("Bu bir konsol oyunu; sanal sürücüye takılmaz, o konsolun emülatörü doğrudan açar.", "This is a console game; it can't be mounted as a drive, the console's emulator opens it directly."));
                case ".daa": case ".gbi":
                    return new FileType(Kind.Info, L.T("PowerISO kalıbı (DAA)", "PowerISO image (DAA)"), L.T("DAA, PowerISO'nun kapalı biçimi ve şimdilik açılamıyor. Aynı şeyin ISO sürümünü aramanı öneririm.", "DAA is PowerISO's closed format and can't be opened yet. Look for an ISO version of the same thing."));
                case ".uif":
                    return new FileType(Kind.Info, L.T("MagicISO kalıbı (UIF)", "MagicISO image (UIF)"), L.T("UIF, MagicISO'nun kapalı biçimi ve şimdilik açılamıyor. Aynı şeyin ISO sürümünü aramanı öneririm.", "UIF is MagicISO's closed format and can't be opened yet. Look for an ISO version of the same thing."));
                case ".mdx":
                    return new FileType(Kind.Info, L.T("Daemon Tools kalıbı (MDX)", "Daemon Tools image (MDX)"), L.T("MDX, Daemon Tools'un kapalı biçimi ve açılamıyor. Aynı şeyin ISO ya da MDF sürümünü aramanı öneririm.", "MDX is Daemon Tools' closed format and can't be opened. Look for an ISO or MDF version of the same thing."));
                case ".ace":
                    return new FileType(Kind.Info, L.T("ACE arşivi", "ACE archive"), L.T("ACE bilerek desteklenmiyor: biçimi açan tek kütüphanede 2019'da ciddi bir güvenlik açığı bulundu ve bu uzantı o günden beri virüs yaymak için kullanılıyor.", "ACE is left out on purpose: the only library for it had a serious security hole in 2019, and the extension has been used to spread malware since."));
                case ".sfv": case ".md5": case ".sha1": case ".sha256":
                    return new FileType(Kind.Info, L.T("Özet dosyası", "Checksum file"), L.T("Bu sadece yanındaki dosyaların sağlam inip inmediğini denetlemek için. Asıl dosyayı (.rar, .iso…) aç.", "This only checks that the files next to it downloaded correctly. Open the actual file (.rar, .iso…)."));
                case ".srt": case ".ass": case ".ssa": case ".idx": case ".sup":
                    return new FileType(Kind.Info, L.T("Altyazı", "Subtitles"), L.T("Bu bir altyazı. Videoyla aynı klasörde ve aynı adla durursa oynatıcı kendiliğinden gösterir.", "This is a subtitle file. Keep it in the video's folder with the same name and your player will show it."));
            }
            return null;
        }

        static FileType Magic(string path, byte[] h, string ext)
        {
            if (Is(h, 0, "Rar!\x1a\x07")) return new FileType(Kind.Archive, L.T("RAR arşivi", "RAR archive"));
            if (Is(h, 0, "7z\xbc\xaf\x27\x1c")) return new FileType(Kind.Archive, L.T("7z arşivi", "7z archive"));
            if (Is(h, 0, "IsZ!")) return new FileType(Kind.Image, ImageName(".isz"));
            if (Is(h, 0, "MEDIA DESCRIPTOR")) return new FileType(Kind.Image, ImageName(".mds"));
            if (Is(h, 0, "vhdxfile")) return new FileType(Kind.HardDisk, L.T("Sanal hard disk", "Virtual hard disk"));
            if (Is(h, 0, "DAA\0")) return Known(".daa");
            if (Is(h, 0, "MComprHD") || Is(h, 0, "CISO")) return Known(".chd");
            if (Is(h, 0, "MSWIM\0")) return new FileType(Kind.Archive, ArchiveName(".wim"));
            if (Is(h, 0, "MSCF")) return ext == ".msu" ? null : new FileType(Kind.Archive, L.T("CAB arşivi", "CAB archive"));
            if (Is(h, 0, "\x1a\x45\xdf\xa3")) return new FileType(Kind.Media, L.T("Video", "Video"));
            if (Is(h, 7, "**ACE**")) return Known(".ace");
            if (Is(h, 0, "PK\x03\x04") || Is(h, 0, "PK\x07\x08"))
            {
                // zip tabanlı ama arşiv olmayanlar (belge, uygulama paketi) kendi türünde kalsın
                if (In(DocExt, ext) || In(ProgramExt, ext)) return null;
                return new FileType(Kind.Archive, L.T("ZIP arşivi", "ZIP archive"));
            }
            if (Is(h, 0, "MZ") && ext != ".bin" && ext != ".img") return new FileType(Kind.Program, L.T("Windows programı", "Windows program"));
            if (Is(h, 0, "\xd0\xcf\x11\xe0") && ext == ".msi") return new FileType(Kind.Program, L.T("Windows Installer paketi", "Windows Installer package"));
            if (Is(h, 0, "\xfd" + "7zXZ\0")) return new FileType(Kind.Archive, "XZ");
            if (Is(h, 0, "\x28\xb5\x2f\xfd")) return new FileType(Kind.Archive, "Zstandard");
            // uzantısı tanıdık olmayan dosya: disk kalıbı olabilir
            if (!In(ImageExt, ext) && !In(ArchiveExt, ext) && !IsVolumeExt(ext) && !In(VideoExt, ext) && !In(AudioExt, ext) && !In(DocExt, ext) && !In(ProgramExt, ext) && !In(HardDiskExt, ext))
            {
                var d = Head(path, 0x8006);
                if (d != null && d.Length >= 0x8006 && (Is(d, 0x8001, "CD001") || Is(d, 0x8001, "BEA01"))) return new FileType(Kind.Image, ImageName(".iso"));
            }
            return null;
        }

        static string ImageName(string ext)
        {
            switch (ext)
            {
                case ".iso": case ".udf": return L.T("ISO disk kalıbı", "ISO disc image");
                case ".cue": case ".bin": return L.T("BIN/CUE disk kalıbı", "BIN/CUE disc image");
                case ".mdf": case ".mds": return L.T("Alcohol disk kalıbı (MDF/MDS)", "Alcohol disc image (MDF/MDS)");
                case ".nrg": return L.T("Nero disk kalıbı (NRG)", "Nero disc image (NRG)");
                case ".ccd": case ".img": return L.T("CloneCD disk kalıbı (IMG/CCD)", "CloneCD disc image (IMG/CCD)");
                case ".isz": return L.T("Sıkıştırılmış ISO (ISZ)", "Compressed ISO (ISZ)");
                case ".cdi": return L.T("DiscJuggler disk kalıbı (CDI)", "DiscJuggler disc image (CDI)");
                default: return L.T("Disk kalıbı (", "Disc image (") + ext.Substring(1).ToUpperInvariant() + ")";
            }
        }

        static string ArchiveName(string ext)
        {
            if (ext == ".wim" || ext == ".esd" || ext == ".swm") return L.T("Windows kurulum kalıbı", "Windows setup image");
            if (ext == ".dmg") return L.T("Mac disk kalıbı (DMG)", "Mac disc image (DMG)");
            if (ext == ".vmdk" || ext == ".vdi" || ext.StartsWith(".qcow")) return L.T("Sanal makine diski", "Virtual machine disk");
            if (OldPart.IsMatch(ext)) return L.T("Çok parçalı RAR", "Multi-part RAR");
            if (NumPart.IsMatch(ext)) return L.T("Parçalara bölünmüş dosya", "Split file");
            return ext.Substring(1).ToUpperInvariant() + L.T(" arşivi", " archive");
        }

        // ------------------------------------------------------------------ Bayt okuma
        public static byte[] Head(string path, int n)
        {
            try
            {
                using (var f = OpenRead(path))
                {
                    var b = new byte[(int)Math.Min(n, f.Length)];
                    int got = 0, k;
                    while (got < b.Length && (k = f.Read(b, got, b.Length - got)) > 0) got += k;
                    return b;
                }
            }
            catch { return null; }
        }

        /// <summary>Torrent programı dosyayı paylaşırken de açılabilsin diye paylaşımlı okur.</summary>
        public static FileStream OpenRead(string path)
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        }

        public static bool Is(byte[] b, int at, string sig)
        {
            if (b == null || at < 0 || b.Length < at + sig.Length) return false;
            for (int i = 0; i < sig.Length; i++) if (b[at + i] != (byte)sig[i]) return false;
            return true;
        }

        static bool AllZero(byte[] b) { foreach (var x in b) if (x != 0) return false; return true; }

        // ISO'nun ilk 32 KB'ı doğal olarak boştur; gerçekten boş mu diye dosyanın beş yerine bakılır
        static bool LooksUnwritten(string path)
        {
            try
            {
                using (var f = OpenRead(path))
                {
                    var b = new byte[4096];
                    foreach (long at in new[] { 0x8000L, f.Length / 4, f.Length / 2, f.Length * 3 / 4, Math.Max(0, f.Length - 4096) })
                    {
                        if (at >= f.Length) continue;
                        f.Position = at;
                        int n = f.Read(b, 0, b.Length);
                        for (int i = 0; i < n; i++) if (b[i] != 0) return false;
                    }
                    return true;
                }
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ Ana dosyayı bulma
        static readonly Regex PartRar = new Regex(@"^(.*\.part)(\d+)(\.rar)$", RegexOptions.IgnoreCase);

        /// <summary>
        /// Kullanıcı setin hangi dosyasına tıklarsa tıklasın asıl açılacak dosya: .part3.rar → .part1.rar, .r05 → .rar,
        /// .002 → .001, .z01 → .zip, .sub → .ccd, .bin → .cue (varsa)…
        /// </summary>
        public static string MainFile(string path)
        {
            string dir = Path.GetDirectoryName(path) ?? "", name = Path.GetFileName(path), ext = Ext(path);
            string stem = Path.Combine(dir, Path.GetFileNameWithoutExtension(path));
            var m = PartRar.Match(name);
            if (m.Success)
            {
                for (int w = 1; w <= 5; w++)
                {
                    string p = Path.Combine(dir, m.Groups[1].Value + "1".PadLeft(w, '0') + m.Groups[3].Value);
                    if (File.Exists(p)) return p;
                }
                return path;
            }
            if (OldPart.IsMatch(ext) && File.Exists(stem + ".rar")) return stem + ".rar";
            if (ZipPart.IsMatch(ext) && File.Exists(stem + ".zip")) return stem + ".zip";
            if (NumPart.IsMatch(ext) && File.Exists(stem + ".001")) return stem + ".001";
            if (ext == ".sub" && File.Exists(stem + ".ccd")) return stem + ".ccd";
            if (ext == ".bin" || ext == ".img" || ext == ".mdf")
                foreach (var s in new[] { ".cue", ".ccd", ".mds" })
                    if (File.Exists(stem + s)) return stem + s;
            return path;
        }

        /// <summary>Çok parçalı setin eksik parçaları (aradaki boşluklar). Set değilse boş liste.</summary>
        public static List<string> MissingParts(string first)
        {
            var miss = new List<string>();
            string dir = Path.GetDirectoryName(Path.GetFullPath(first)), name = Path.GetFileName(first), ext = Ext(first);
            string stem = Path.GetFileNameWithoutExtension(first);
            try
            {
                var m = PartRar.Match(name);
                if (m.Success)
                {
                    int w = m.Groups[2].Value.Length;
                    var have = Numbers(dir, "^" + Regex.Escape(m.Groups[1].Value) + @"(\d+)\.rar$");
                    Gaps(have, 1, miss, delegate (int i) { return m.Groups[1].Value + i.ToString().PadLeft(w, '0') + m.Groups[3].Value; });
                }
                else if (ext == ".rar")
                {
                    var have = new List<int>();
                    foreach (var f in Directory.GetFiles(dir))
                    {
                        string e = Ext(f);
                        if (OldPart.IsMatch(e) && Path.GetFileNameWithoutExtension(f).Equals(stem, StringComparison.OrdinalIgnoreCase))
                            have.Add((e[1] - 'r') * 100 + int.Parse(e.Substring(2)));
                    }
                    Gaps(have, 0, miss, delegate (int i) { return stem + "." + (char)('r' + i / 100) + (i % 100).ToString("00"); });
                }
                else if (NumPart.IsMatch(ext))
                {
                    var have = Numbers(dir, "^" + Regex.Escape(stem) + @"\.(\d{3})$");
                    Gaps(have, 1, miss, delegate (int i) { return stem + "." + i.ToString("000"); });
                }
            }
            catch { }
            return miss;
        }

        static List<int> Numbers(string dir, string pattern)
        {
            var l = new List<int>();
            var rx = new Regex(pattern, RegexOptions.IgnoreCase);
            foreach (var f in Directory.GetFiles(dir))
            {
                var m = rx.Match(Path.GetFileName(f));
                if (m.Success) l.Add(int.Parse(m.Groups[1].Value));
            }
            return l;
        }

        static void Gaps(List<int> have, int from, List<string> miss, Func<int, string> name)
        {
            int max = -1;
            foreach (int i in have) max = Math.Max(max, i);
            for (int i = from; i < max && miss.Count < 50; i++) if (!have.Contains(i)) miss.Add(name(i));
        }

        /// <summary>Setin diskte duran bütün dosyaları (ara arşivleri silmek ve toplam boyut için).</summary>
        public static List<string> Parts(string first)
        {
            var l = new List<string>();
            string dir = Path.GetDirectoryName(Path.GetFullPath(first)), name = Path.GetFileName(first), ext = Ext(first), stem = Path.GetFileNameWithoutExtension(first);
            var m = PartRar.Match(name);
            Regex rx = null;
            if (m.Success) rx = new Regex("^" + Regex.Escape(m.Groups[1].Value) + @"\d+\.rar$", RegexOptions.IgnoreCase);
            else if (ext == ".rar") rx = new Regex("^" + Regex.Escape(stem) + @"\.(rar|[r-y]\d\d)$", RegexOptions.IgnoreCase);
            else if (ext == ".zip") rx = new Regex("^" + Regex.Escape(stem) + @"\.(zip|z\d\d)$", RegexOptions.IgnoreCase);
            else if (NumPart.IsMatch(ext)) rx = new Regex("^" + Regex.Escape(stem) + @"\.\d{3}$", RegexOptions.IgnoreCase);
            if (rx != null)
                foreach (var f in Directory.GetFiles(dir)) if (rx.IsMatch(Path.GetFileName(f))) l.Add(f);
            if (l.Count == 0) l.Add(first);
            return l;
        }

        /// <summary>Çıkarılacak klasörün adı: uzantılar ve parça numaraları atılmış ad.</summary>
        /// <summary>Disk etiketi okunur hâle getirilir: "OYUN_ADI" → "OYUN ADI"; 32 harfte kesilince sonda kalan " v" atılır.</summary>
        public static string CleanLabel(string label)
        {
            string s = Regex.Replace((label ?? "").Replace('_', ' '), @"\s+", " ").Trim();
            return s.Length > 25 ? Regex.Replace(s, @"\s[vV]$", "") : s;
        }

        public static string CleanName(string path)
        {
            string n = Path.GetFileName(path);
            for (int i = 0; i < 3; i++)
            {
                string e = Ext(n);
                bool known = In(ArchiveExt, e) || In(ImageExt, e) || IsVolumeExt(e) || Regex.IsMatch(e, @"^\.part\d+$");
                if (e == "" || !known || Path.GetFileNameWithoutExtension(n) == "") break;
                n = Path.GetFileNameWithoutExtension(n);
            }
            n = n.Trim().TrimEnd('.');
            return n == "" ? "Broken Opener" : n;
        }
    }
}
