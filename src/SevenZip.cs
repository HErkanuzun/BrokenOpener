using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace BrokenOpener
{
    class Entry
    {
        public string Path = "";
        public long Size;
        public bool Dir, Encrypted;
        public DateTime Time;
    }

    enum Fail { None, Password, MissingVolume, Truncated, Damaged, NotArchive, DiskFull, Unsupported, Cancelled, Denied, Other }

    class ZipResult
    {
        public Fail Fail;
        public string Detail = "";
        public string MissingName;                  // eksik parçanın adı
        public string Type = "";
        public readonly List<Entry> Entries = new List<Entry>();
        public bool Encrypted;                      // içinde şifreli dosya var

        public long Total { get { long s = 0; foreach (var e in Entries) s += e.Size; return s; } }
        public int Files { get { int n = 0; foreach (var e in Entries) if (!e.Dir) n++; return n; } }
    }

    /// <summary>
    /// Arşiv motoru: programla gelen resmî 7-Zip (7zip\7z.exe, 7z.dll). RAR, 7z, ZIP, TAR, CAB, WIM, DMG… hepsini o çözer;
    /// burada sadece çalıştırılır, çıktısı okunur ve hataları anlaşılır hâle getirilir.
    /// </summary>
    static class SevenZip
    {
        public static string Exe
        {
            get { return System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "7zip", "7z.exe"); }
        }

        public static bool Ready { get { return File.Exists(Exe) && File.Exists(System.IO.Path.ChangeExtension(Exe, ".dll")); } }

        static string Q(string s) { return "\"" + s.TrimEnd('\\') + "\""; }

        // Parola komut satırına yazılmaz (başka programlar görebilirdi), 7z'nin girişine verilir. Parola yoksa "-p": hiç sormasın.
        static string Pw(string p) { return string.IsNullOrEmpty(p) ? "-p" : ""; }

        // "oyun.iso.001": içindeki ISO'nun dosyaları değil, birleşmiş ISO'nun kendisi istenir
        static string TypeArg(string file)
        {
            return Detect.Ext(file) == ".001" && Detect.In(Detect.ImageExt, Detect.Ext(System.IO.Path.GetFileNameWithoutExtension(file))) ? " -tsplit" : "";
        }

        // ------------------------------------------------------------------ İçindekiler
        public static ZipResult List(string file, string password, Func<bool> cancelled)
        {
            var r = new ZipResult();
            var lines = new List<string>();
            string err;
            int code = Run("l -slt -sccUTF-8 -bsp0 " + Pw(password) + TypeArg(file) + " -- " + Q(file), password, delegate (string s) { lines.Add(s); }, null, cancelled, out err);
            Entry cur = null;
            bool body = false;
            foreach (var line in lines)
            {
                if (line.StartsWith("----------")) { body = true; continue; }
                int eq = line.IndexOf(" = ");
                string key = eq > 0 ? line.Substring(0, eq) : line.EndsWith(" =") ? line.Substring(0, line.Length - 2) : "", val = eq > 0 ? line.Substring(eq + 3) : "";
                if (!body) { if (key == "Type") r.Type = val; continue; }
                if (key == "Path") { cur = new Entry(); cur.Path = val; r.Entries.Add(cur); continue; }
                if (cur == null) continue;
                switch (key)
                {
                    case "Size": long n; if (long.TryParse(val, out n)) cur.Size = n; break;
                    case "Folder": if (val == "+") cur.Dir = true; break;
                    case "Attributes": if (val.StartsWith("D")) cur.Dir = true; break;
                    case "Encrypted": if (val == "+") { cur.Encrypted = true; r.Encrypted = true; } break;
                    case "Modified": DateTime d; if (val.Length >= 19 && DateTime.TryParse(val.Substring(0, 19), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out d)) cur.Time = d; break;
                }
            }
            // gz/bz2 gibi tek dosyalık biçimlerde ad boş gelebilir
            foreach (var e in r.Entries) if (e.Path == "") e.Path = System.IO.Path.GetFileNameWithoutExtension(file);
            Classify(r, code, string.Join("\n", lines.ToArray()) + "\n" + err);
            return r;
        }

        /// <summary>Parolayı en küçük şifreli dosyada dener (bütün arşivi çözmeden).</summary>
        public static bool TestPassword(string file, ZipResult list, string password, Func<bool> cancelled)
        {
            Entry small = null;
            foreach (var e in list.Entries) if (e.Encrypted && !e.Dir && e.Size > 0 && (small == null || e.Size < small.Size)) small = e;
            if (small == null) return true;
            string lf = WriteList(new[] { small.Path }), err;
            try
            {
                var sb = new StringBuilder();
                int code = Run("t -sccUTF-8 -scsUTF-8 -spd -bsp0 " + Pw(password) + " -i@" + Q(lf) + " -- " + Q(file), password, delegate (string s) { sb.AppendLine(s); }, null, cancelled, out err);
                return code == 0;
            }
            finally { TryDelete(lf); }
        }

        /// <summary>dest'e çıkarır. only: sadece bu yollar (klasörse içindekilerle); null: hepsi. flat: klasör yapısı olmadan.</summary>
        public static ZipResult Extract(string file, string dest, string password, IList<string> only, bool flat, Action<double, string> progress, Func<bool> cancelled)
        {
            var r = new ZipResult();
            string lf = only == null ? null : WriteList(only), err;
            try
            {
                var log = new StringBuilder();
                // -snz: internetten inmiş damgası çıkan dosyalara da geçsin (SmartScreen uyarısı kaybolmasın)
                string args = (flat ? "e" : "x") + " -y -sccUTF-8 -scsUTF-8 -spd -snz -bso0 -bse1 -bsp1 " + Pw(password) + TypeArg(file) + " -o" + Q(dest) +
                              (lf == null ? "" : " -i@" + Q(lf)) + " -- " + Q(file);
                int code = Run(args, password, delegate (string s) { if (log.Length < 200000) log.AppendLine(s); }, progress, cancelled, out err);
                Classify(r, code, log + "\n" + err);
                return r;
            }
            finally { if (lf != null) TryDelete(lf); }
        }

        static string WriteList(IEnumerable<string> paths)
        {
            string p = System.IO.Path.GetTempFileName();
            File.WriteAllLines(p, paths, new UTF8Encoding(false));
            return p;
        }

        static void TryDelete(string p) { try { File.Delete(p); } catch { } }

        static void Classify(ZipResult r, int code, string text)
        {
            r.Detail = FirstError(text);
            if (code == -1) { r.Fail = Fail.Cancelled; return; }
            if (code == 0) return;
            var m = Regex.Match(text, @"Missing volume\s*:?\s*(.+)", RegexOptions.IgnoreCase);
            if (m.Success) { r.Fail = Fail.MissingVolume; r.MissingName = System.IO.Path.GetFileName(m.Groups[1].Value.Trim()); }
            else if (Has(text, "Wrong password") || Has(text, "encrypted archive")) r.Fail = Fail.Password;
            else if (Has(text, "not enough space") || Has(text, "yeterli yer yok") || Has(text, "yeterli alan yok")) r.Fail = Fail.DiskFull;
            else if (Has(text, "Cannot open the file as") || Has(text, "Can not open the file as") || Has(text, "Cannot open file as archive") || Has(text, "Is not archive")) r.Fail = Fail.NotArchive;
            else if (Has(text, "Unexpected end")) r.Fail = Fail.Truncated;
            else if (Has(text, "Unsupported Method") || Has(text, "Unsupported feature")) r.Fail = Fail.Unsupported;
            else if (Has(text, "CRC Failed") || Has(text, "Data Error") || Has(text, "Headers Error") || Has(text, "Checksum error")) r.Fail = Fail.Damaged;
            else if (Has(text, "Access is denied") || Has(text, "Erişim engellendi")) r.Fail = Fail.Denied;
            else if (code == 1) r.Fail = Fail.None;      // uyarı: dosyalar çıktı
            else r.Fail = Fail.Other;
        }

        static bool Has(string s, string w) { return s.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0; }

        static string FirstError(string text)
        {
            foreach (var l in text.Split('\n'))
            {
                string s = l.Trim();
                if (s.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase) && s.Length > 7) return s.Length > 300 ? s.Substring(0, 300) : s;
            }
            return "";
        }

        static readonly Regex Percent = new Regex(@"^\s*(\d{1,3})%\s*(?:\d+\s*)?(?:-\s*(.*))?$");

        // 7z.exe'yi gizli çalıştırır. İlerleme satırları \r ya da geri silme karakterleriyle ayrılır.
        // Dönüş: 7z'nin çıkış kodu; -1: kullanıcı vazgeçti
        static int Run(string args, string password, Action<string> line, Action<double, string> progress, Func<bool> cancelled, out string error)
        {
            var psi = new ProcessStartInfo(Exe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = psi.RedirectStandardError = psi.RedirectStandardInput = true;
            psi.StandardOutputEncoding = psi.StandardErrorEncoding = new UTF8Encoding(false);
            psi.WorkingDirectory = System.IO.Path.GetDirectoryName(Exe);
            var err = new StringBuilder();
            bool stopped = false;
            using (var p = Process.Start(psi))
            {
                Leash.Tie(p);
                try
                {
                    if (!string.IsNullOrEmpty(password))
                    {
                        var b = new UTF8Encoding(false).GetBytes(password + "\r\n");
                        p.StandardInput.BaseStream.Write(b, 0, b.Length);
                        p.StandardInput.BaseStream.Flush();
                    }
                    p.StandardInput.Close();      // başka soru sorarsa beklemesin
                }
                catch (IOException) { }
                p.ErrorDataReceived += delegate (object s, DataReceivedEventArgs e) { if (e.Data != null && err.Length < 100000) lock (err) err.AppendLine(e.Data); };
                p.BeginErrorReadLine();
                try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                var reader = new Thread(delegate ()
                {
                    var sb = new StringBuilder();
                    var buf = new char[4096];
                    int n;
                    try
                    {
                        while ((n = p.StandardOutput.Read(buf, 0, buf.Length)) > 0)
                            for (int i = 0; i < n; i++)
                            {
                                char c = buf[i];
                                if (c != '\n' && c != '\r' && c != '\b') { sb.Append(c); continue; }
                                if (sb.Length == 0) { if (c == '\n' && progress == null) line(""); continue; }
                                Emit(sb.ToString(), line, progress);
                                sb.Length = 0;
                            }
                        if (sb.Length > 0) Emit(sb.ToString(), line, progress);
                    }
                    catch (IOException) { }
                });
                reader.IsBackground = true;
                reader.Start();
                while (!p.WaitForExit(100))
                    if (!stopped && cancelled != null && cancelled())
                    {
                        stopped = true;
                        try { p.Kill(); } catch { }
                    }
                p.WaitForExit();
                reader.Join(5000);
                lock (err) error = err.ToString();
                return stopped ? -1 : p.ExitCode;
            }
        }

        static void Emit(string s, Action<string> line, Action<double, string> progress)
        {
            if (progress != null)
            {
                var m = Percent.Match(s);
                if (m.Success) { progress(Math.Min(1, int.Parse(m.Groups[1].Value) / 100.0), m.Groups[2].Value.Trim()); return; }
                if (s.Trim() == "") return;
            }
            line(s);
        }
    }

    /// <summary>
    /// Arka planda çalışan 7z'yi bu programa bağlar: program çökerse ya da zorla kapatılırsa Windows 7z'yi de sonlandırır.
    /// Yoksa 7z tek başına çıkarmaya devam eder, yarım klasör silinemez.
    /// </summary>
    static class Leash
    {
        [StructLayout(LayoutKind.Sequential)]
        struct LIMITS
        {
            public long ProcessTime, JobTime; public uint Flags; public UIntPtr MinSet, MaxSet; public uint ActiveProcesses; public UIntPtr Affinity; public uint Priority, Scheduling;
            public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
            public UIntPtr ProcessMemory, JobMemory, PeakProcess, PeakJob;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr sa, string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int cls, ref LIMITS l, int size);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        // Tutamaç bilerek hiç kapatılmaz: Windows onu program bitince kapatır, bağ da o an işler
        static readonly IntPtr job = Make();

        static IntPtr Make()
        {
            IntPtr h = CreateJobObject(IntPtr.Zero, null);
            var l = new LIMITS { Flags = 0x2000 };      // KILL_ON_JOB_CLOSE
            if (h != IntPtr.Zero) SetInformationJobObject(h, 9, ref l, Marshal.SizeOf(typeof(LIMITS)));
            return h;
        }

        public static void Tie(Process p) { try { if (job != IntPtr.Zero) AssignProcessToJobObject(job, p.Handle); } catch (InvalidOperationException) { } }
    }

    /// <summary>Girilen arşiv parolaları: yalnızca bu Windows hesabının açabileceği şekilde (DPAPI) saklanır, sonraki arşivlerde kendiliğinden denenir.</summary>
    static class Vault
    {
        static readonly object gate = new object();
        static string FilePath { get { return System.IO.Path.Combine(Settings.Folder, "passwords.dat"); } }

        public static List<string> All()
        {
            lock (gate)
            {
                var l = new List<string>();
                try
                {
                    if (!File.Exists(FilePath)) return l;
                    var b = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), null, DataProtectionScope.CurrentUser);
                    foreach (var s in Encoding.UTF8.GetString(b).Split('\n')) if (s != "") l.Add(s);
                }
                catch { }
                return l;
            }
        }

        public static void Add(string pw)
        {
            if (string.IsNullOrEmpty(pw) || pw.IndexOf('\n') >= 0) return;
            lock (gate)
            {
                var l = All();
                l.Remove(pw);
                l.Insert(0, pw);
                if (l.Count > 20) l.RemoveRange(20, l.Count - 20);
                try
                {
                    Directory.CreateDirectory(Settings.Folder);
                    File.WriteAllBytes(FilePath, ProtectedData.Protect(Encoding.UTF8.GetBytes(string.Join("\n", l.ToArray())), null, DataProtectionScope.CurrentUser));
                }
                catch { }
            }
        }

        public static void Clear() { lock (gate) { try { File.Delete(FilePath); } catch { } } }
    }
}
