using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

namespace BrokenOpener
{
    /// <summary>Bir klasörde ya da diskte bulunan çalıştırılabilir dosya: kurulum ya da programın kendisi.</summary>
    class SetupFile
    {
        public string Path;
        public int Score;
        public bool Install;         // false: kurulum değil, doğrudan çalışan program
        public string Tech = "";     // "Inno Setup", "MSI"…
        public string Warning = "";  // 16 bit, DOS…
        public string Signer;        // null: imzasız; "" : imza geçersiz
        public volatile bool ToCheck; // imzası var ama denetlenmedi: dosyanın tamamı okunur, 5 GB'lık kurulumda yarım dakika sürebilir
        public void Check() { if (!ToCheck) return; Signer = Signature.Of(Path); ToCheck = false; }
        public string Name { get { return System.IO.Path.GetFileName(Path); } }
    }

    /// <summary>Takılan diskin ya da çıkarılan klasörün içinde ne var?</summary>
    class Contents
    {
        public readonly List<SetupFile> Setups = new List<SetupFile>();
        public readonly List<string> Images = new List<string>(), Archives = new List<string>(), Videos = new List<string>(), Songs = new List<string>(), Notes = new List<string>();
        public int Files;
        public long Bytes, ArchiveBytes;
        public string Movie;          // DVD/Blu-ray film klasörünün kökü
        public string MainVideo;

        /// <summary>İçinde gerçek bir kurulum var mı (sadece çalışan program değil)?</summary>
        public bool HasInstaller { get { return Setups.Exists(delegate (SetupFile s) { return s.Install && s.Score >= 50; }); } }

        /// <summary>Tek başına açılan bir program dosyası.</summary>
        public static Contents OnlySetup(string path)
        {
            var c = new Contents();
            c.Judge(path, 0, Path.GetDirectoryName(path));
            if (c.Setups.Count == 0) c.Setups.Add(new SetupFile { Path = path, Score = 45 });
            Inspect(c.Setups[0]);
            return c;
        }

        const int MaxFiles = 60000, MaxDepth = 8;

        static readonly Regex SkipDir = new Regex(@"^(_?common ?redist|_redist|redist|redistributables?|directx|dxredist|vcredist|dotnet|\.net|support|prerequisites|prereq|__macosx|\$recycle\.bin|system volume information)$", RegexOptions.IgnoreCase);
        static readonly Regex SkipExe = new Regex(@"(^unins|uninst|vc_?redist|vcredist|dxsetup|dxwebsetup|dotnet|ndp\d|oalinst|physx|crashreport|crashhandler|crashpad|dowser|xnafx|windowsdesktop-runtime|directx|quicksfv|notification_helper|ueprereq|webview2)", RegexOptions.IgnoreCase);

        public static Contents Scan(string root)
        {
            var c = new Contents();
            var seen = new List<string[]>();     // yol, derinlik
            c.Walk(root, 0, seen);
            c.Autorun(root);
            foreach (var s in seen) c.Judge(s[0], int.Parse(s[1]), root);
            c.Setups.RemoveAll(delegate (SetupFile s) { return s.Score <= 0; });
            c.Setups.Sort(delegate (SetupFile a, SetupFile b) { return b.Score != a.Score ? b.Score.CompareTo(a.Score) : string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase); });
            if (c.Setups.Count > 15) c.Setups.RemoveRange(15, c.Setups.Count - 15);
            foreach (var s in c.Setups) Inspect(s);
            long best = -1;
            foreach (var v in c.Videos) { long n = Len(v); if (n > best) { best = n; c.MainVideo = v; } }
            c.Songs.Sort(StringComparer.OrdinalIgnoreCase);
            return c;
        }

        static long Len(string p) { try { return new FileInfo(p).Length; } catch { return 0; } }

