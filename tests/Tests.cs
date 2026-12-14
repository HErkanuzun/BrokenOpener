using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace BrokenOpener
{
    // Testlerde ana pencere yok: src/Plugin.cs yerine yalnızca exe yolu
    static class Plugin
    {
        public static string Exe { get { return System.Windows.Forms.Application.ExecutablePath; } }
        public static string Dir { get { return System.IO.Path.GetDirectoryName(Exe); } }
    }

    /// <summary>
    /// Motor testleri (arayüzsüz). Kullanım: Tests.exe [disk örnekleri klasörü] [arşiv örnekleri klasörü] [çalışma klasörü]
    /// Örnekler tests\make-samples.py ile üretilir. Diskleri gerçekten takar, içindeki dosyayı okuyup karşılaştırır, sonra çıkarır.
    /// </summary>
    class Tests : IAsk
    {
        int ok, bad;
        readonly Queue<string> passwords = new Queue<string>();
        int asked;
        bool again;

        public string Password(string file, bool wrong) { asked++; return passwords.Count == 0 ? null : passwords.Dequeue(); }
        public bool AgainOrUse(string folder) { return again; }
        public void Add(Item i) { }
        public void Changed() { }

        void Is(string what, bool good, string detail)
        {
            if (good) ok++; else bad++;
            Console.WriteLine((good ? "  ok   " : "  HATA ") + what + (detail == "" ? "" : "  [" + detail + "]"));
        }

        static string Hash(string p) { using (var s = SHA1.Create()) using (var f = File.OpenRead(p)) return BitConverter.ToString(s.ComputeHash(f)); }

        static string Describe(List<Item> l)
        {
            var s = new List<string>();
            foreach (var i in l) s.Add(i.Kind + " " + i.Title + " @" + i.Root + (i.C.Setups.Count > 0 ? " kur=" + i.C.Setups[0].Name + "/" + i.C.Setups[0].Tech : "") + (i.Audio != null ? " ses=" + i.Audio.Count : "") + (i.Note != "" ? " not=" + i.Note : ""));
            return string.Join(" | ", s.ToArray());
        }

        List<Item> Run(Opener o, string path) { return o.Run(new Job { Path = Detect.MainFile(path), Title = Path.GetFileName(path) }); }

        void Disc(Opener o, string path, string want, int audio)
        {
            var l = Run(o, path);
            bool good = l.Count == 1 && l[0].Kind == ItemKind.Disc;
            string d = Describe(l);
            if (good)
            {
                string f = Path.Combine(l[0].Root, "data\\blob.bin");
                good = File.Exists(f) && Hash(f) == want && File.Exists(Path.Combine(l[0].Root, "data\\Türkçe dosya adı.txt")) && l[0].C.HasInstaller && (l[0].Audio == null ? 0 : l[0].Audio.Count) == audio;
                int r = VDisk.Detach(l[0].Mount);
                if (r != 0) { good = false; d += " cikarma=" + r; }
                Cache.Delete(l[0].Temp);
                if (l[0].Temp != null && File.Exists(l[0].Temp)) { good = false; d += " gecici dosya kaldi"; }
            }
            Is(path.Substring(path.LastIndexOf('\\', path.LastIndexOf('\\') - 1) + 1), good, d);
        }

        void Trouble(Opener o, string path, string word)
        {
            var l = Run(o, path);
            Is(Path.GetFileName(path) + " → açıklama", l.Count == 1 && l[0].Kind == ItemKind.Problem && l[0].Note.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0, Describe(l));
        }

        void Folder(Opener o, string path, string dest, Func<Item, bool> check, string what)
        {
            var l = o.Run(new Job { Path = Detect.MainFile(path), Title = Path.GetFileName(path), Dest = dest });
            Is(what, l.Count >= 1 && check(l[0]), Describe(l));
            foreach (var i in l) if (i.Kind == ItemKind.Disc) { VDisk.Detach(i.Mount); Cache.Delete(i.Temp); }
            foreach (var t in Directory.GetDirectories(dest, "~bo*")) Is("geçici klasör kaldı", false, t);
        }

        [System.Runtime.InteropServices.DllImport("advapi32.dll")] static extern int RegOverridePredefKey(IntPtr key, IntPtr to);

        // Dosya türleri: bu sürecin "geçerli kullanıcı" kayıt defteri geçici bir dala yönlendirilir, gerçek ayarlara dokunulmaz
        void Associations()
        {
            const string temp = @"Software\BrokenOpenerTests";
            var hkcu = (IntPtr)unchecked((int)0x80000001);
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(temp, false);
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(temp))
            {
                if (RegOverridePredefKey(hkcu, k.Handle.DangerousGetHandle()) != 0) { Is("kayıt defteri yönlendirilemedi", false, ""); return; }
                try
                {
                    using (var r = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\.rar")) r.SetValue("", "WinRAR");
                    Func<string, string> of = delegate (string e) { using (var r = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + e)) return r == null ? null : r.GetValue("") as string; };
                    Is("dosya türleri: başta kapalı", !Assoc.IsOn(Assoc.Disc) && !Assoc.IsOn(Assoc.Archive), "");
                    Assoc.Turn(Assoc.Archive, true);
                    Is("dosya türleri: arşivler açıldı", Assoc.IsOn(Assoc.Archive) && !Assoc.IsOn(Assoc.Disc) && of(".rar") == Assoc.Archive, of(".rar"));
                    Assoc.Turn(Assoc.Archive, true);
                    Assoc.Turn(Assoc.Archive, false);
                    Is("dosya türleri: kapatınca WinRAR geri geldi", of(".rar") == "WinRAR" && of(".7z") == null, of(".rar") + " " + of(".7z"));
                    Assoc.Turn(Assoc.Disc, true);
                    Assoc.Turn(Assoc.Archive, true);
                    Assoc.RemoveAll();
                    var left = new List<string>(k.OpenSubKey(@"Software").GetSubKeyNames());
                    var ids = new List<string>();
                    foreach (var n in k.OpenSubKey(@"Software\Classes").GetSubKeyNames()) if (n.IndexOf("Broken", StringComparison.OrdinalIgnoreCase) >= 0) ids.Add(n);
                    Is("dosya türleri: kaldırınca iz kalmadı", of(".rar") == "WinRAR" && of(".iso") == null && !left.Contains("BrokenOpener") && ids.Count == 0, string.Join(",", left.ToArray()) + " " + string.Join(",", ids.ToArray()));
                }
                finally { RegOverridePredefKey(hkcu, IntPtr.Zero); }
            }
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(temp, false);
        }

        [STAThread]
        static int Main(string[] a)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            L.Set("tr");
            if (a[0] == "--inspect")        // elle denetim: kurulum türü, imza, süre
            {
                for (int i = 1; i < a.Length; i++)
                {
                    var w = System.Diagnostics.Stopwatch.StartNew();
                    var s = Contents.OnlySetup(a[i]).Setups[0];
                    s.Check();
                    Console.WriteLine("{0,-46} {1,-24} {2,-34} {3} ms", s.Name.Length > 45 ? s.Name.Substring(0, 45) : s.Name, s.Tech, s.Signer ?? "(imzasız)", w.ElapsedMilliseconds);
                }
                return 0;
            }
            if (a[0] == "--scan")
            {
                string d;
                var w = System.Diagnostics.Stopwatch.StartNew();
                Console.WriteLine(Defender.Scan(a[1], null, out d) + " " + d + " " + w.ElapsedMilliseconds + " ms");
                return 0;
            }
            var t = new Tests();
            t.Associations();
            t.All(Path.GetFullPath(a[0]), Path.GetFullPath(a[1]), Path.GetFullPath(a[2]));
            Console.WriteLine("\n" + t.ok + " tamam, " + t.bad + " hata");
            return t.bad;
        }

        void All(string img, string arc, string work)
        {
            var cfg = new Settings();
            var o = new Opener(this, cfg);
            string want = Hash(Path.Combine(arc, "Oyun\\data\\blob.bin"));

            Console.WriteLine("Disk kalıpları");
            foreach (var f in new[] { "binmode1\\Oyun.cue", "binmode1\\Oyun.bin", "binmode2\\Oyun.bin", "bin2336\\Oyun.bin", "cuerename\\Oyun.cue", "ccd\\Oyun.ccd", "ccd\\Oyun.sub", "mdfdvd\\Film.mdf", "isz\\Oyun.isz", "multisession\\CDExtra.bin", "mixednocue\\Karisik.bin" })
                Disc(o, Path.Combine(img, f), want, 0);
            Disc(o, Path.Combine(img, "mixed\\Karisik.cue"), want, 2);
            Disc(o, Path.Combine(img, "mdfcd\\Oyun.mdf"), want, 1);
            Disc(o, Path.Combine(img, "nrg\\Oyun.nrg"), want, 1);
            Disc(o, Path.Combine(arc, "Oyun.iso"), want, 0);

            Console.WriteLine("Başka program dosyayı açık tutarken (torrent paylaşımı)");
            string seed = Path.Combine(work, "seed.iso");
            File.Copy(Path.Combine(arc, "Oyun.iso"), seed, true);
            using (new FileStream(seed, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) Disc(o, seed, want, 0);

            Console.WriteLine("Müzik");
            Folder(o, Path.Combine(img, "audio\\Album.cue"), work, delegate (Item i)
            {
                if (i.Kind != ItemKind.Folder || i.C.Songs.Count != 2) return false;
                var b = File.ReadAllBytes(i.C.Songs[0]);
                // 440 Hz sinüs: ilk örnekler yumuşak artmalı (bayt sırası doğru çözülmüş)
                short s1 = BitConverter.ToInt16(b, 48), s2 = BitConverter.ToInt16(b, 52);
                return b.Length == 44 + 3 * 176400 && s1 > 400 && s1 < 700 && s2 > s1 && s2 < 1300;
            }, "ses CD'si → WAV (ters bayt sırası)");

            Console.WriteLine("Sorunlu dosyalar");
            Trouble(o, Path.Combine(img, "cuemissing\\Oyun.cue"), "bulunamadı");
            Trouble(o, Path.Combine(img, "yarim\\Oyun2.iso.!ut"), "bitmemiş");
            Trouble(o, Path.Combine(img, "yarim\\Bos.iso"), "boş");
            Trouble(o, Path.Combine(img, "yarim\\Sacma.bin"), "bulunamadı");
            var half = Run(o, Path.Combine(img, "yarim\\Oyun.iso"));
            Is("yarım ISO uyarısı", half.Count == 1 && half[0].Note.IndexOf("yarım", StringComparison.OrdinalIgnoreCase) >= 0, Describe(half));
            foreach (var i in half) if (i.Kind == ItemKind.Disc) VDisk.Detach(i.Mount);

            Console.WriteLine("Arşivler");
            Func<Item, bool> disc = delegate (Item i) { return i.Kind == ItemKind.Disc && i.C.HasInstaller && i.Extracted != null; };
            Func<Item, bool> dir = delegate (Item i) { return i.Kind == ItemKind.Folder && i.C.HasInstaller && Hash(Path.Combine(i.Root, "data\\blob.bin")) == want; };
            Folder(o, Path.Combine(arc, "Oyun.part1.rar"), Sub(work, "rar"), disc, "parçalı RAR → ISO → sürücü → setup");
            Folder(o, Path.Combine(arc, "Oyun.part3.rar"), Sub(work, "rar3"), delegate (Item i) { return disc(i); }, "3. parçaya tıklayınca da");
            Folder(o, Path.Combine(arc, "Bol.iso.001"), Sub(work, "001"), disc, "bölünmüş .001 → ISO → sürücü");
            Folder(o, Path.Combine(arc, "a.7z"), Sub(work, "7z"), dir, "7z");
            Folder(o, Path.Combine(arc, "a.zip"), Sub(work, "zip"), dir, "zip");
            Trouble(o, Path.Combine(arc, "eksik\\Oyun.part1.rar"), "Oyun.part2.rar");

            Console.WriteLine("Parolalar");
            foreach (var f in new[] { "sifreli-hp.rar", "sifreli-p.rar", "b.7z" })
            {
                asked = 0;
                passwords.Clear(); passwords.Enqueue("yanlış \"parola\\"); passwords.Enqueue("gizli");
                Vault.Clear();
                Folder(o, Path.Combine(arc, f), Sub(work, "pw-" + f), dir, f + " (önce yanlış, sonra doğru)");
                Is("iki kez soruldu", asked == 2, asked.ToString());
            }
            passwords.Clear(); passwords.Enqueue("şğİ \"a\\b\" ü");
            Folder(o, Path.Combine(arc, "ozel-parola.7z"), Sub(work, "pw-ozel"), dir, "Türkçe harfli ve tırnaklı parola");
            asked = 0; again = true;
            Folder(o, Path.Combine(arc, "sifreli-p.rar"), Sub(work, "pw2"), dir, "hatırlanan parola sormadan açar");
            Is("hiç sorulmadı", asked == 0, asked.ToString());
            Vault.Clear();
            var no = o.Run(new Job { Path = Path.Combine(arc, "b.7z"), Dest = work, Fresh = true });
            Is("parola penceresinde vazgeç", no.Count == 0, Describe(no));

            Console.WriteLine("Yer yoksa");
            Is("boyut yazımı", Fmt.Size(1536L << 20) == 1.5.ToString() + " GB", Fmt.Size(1536L << 20));
        }

        static string Sub(string work, string name) { string d = Path.Combine(work, name); Directory.CreateDirectory(d); return d; }
    }
}