        void Walk(string dir, int depth, List<string[]> exes)
        {
            if (Files > MaxFiles || depth > MaxDepth) return;
            FileSystemInfo[] list;
            try { list = new DirectoryInfo(dir).GetFileSystemInfos(); } catch { return; }
            var subs = new List<string>();
            foreach (var i in list)
            {
                var fi = i as FileInfo;
                if (fi == null)
                {
                    if ((i.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (i.Name.Equals("VIDEO_TS", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(i.FullName, "VIDEO_TS.IFO"))) Movie = dir;
                    if (i.Name.Equals("BDMV", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(i.FullName, "index.bdmv"))) Movie = dir;
                    subs.Add(i.FullName);
                    continue;
                }
                Files++;
                long len;
                try { len = fi.Length; } catch { continue; }
                Bytes += len;
                string e = Detect.Ext(fi.Name);
                if (Detect.In(Detect.ProgramExt, e)) { if (depth <= 3) exes.Add(new[] { fi.FullName, depth.ToString() }); }
                else if (Detect.In(Detect.ImageExt, e)) { if (len > 0 && LooksImage(fi.FullName, e, len)) Images.Add(fi.FullName); }
                else if (Detect.In(Detect.HardDiskExt, e)) Images.Add(fi.FullName);
                else if (Detect.In(Detect.ArchiveExt, e) || Detect.IsVolumeExt(e))
                {
                    ArchiveBytes += len;
                    if (Detect.MainFile(fi.FullName).Equals(fi.FullName, StringComparison.OrdinalIgnoreCase)) Archives.Add(fi.FullName);
                }
                else if (Detect.In(Detect.VideoExt, e)) { if (!fi.Name.StartsWith("sample", StringComparison.OrdinalIgnoreCase)) Videos.Add(fi.FullName); }
                else if (Detect.In(Detect.AudioExt, e)) Songs.Add(fi.FullName);
                else if (depth <= 1 && (e == ".nfo" || e == ".txt" || e == ".diz" || e == ".pdf") && (e == ".nfo" || Regex.IsMatch(fi.Name, "read|oku|install|kur|note|not|serial|key|parola|pass", RegexOptions.IgnoreCase))) Notes.Add(fi.FullName);
            }
            foreach (var s in subs) if (depth == 0 || !SkipDir.IsMatch(Path.GetFileName(s))) Walk(s, depth + 1, exes);
        }

        // .bin/.img her yerde olabilir (oyun verisi, aygıt yazılımı): gerçekten disk kalıbı mı diye içine bakılır.
        // Setin yardımcı dosyaları (CUE varken BIN gibi) sayılmaz.
        static bool LooksImage(string path, string ext, long len)
        {
            if (!Detect.MainFile(path).Equals(path, StringComparison.OrdinalIgnoreCase)) return false;
            if (ext == ".cue" || ext == ".ccd" || ext == ".mds") return true;
            if (ext == ".bin" || ext == ".img" || ext == ".gi" || ext == ".pdi" || ext == ".mdf" || ext == ".toast") return len > 300000 && DiscImage.Probe(path).HasData;
            return len > 32768;
        }

        string autorun;

        void Autorun(string root)
        {
            string inf = Path.Combine(root, "autorun.inf");
            if (!File.Exists(inf)) return;
            try
            {
                foreach (var raw in File.ReadAllLines(inf, Encoding.Default))
                {
                    var m = Regex.Match(raw.Trim(), @"^(open|shellexecute)\s*=\s*(.+)$", RegexOptions.IgnoreCase);
                    if (!m.Success) continue;
                    string cmd = m.Groups[2].Value.Trim();
                    cmd = cmd.StartsWith("\"") && cmd.IndexOf('"', 1) > 0 ? cmd.Substring(1, cmd.IndexOf('"', 1) - 1) : Regex.Replace(cmd, @"^(.*?\.(exe|msi))\b.*$", "$1", RegexOptions.IgnoreCase);
                    string full = Path.GetFullPath(Path.Combine(root, cmd.TrimStart('\\', '/', '.')));
                    if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(full)) { autorun = full; return; }
                }
            }
            catch { }
        }

        // Hangisi asıl kurulum? Ada, yere ve autorun.inf'e göre puanlanır.
        void Judge(string path, int depth, string root)
        {
            string name = Path.GetFileNameWithoutExtension(path).ToLowerInvariant(), ext = Detect.Ext(path);
            if (SkipExe.IsMatch(name)) return;
            foreach (var part in (Path.GetDirectoryName(path) ?? "").Substring(Math.Min(root.TrimEnd('\\').Length, (Path.GetDirectoryName(path) ?? "").Length)).Split('\\'))
                if (part != "" && SkipDir.IsMatch(part)) return;
            var s = new SetupFile();
            s.Path = path;
            bool named = Regex.IsMatch(name, @"(^|[^a-z])(setup|install|installer|kur|kurulum)([^a-z]|$)") || Regex.IsMatch(name, "(setup|installer|kurulum)$") || name.StartsWith("setup") || name.StartsWith("install");
            if (path.Equals(autorun, StringComparison.OrdinalIgnoreCase)) { s.Score = 100; s.Install = true; }
            else if (name == "setup") { s.Score = 95; s.Install = true; }
            else if (name == "install" || name == "installer" || name == "kurulum") { s.Score = 90; s.Install = true; }
            else if (named) { s.Score = 80; s.Install = true; }
            else if (ext == ".msi" || ext.StartsWith(".msix") || ext.StartsWith(".appx")) { s.Score = 75; s.Install = true; }
            else if (name == "autorun" || name == "start" || name == "launcher" || name == "menu") s.Score = 60;
            else if (ext == ".msp" || ext == ".msu") { s.Score = 30; s.Install = true; }
            else s.Score = 45;
            if (Regex.IsMatch(name, "(x86|32bit|win32|ia32)$") && Environment.Is64BitOperatingSystem) s.Score -= 3;
            if (Regex.IsMatch(name, "arm64|aarch64")) s.Score -= 25;
            s.Score -= depth * 12;
            Setups.Add(s);
        }

        // ------------------------------------------------------------------ Kurulum türü
        static void Inspect(SetupFile s)
        {
            string e = Detect.Ext(s.Path);
            if (e == ".msi") { s.Tech = "Windows Installer (MSI)"; s.ToCheck = true; return; }
            if (e == ".msp") { s.Tech = L.T("Windows Installer yaması", "Windows Installer patch"); return; }
            if (e == ".msu") { s.Tech = L.T("Windows güncellemesi", "Windows update"); return; }
            if (e.StartsWith(".msix") || e.StartsWith(".appx")) { s.Tech = "MSIX"; s.Install = true; s.ToCheck = true; return; }
            bool signed;
            byte[] b = ReadStub(s.Path, out signed, s);
            if (b == null) return;
            string tech = null;
            if (Find(b, "JR.Inno.Setup") || Find(b, "Inno Setup Setup Data")) tech = "Inno Setup";
            else if (Find(b, "Nullsoft.NSIS") || Find(b, "NullsoftInst")) tech = "NSIS";
            else if (Find(b, ".wixburn")) tech = "WiX";
            else if (Find(b, "InstallShield")) tech = "InstallShield";
            else if (Find(b, "Advanced Installer") || Find(b, "Caphyon")) tech = "Advanced Installer";
            else if (Find(b, "Qt Installer Framework")) tech = "Qt Installer";
            else if (Find(b, "BitRock") || Find(b, "InstallBuilder")) tech = "InstallBuilder";
            else if (Find(b, "Squirrel")) tech = "Squirrel";
            else if (Find(b, "Setup Factory")) tech = "Setup Factory";
            else if (Find(b, "InstallAware")) tech = "InstallAware";
            else if (Find(b, "Wise Installation") || Find(b, "WiseMain")) tech = "Wise";
            else if (Find(b, "GkWare SFX") || Find(b, "7-Zip SFX") || Find(b, "7zS.sfx") || Find(b, "7zS2.sfx")) { s.Tech = L.T("kendi açılan 7z", "self-extracting 7z"); }
            else if (Find(b, "WINRAR.SFX") || Find(b, "WinRAR SFX")) { s.Tech = L.T("kendi açılan RAR", "self-extracting RAR"); }
            if (tech != null) { s.Tech = tech; s.Install = true; if (s.Score < 70 && s.Score > 0) s.Score += 20; }
            s.ToCheck = signed;
        }

        // exe'nin asıl program kısmını okur (arkasına eklenmiş kurulum verisinin sadece başı). 16 bit ve DOS programlarını da ayırır.
        static byte[] ReadStub(string path, out bool signed, SetupFile s)
        {
            long overlay = 0;
            signed = false;
            try
            {
                using (var f = Detect.OpenRead(path))
                {
                    var h = new byte[4096];
                    int n = f.Read(h, 0, h.Length);
                    if (n < 64 || h[0] != 'M' || h[1] != 'Z') return null;
                    int pe = BitConverter.ToInt32(h, 60);
                    string sig = pe > 0 && pe + 2 <= n ? Encoding.ASCII.GetString(h, pe, 2) : "";
                    if (sig == "NE")
                    {
                        s.Tech = L.T("16 bit kurulum", "16-bit setup");
                        s.Warning = L.T("Bu 1990'lardan kalma 16 bitlik bir program; 64 bit Windows bunları çalıştıramaz. Klasördeki 32 bitlik bir setup'ı dene ya da otvdm (winevdm) kullan.",
                                        "This is a 16-bit program from the 1990s; 64-bit Windows can't run those. Try a 32-bit setup in the folder, or use otvdm (winevdm).");
                        return null;
                    }
                    if (sig != "PE" && pe + 2 <= n)
                    {
                        if (sig == "LE" || sig == "LX") return null;
                        s.Tech = L.T("DOS programı", "DOS program");
                        s.Warning = L.T("Bu bir DOS programı; Windows doğrudan çalıştıramaz. DOSBox ile açılır.", "This is a DOS program; Windows can't run it directly. Use DOSBox.");
                        return null;
                    }
                    if (sig == "PE" && pe + 24 < n)
                    {
                        // başlıkta imza yeri boşsa imzayı aramak için bütün dosyayı okumaya gerek yok
                        int dir = pe + 24 + (BitConverter.ToUInt16(h, pe + 24) == 0x20B ? 112 : 96) + 32;
                        signed = dir + 8 <= n && BitConverter.ToUInt32(h, dir + 4) > 0;
                        int sections = BitConverter.ToUInt16(h, pe + 6), opt = BitConverter.ToUInt16(h, pe + 20), t = pe + 24 + opt;
                        for (int i = 0; i < sections && t + i * 40 + 40 <= n; i++)
                            overlay = Math.Max(overlay, (long)BitConverter.ToUInt32(h, t + i * 40 + 16) + BitConverter.ToUInt32(h, t + i * 40 + 20));
                    }
                    long want = Math.Min(f.Length, Math.Min((overlay > 0 ? overlay : f.Length) + 8192, 12 << 20));
                    var b = new byte[want];
                    f.Position = 0;
                    int got = 0, k;
                    while (got < b.Length && (k = f.Read(b, got, b.Length - got)) > 0) got += k;
                    return b;
                }
            }
            catch { return null; }
        }

        // Metni hem tek baytlık hem UTF-16 olarak arar
        static bool Find(byte[] b, string s)
        {
            byte first = (byte)s[0];
            int i = -1;
            while ((i = Array.IndexOf(b, first, i + 1)) >= 0)
            {
                int k = 1;
                while (k < s.Length && i + k < b.Length && b[i + k] == s[k]) k++;
                if (k == s.Length) return true;
                k = 1;
                while (k < s.Length && i + k * 2 < b.Length && b[i + k * 2] == s[k] && b[i + k * 2 - 1] == 0) k++;
                if (k == s.Length) return true;
            }
            return false;
        }
    }

    /// <summary>Dosyanın dijital imzası: geçerliyse imzalayanın adı.</summary>
    static class Signature
    {
        [StructLayout(LayoutKind.Sequential)]
        struct FileInfoW { public int cb; [MarshalAs(UnmanagedType.LPWStr)] public string path; public IntPtr file; public IntPtr subject; }
        [StructLayout(LayoutKind.Sequential)]
        struct TrustData
        {
            public int cb; public IntPtr policy, sip; public int ui, revocation, union; public IntPtr file;
            public int state; public IntPtr stateData, url; public int provFlags, uiContext; public IntPtr sigSettings;
        }
        [DllImport("wintrust.dll")] static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref TrustData data);

        /// <summary>İmzalayanın adı; imzasızsa null; imza bozuk ya da güvenilmiyorsa "".</summary>
        public static string Of(string path)
        {
            string name;
            try
            {
                using (var c = new X509Certificate2(X509Certificate.CreateFromSignedFile(path))) name = c.GetNameInfo(X509NameType.SimpleName, false);
            }
            catch { return null; }
            var fi = new FileInfoW();
            fi.cb = Marshal.SizeOf(typeof(FileInfoW));
            fi.path = path;
            IntPtr p = Marshal.AllocHGlobal(fi.cb);
            try
            {
                Marshal.StructureToPtr(fi, p, false);
                var d = new TrustData();
                d.cb = Marshal.SizeOf(typeof(TrustData));
                d.ui = 2;                 // pencere gösterme
                d.union = 1;              // dosya
                d.file = p;
                d.provFlags = 0x1000;     // internete çıkma, önbellekteki bilgiyle karar ver
                var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
                return WinVerifyTrust(new IntPtr(-1), ref action, ref d) == 0 ? name : "";
            }
            finally { Marshal.DestroyStructure(p, typeof(FileInfoW)); Marshal.FreeHGlobal(p); }
        }
    }

    /// <summary>Windows Defender ile tek dosyayı ya da klasörü tarar (sadece haber verir, kendisi silmez).</summary>
    static class Defender
    {
        public enum Answer { Clean, Threat, Unknown }

        static string Exe { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Windows Defender\MpCmdRun.exe"); } }
        public static bool Available { get { return File.Exists(Exe); } }

        public static Answer Scan(string path, Func<bool> cancelled, out string detail)
        {
            detail = "";
            if (!Available) return Answer.Unknown;
            try
            {
                var psi = new ProcessStartInfo(Exe, "-Scan -ScanType 3 -DisableRemediation -File \"" + path.TrimEnd('\\') + (path.EndsWith(":\\") ? "\\." : "") + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                using (var p = Process.Start(psi))
                {
                    var read = p.StandardOutput.ReadToEndAsync();
                    while (!p.WaitForExit(150))
                        if (cancelled != null && cancelled()) { try { p.Kill(); } catch { } return Answer.Unknown; }
                    string o = read.Result;
                    var m = Regex.Match(o, @"Threat\s*:\s*(.+)");
                    if (m.Success) detail = m.Groups[1].Value.Trim();
                    if (p.ExitCode == 0) return Answer.Clean;
                    if (p.ExitCode == 2 && (m.Success || Regex.IsMatch(o, @"found\s+[1-9]\d*\s+threat", RegexOptions.IgnoreCase))) return Answer.Threat;
                    return Answer.Unknown;
                }
            }
            catch (Win32Exception) { return Answer.Unknown; }
            catch (InvalidOperationException) { return Answer.Unknown; }
        }
    }
}
