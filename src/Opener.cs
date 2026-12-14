using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace BrokenOpener
{
    enum ItemKind { Disc, Folder, File, Problem }

    /// <summary>Listedeki bir şey: takılı disk, çıkarılmış klasör, tek dosya ya da açılamayan dosyanın açıklaması.</summary>
    class Item
    {
        public ItemKind Kind;
        public string Title = "", Source = "", TypeName = "", Note = "";
        public string Root;                 // "F:\" ya da klasör
        public string Mount, Temp;          // takılan dosya; bizim dönüştürdüğümüz ISO ise çıkarınca silinir
        public string Extracted;            // arşivden bizim çıkardığımız klasör
        public bool HardDisk;
        public long Size;
        public Contents C = new Contents();
        public List<AudioTrack> Audio;      // diskteki müzik parçaları (sanal sürücüde çalmaz, WAV olarak çıkarılır)
        public DiscImage Disc;
        public long Stamp = DateTime.Now.Ticks;

        public string FixText;              // Problem: düzeltme düğmesi
        public Action Fix;
        public volatile string Busy;        // karttaki iş (tarama…)
    }

    class Job
    {
        public string Path, Dest, Title = "";
        public volatile string Step = "";
        public double Progress = -1;
        public volatile bool Cancel;
        public bool Fresh;                  // daha önce çıkarılmış olsa da yeniden çıkar
    }

    interface IAsk
    {
        /// <summary>null: vazgeçildi.</summary>
        string Password(string file, bool wrong);
        /// <summary>true: yeniden çıkar, false: var olan klasörü kullan.</summary>
        bool AgainOrUse(string folder);
        void Add(Item item);
        void Changed();
    }

    class Problem : Exception
    {
        public string FixText; public bool PickFolder, Retry;
        public Problem(string msg) : base(msg) { }
    }

    /// <summary>
    /// Açma zinciri. Dosyayı tanır, gerekiyorsa çıkarır ya da dönüştürür, diski takar, içindeki kurulumu bulur.
    /// RAR'ın içinden ISO, onun içinden kurulum çıkarsa hepsini sırayla kendisi yapar.
    /// </summary>
    class Opener
    {
        readonly IAsk ask;
        readonly Settings cfg;
        readonly Queue<Job> queue = new Queue<Job>();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        public volatile Job Current;

        public Opener(IAsk ask, Settings cfg)
        {
            this.ask = ask;
            this.cfg = cfg;
        }

        public void Start()
        {
            var t = new Thread(Loop);
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        public int Waiting { get { lock (queue) return queue.Count; } }

        public void Enqueue(Job j)
        {
            j.Title = Path.GetFileName(j.Path.TrimEnd('\\'));
            if (j.Title == "") j.Title = j.Path;
            string main = Directory.Exists(j.Path) ? j.Path : Detect.MainFile(j.Path);
            lock (queue)
            {
                // setin birkaç parçası birden seçildiyse bir kez açılır
                foreach (var q in queue) if (VDisk.Same(q.Path, main)) return;
                var c = Current;
                if (c != null && VDisk.Same(c.Path, main)) return;
                j.Path = main;
                queue.Enqueue(j);
            }
            wake.Set();
            ask.Changed();
        }

        public void CancelAll()
        {
            lock (queue) queue.Clear();
            var c = Current;
            if (c != null) c.Cancel = true;
        }

        void Loop()
        {
            while (true)
            {
                Job j = null;
                lock (queue) if (queue.Count > 0) { j = queue.Dequeue(); Current = j; }
                if (j == null) { wake.WaitOne(); continue; }
                ask.Changed();
                WinShell.KeepAwake(true);
                foreach (var it in Run(j)) ask.Add(it);
                WinShell.KeepAwake(false);
                Current = null;
                ask.Changed();
            }
        }

        // ------------------------------------------------------------------ Tek iş
        public List<Item> Run(Job j)
        {
            var res = new List<Item>();
            try { Open(j, res); }
            catch (OperationCanceledException) { }
            catch (Problem p) { res.Add(Trouble(j, p.Message, p)); }
            catch (UnauthorizedAccessException) { res.Add(Trouble(j, L.T("Bu klasöre yazma izni yok. Başka bir klasör seçebilirsin.", "No permission to write to this folder. You can pick another one."), new Problem("") { PickFolder = true })); }
            catch (IOException ex) { res.Add(Trouble(j, ex.Message, new Problem("") { Retry = true })); }
            catch (Exception ex) { res.Add(Trouble(j, L.T("Beklenmeyen hata: ", "Unexpected error: ") + ex.Message, null)); }
            return res;
        }

        Item Trouble(Job j, string msg, Problem p)
        {
            var it = new Item();
            it.Kind = ItemKind.Problem;
            it.Title = j.Title;
            it.Source = j.Path;
            it.Note = msg;
            if (p != null && p.PickFolder)
            {
                it.FixText = L.T("Başka klasöre çıkar…", "Extract elsewhere…");
                it.Fix = delegate
                {
                    string d = Dialogs.PickFolder(null, j.Dest ?? Path.GetDirectoryName(j.Path));
                    if (d != null) Enqueue(new Job { Path = j.Path, Dest = d, Fresh = true });
                };
            }
            else if (p != null && p.Retry)
            {
                it.FixText = p.FixText ?? L.T("Yeniden dene", "Try again");
                it.Fix = delegate { Enqueue(new Job { Path = j.Path, Dest = j.Dest, Fresh = j.Fresh }); };
            }
            return it;
        }

        void Open(Job j, List<Item> res)
        {
            string path = j.Path;
            if (Directory.Exists(path)) { OpenFolder(j, path, res); return; }
            if (!File.Exists(path)) throw new Problem(L.T("Dosya bulunamadı; taşınmış ya da silinmiş olabilir.", "The file wasn't found; it may have been moved or deleted."));
            Step(j, L.T("Dosyaya bakılıyor…", "Looking at the file…"), -1);
            var t = Detect.Look(path);
            switch (t.Kind)
            {
                case Kind.Incomplete: throw new Problem(t.Note) { Retry = true };
                case Kind.Info: throw new Problem(t.Name + ": " + t.Note);
                case Kind.Image: OpenImage(j, path, null, res); return;
                case Kind.HardDisk: OpenHardDisk(j, path, null, res); return;
                case Kind.Archive: OpenArchive(j, path, res); return;
                case Kind.Program:
                case Kind.Media:
                case Kind.Document: res.Add(Single(path, t)); return;
            }
            // Tanınmadı: 7-Zip belki tanır
            if (t.Note == "" && SevenZip.Ready)
            {
                var l = SevenZip.List(path, "", delegate { return j.Cancel; });
                if (l.Fail == Fail.None && l.Entries.Count > 0 || l.Fail == Fail.Password) { OpenArchive(j, path, res); return; }
            }
            throw new Problem(t.Note != "" ? t.Note : string.Format(L.T("Bu dosyanın ({0}) ne olduğunu çıkaramadım: ne disk kalıbı, ne arşiv, ne de kurulum. Bir programın kendi verisi olabilir.", "I couldn't tell what this file ({0}) is: not a disc image, an archive or a setup. It may be a program's own data."), t.Name));
        }

        static void Step(Job j, string s, double p) { j.Step = s; j.Progress = p; }

        static Item Single(string path, FileType t)
        {
            var it = new Item();
            it.Kind = ItemKind.File;
            it.Title = Path.GetFileName(path);
            it.Source = path;
            it.Root = Path.GetDirectoryName(path);
            it.TypeName = t.Name;
            it.Size = new FileInfo(path).Length;
            if (t.Kind == Kind.Program) it.C = Contents.OnlySetup(path);
            else if (t.Kind == Kind.Media) { if (Detect.In(Detect.AudioExt, Detect.Ext(path))) it.C.Songs.Add(path); else it.C.Videos.Add(it.C.MainVideo = path); }
            else it.C.Notes.Add(path);
            return it;
        }

        // ------------------------------------------------------------------ Klasör
        void OpenFolder(Job j, string dir, List<Item> res)
        {
            Step(j, L.T("Klasöre bakılıyor…", "Looking through the folder…"), -1);
            var c = Contents.Scan(dir);
            if (!c.HasInstaller)
            {
                if (c.Images.Count > 0) { foreach (var i in Few(c.Images)) OpenAny(j, i, null, res); return; }
                if (c.Archives.Count > 0 && c.Archives.Count <= 20 && c.MainVideo == null)
                {
                    foreach (var a in c.Archives) OpenArchive(j, a, res);
                    return;
                }
            }
            res.Add(FolderItem(dir, dir, c, L.T("Klasör", "Folder")));
        }

        static List<string> Few(List<string> l) { return l.Count > 6 ? l.GetRange(0, 6) : l; }

        void OpenAny(Job j, string img, string extracted, List<Item> res)
        {
            if (VDisk.IsHardDisk(img)) OpenHardDisk(j, img, extracted, res); else OpenImage(j, img, extracted, res);
        }

        static Item FolderItem(string dir, string source, Contents c, string type)
        {
            var it = new Item();
            it.Kind = ItemKind.Folder;
            it.Title = Path.GetFileName(dir.TrimEnd('\\'));
            it.Source = source;
            it.Root = dir;
            it.TypeName = type;
            it.Size = c.Bytes;
            it.C = c;
            return it;
        }

        // ------------------------------------------------------------------ Disk kalıbı
        void OpenImage(Job j, string path, string extracted, List<Item> res)
        {
            path = Detect.MainFile(path);
            string type = Detect.Look(path).Name;
            Step(j, L.T("Diske bakılıyor…", "Looking at the disc…"), -1);
            var d = DiscImage.Probe(path);

            if (!d.HasData)
            {
                if (d.Album != null)
                {
                    // CUE + FLAC/APE/WAV: disk değil, albüm
                    var al = Single(d.Album, new FileType(Kind.Media, L.T("Müzik albümü", "Music album")));
                    res.Add(al);
                    return;
                }
                if (d.Audio.Count > 0) { res.Add(ExtractAudio(j, d, path, extracted)); return; }
                if (d.Error != null) throw new Problem(d.Error) { Retry = true };
                // ISO 9660 / UDF değil: SD kart, HFS, FAT kalıbı olabilir → 7-Zip
                if (SevenZip.Ready)
                {
                    var l = SevenZip.List(path, "", delegate { return j.Cancel; });
                    if (l.Fail == Fail.None && l.Entries.Count > 0) { OpenArchive(j, path, res); return; }
                }
                throw new Problem(L.T("Bu dosyanın içinde bir disk bulunamadı. Uzantısı disk kalıbı gibi ama içi başka bir şey, ya da dosya bozuk / yarım inmiş. Torrent programında \"yeniden denetle\" (force recheck) yapmayı dene.",
                                      "No disc was found inside this file. It has a disc image extension but holds something else, or it's damaged or incomplete. Try a force recheck in your torrent app.")) { Retry = true };
            }

            string mount = d.DataFile ?? path, temp = null;
            var m = d.Plain ? VDisk.Find(mount) : null;
            if (m == null)
            {
                int r = -1;
                if (d.Plain)
                {
                    Step(j, L.T("Sanal sürücüye takılıyor…", "Mounting as a virtual drive…"), -1);
                    r = VDisk.Attach(mount);
                }
                if (r != 0)
                {
                    // Düz ISO değil, ya da torrent programı dosyayı kilitli tutuyor: kopyası hazırlanıp o takılır
                    temp = Cache.NewFile(path, d.IsoSize);
                    string s = d.Plain ? L.T("Dosya başka programda açık; kopyası hazırlanıyor…", "The file is in use by another program; preparing a copy…") : L.T("Disk düz ISO'ya çevriliyor…", "Converting the disc to a plain ISO…");
                    Step(j, s, 0);
                    try
                    {
                        d.Convert(temp, delegate (double p) { Step(j, s, p); }, delegate { return j.Cancel; });
                        Step(j, L.T("Sanal sürücüye takılıyor…", "Mounting as a virtual drive…"), -1);
                        r = VDisk.Attach(temp);
                    }
                    catch { Cache.Delete(temp); throw; }
                    if (r != 0)
                    {
                        Cache.Delete(temp);
                        throw new Problem(string.Format(L.T("Windows bu diski takamadı (hata {0}). Dosya bozuk ya da yarım inmiş olabilir; torrent programında \"yeniden denetle\" yapmayı dene.", "Windows couldn't mount this disc (error {0}). The file may be damaged or incomplete; try a force recheck in your torrent app."), r)) { Retry = true };
                    }
                    mount = temp;
                }
                m = VDisk.WaitFor(mount, 20000);
                if (m == null)
                {
                    VDisk.Detach(mount);
                    if (temp != null) Cache.Delete(temp);
                    throw new Problem(L.T("Disk takıldı ama Windows ona sürücü harfi vermedi. Boş sürücü harfi kalmamış olabilir; başka bir diski çıkarıp yeniden dene.", "The disc was mounted but Windows gave it no drive letter. There may be no free letters; eject another disc and try again.")) { Retry = true };
                }
            }
            Step(j, L.T("Kurulum aranıyor…", "Looking for the setup…"), -1);
            var it = DiscItem(m, path, temp, type);
            it.Extracted = extracted;
            it.Disc = d;
            if (d.Audio.Count > 0) it.Audio = d.Audio;
            if (d.Short) it.Note = string.Format(L.T("Dosya yarım görünüyor: disk {0} olmalı, inen {1}. Kurulum ortasında hata verebilir; indirmenin bittiğinden emin ol.", "The file looks incomplete: the disc should be {0} but only {1} is here. Setup may fail midway; make sure the download has finished."), Fmt.Size(d.Declared * 2048), Fmt.Size(d.Sectors * 2048));
            res.Add(it);
        }

        public static Item DiscItem(Mounted m, string source, string temp, string type)
        {
            var it = new Item();
            it.Kind = ItemKind.Disc;
            it.Title = Detect.CleanLabel(m.Label);
            if (it.Title == "") it.Title = Detect.CleanName(source);
            it.Source = source;
            it.TypeName = type;
            it.Root = m.Root;
            it.Mount = m.ImagePath;
            it.Temp = temp;
            it.Size = m.Size;
            it.HardDisk = !m.Optical;
            it.C = Contents.Scan(m.Root);
            return it;
        }

        Item ExtractAudio(Job j, DiscImage d, string source, string extracted)
        {
            string parent = extracted ?? DestFor(j, source);
            Room(j, parent, d.AudioSize);
            string dir = Unique(Path.Combine(parent, Detect.CleanName(source) + L.T(" - müzik", " - music")));
            string s = string.Format(L.T("{0} müzik parçası çıkarılıyor…", "Extracting {0} music tracks…"), d.Audio.Count);
            Step(j, s, 0);
            try { d.ExtractAudio(dir, delegate (double p) { Step(j, s, p); }, delegate { return j.Cancel; }); }
            catch { Scrap(dir); throw; }
            var it = FolderItem(dir, source, Contents.Scan(dir), L.T("Müzik CD'si", "Music CD"));
            it.Extracted = dir;
            return it;
        }

        /// <summary>Takılı karışık diskteki müzikleri WAV olarak çıkarır (karttaki menüden).</summary>
        public void EnqueueAudio(Item disc)
        {
            var j = new Job { Path = disc.Source, Title = disc.Title };
            var t = new Thread(delegate ()
            {
                var res = new List<Item>();
                disc.Busy = L.T("Müzikler çıkarılıyor…", "Extracting the music…");
                ask.Changed();
                try { res.Add(ExtractAudio(j, disc.Disc, disc.Source, null)); }
                catch (OperationCanceledException) { }
                catch (Exception ex) { res.Add(Trouble(j, ex.Message, ex as Problem)); }
                disc.Busy = null;
                foreach (var i in res) ask.Add(i);
                ask.Changed();
            });
            t.IsBackground = true;
            t.Start();
        }

        // ------------------------------------------------------------------ VHD / VHDX
        void OpenHardDisk(Job j, string path, string extracted, List<Item> res)
        {
            if (VDisk.Find(path) == null)
            {
                Step(j, L.T("Sanal hard disk takılıyor (Windows yönetici izni sorar)…", "Mounting the virtual hard disk (Windows will ask for permission)…"), -1);
                int r = VDisk.Elevated("--attach", path);
                if (r == VDisk.ErrCancelled) throw new Problem(L.T("Yönetici izni verilmedi. Windows, sanal hard diskleri (VHD/VHDX) yalnızca yönetici izniyle takıyor.", "Administrator rights weren't given. Windows only mounts virtual hard disks (VHD/VHDX) with administrator rights.")) { Retry = true };
                if (r != 0) throw new Problem(string.Format(L.T("Windows bu sanal diski takamadı (hata {0}).", "Windows couldn't mount this virtual disk (error {0})."), r)) { Retry = true };
            }
            VDisk.WaitFor(path, 15000);
            Thread.Sleep(500);      // birden çok bölüm varsa hepsi gelsin
            int n = 0;
            foreach (var m in VDisk.List())
                if (VDisk.Same(m.ImagePath, path))
                {
                    var it = DiscItem(m, path, null, L.T("Sanal hard disk (salt okunur)", "Virtual hard disk (read-only)"));
                    it.Extracted = extracted;
                    res.Add(it);
                    n++;
                }
            if (n == 0) throw new Problem(L.T("Sanal disk takıldı ama içinde Windows'un okuyabildiği bir bölüm yok.", "The virtual disk was mounted but has no partition Windows can read."));
        }

        // ------------------------------------------------------------------ Arşiv
        void OpenArchive(Job j, string path, List<Item> res)
        {
            string done = History.FolderOf(path);
            if (done != null && !j.Fresh && !ask.AgainOrUse(done)) { Settle(j, done, path, false, res); return; }
            string parent = DestFor(j, path);
            string dir = Extract(j, path, parent, false);
            Settle(j, dir, path, true, res);
        }

        // Çıkarılan klasörün içine bakar: arşiv içinde arşiv varsa onları da açar, disk kalıbı varsa takar
        // fresh: klasörü az önce biz çıkardık (değilse içindeki arşivlere dokunulmaz, kullanıcı koymuş olabilir)
        void Settle(Job j, string dir, string source, bool fresh, List<Item> res)
        {
            Contents c = null;
            History.Remember(source, dir);
            var opened = new List<string>();
            for (int depth = 0; depth < 4; depth++)
            {
                Step(j, L.T("Kurulum aranıyor…", "Looking for the setup…"), -1);
                c = Contents.Scan(dir);
                if (!cfg.Deep || !fresh || c.Setups.Count > 0 || c.Images.Count > 0 || c.MainVideo != null) break;
                var todo = c.Archives.FindAll(delegate (string a) { return !opened.Contains(a); });
                if (todo.Count == 0 || todo.Count > 20 || c.ArchiveBytes < c.Bytes / 2) break;
                try
                {
                    foreach (var a in todo)
                    {
                        opened.Add(a);
                        var parts = Detect.Parts(a);
                        long bytes = 0;
                        foreach (var p in parts) bytes += new FileInfo(p).Length;
                        Extract(j, a, Path.GetDirectoryName(a), true);
                        // az önce çıkan ara kopya (aynısı asıl arşivin içinde duruyor): büyükse yer kaplamasın
                        if (bytes > 100L << 20) foreach (var p in parts) try { File.Delete(p); } catch { }
                    }
                }
                catch (Problem p) { res.Add(Trouble(j, p.Message, null)); break; }
            }
            string type = Detect.Look(source).Name;
            if (cfg.Deep && !c.HasInstaller && c.Images.Count > 0)
            {
                int before = res.Count;
                try { foreach (var i in Few(c.Images)) OpenAny(j, i, dir, res); }
                catch (Problem p) { res.Add(Trouble(j, p.Message, null)); }
                bool disc = false;
                for (int i = before; i < res.Count; i++) if (res[i].Kind != ItemKind.Problem) { res[i].Source = source; disc = true; }
                if (disc) return;
            }
            var it = FolderItem(dir, source, c, type);
            it.Extracted = dir;
            res.Add(it);
        }

        /// <summary>Arşivi çıkarır, oluşan klasörü döndürür. nested: içten çıkan arşiv, bulunduğu klasöre açılır.</summary>
        string Extract(Job j, string path, string parent, bool nested)
        {
            if (!SevenZip.Ready) throw new Problem(L.T("Arşiv motoru (programın yanındaki 7zip klasörü) eksik. Virüs programı silmiş olabilir; Broken Opener'ı yeniden kur.", "The archive engine (the 7zip folder next to the program) is missing. Your antivirus may have removed it; reinstall Broken Opener."));
            string name = Path.GetFileName(path);
            if (System.Text.RegularExpressions.Regex.IsMatch(name, @"\.part0*([2-9]|[1-9]\d+)\.rar$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) || Detect.IsVolumeExt(Detect.Ext(path)) && !name.EndsWith(".001") && Detect.MainFile(path) == path)
                throw new Problem(L.T("Bu, çok parçalı bir arşivin ara parçası ve ilk parçası burada yok. Bütün parçaların aynı klasörde olması gerekir.", "This is a middle part of a multi-part archive and the first part isn't here. All parts must be in the same folder.")) { Retry = true };
            var miss = Detect.MissingParts(path);
            if (miss.Count > 0) throw new Problem(MissingText(miss)) { Retry = true };

            Func<bool> stop = delegate { return j.Cancel; };
            Step(j, string.Format(L.T("{0}: içindekiler okunuyor…", "{0}: reading the contents…"), name), -1);
            string pw;
            var list = Unlock(j, path, out pw);
            Check(j, list, path);
            Room(j, parent, list.Total);

            string tmp = Partial.New(parent);
            try
            {
                string s = string.Format(L.T("{0} çıkarılıyor…", "Extracting {0}…"), name);
                Step(j, s, 0);
                var r = SevenZip.Extract(path, tmp, pw, null, false, delegate (double p, string f) { Step(j, s, p); }, stop);
                Check(j, r, path);
                Step(j, L.T("Yerleştiriliyor…", "Finishing…"), -1);
                return Place(tmp, parent, path, nested);
            }
            finally { Partial.Delete(tmp); }
        }

        // Geçici klasörden asıl yerine: tek klasör çıktıysa o klasör, değilse arşivin adıyla yeni klasör
        static string Place(string tmp, string parent, string archive, bool nested)
        {
            var items = new DirectoryInfo(tmp).GetFileSystemInfos();
            if (nested)
            {
                bool clash = false;
                foreach (var i in items) if (File.Exists(Path.Combine(parent, i.Name)) || Directory.Exists(Path.Combine(parent, i.Name))) clash = true;
                if (!clash)
                {
                    foreach (var i in items) Move(i.FullName, Path.Combine(parent, i.Name), i is DirectoryInfo);
                    return parent;
                }
            }
            if (items.Length == 1 && items[0] is DirectoryInfo)
            {
                string d = Unique(Path.Combine(parent, items[0].Name));
                Move(items[0].FullName, d, true);
                return d;
            }
            string to = Unique(Path.Combine(parent, Detect.CleanName(archive)));
            Move(tmp, to, true);
            return to;
        }

        // Virüs tarayıcısı yeni dosyaları kısa süre açık tutabilir: birkaç kez denenir
        static void Move(string from, string to, bool dir)
        {
            for (int i = 0; ; i++)
            {
                try { if (dir) Directory.Move(from, to); else File.Move(from, to); return; }
                catch (Exception ex)
                {
                    if (i >= 20 || !(ex is IOException || ex is UnauthorizedAccessException)) throw;
                    Thread.Sleep(250);
                }
            }
        }

        // Yalnızca bu çalışmada kendi oluşturduğumuz klasörler için
        static void Scrap(string dir) { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }

        /// <summary>İçindekiler listesini alır; şifreliyse önce kayıtlı parolaları dener, olmazsa sorar.</summary>
        ZipResult Unlock(Job j, string path, out string pw)
        {
            Func<bool> stop = delegate { return j.Cancel; };
            return Unlock(path, ask, stop, out pw);
        }

        public static ZipResult Unlock(string path, IAsk ask, Func<bool> stop, out string pw)
        {
            pw = "";
            var list = SevenZip.List(path, "", stop);
            if (list.Fail != Fail.None && list.Fail != Fail.Password || list.Fail == Fail.None && !list.Encrypted) return list;
            var tries = new Queue<string>(Vault.All());
            bool asked = false;
            while (true)
            {
                if (stop()) throw new OperationCanceledException();
                string p;
                bool user = tries.Count == 0;
                if (!user) p = tries.Dequeue();
                else
                {
                    p = ask.Password(Path.GetFileName(path), asked);
                    asked = true;
                    if (p == null) throw new OperationCanceledException();
                    if (p == "") continue;
                }
                var l = list.Fail == Fail.Password ? SevenZip.List(path, p, stop) : list;
                if (l.Fail == Fail.Password || !SevenZip.TestPassword(path, l, p, stop)) continue;
                if (user) Vault.Add(p);
                pw = p;
                return l;
            }
        }

        static string MissingText(List<string> miss)
        {
            string names = string.Join(", ", miss.GetRange(0, Math.Min(5, miss.Count)).ToArray()) + (miss.Count > 5 ? "…" : "");
            return string.Format(L.T("Setin {0} parçası eksik: {1}. Torrent programında indirme bitmemiş ya da bu dosyaların işareti kaldırılmış olabilir.", "{0} part(s) of the set are missing: {1}. The download may be unfinished, or those files may be unticked in your torrent app."), miss.Count, names);
        }

        static void Check(Job j, ZipResult r, string path)
        {
            switch (r.Fail)
            {
                case Fail.None: return;
                case Fail.Cancelled: throw new OperationCanceledException();
                case Fail.MissingVolume: throw new Problem(MissingText(new List<string> { r.MissingName })) { Retry = true };
                case Fail.Truncated: throw new Problem(L.T("Arşiv yarım: dosya beklenenden önce bitiyor. İndirme tamamlanmamış ya da son parçalar eksik.", "The archive is incomplete: it ends too early. The download isn't finished or the last parts are missing.")) { Retry = true };
                case Fail.Damaged: throw new Problem(L.T("Arşiv bozuk: içindeki veri sağlamasını tutmuyor. Torrent programında \"yeniden denetle\" (force recheck) yap; bozuk parçaları kendisi yeniden indirir.", "The archive is damaged: its data fails the checksum. Run a force recheck in your torrent app; it will download the bad pieces again.")) { Retry = true };
                case Fail.NotArchive: throw new Problem(L.T("Bu dosya bir arşiv değil ya da başlığı bozuk.", "This file isn't an archive, or its header is damaged.")) { Retry = true };
                case Fail.DiskFull: throw new Problem(L.T("Çıkarırken diskte yer kalmadı. Yarım kalan dosyalar silindi.", "The disk filled up while extracting. The partial files were removed.")) { PickFolder = true };
                case Fail.Unsupported: throw new Problem(L.T("Arşiv, desteklenmeyen bir sıkıştırma yöntemi kullanıyor.", "The archive uses an unsupported compression method."));
                case Fail.Denied: throw new Problem(L.T("Bu klasöre yazma izni yok. Başka bir klasör seçebilirsin.", "No permission to write to this folder. You can pick another one.")) { PickFolder = true };
                case Fail.Password: throw new Problem(L.T("Parola yanlış.", "Wrong password.")) { Retry = true };
                default: throw new Problem(L.T("Arşiv açılamadı. ", "Couldn't open the archive. ") + r.Detail) { Retry = true };
            }
        }

        // ------------------------------------------------------------------ Nereye?
        string DestFor(Job j, string source)
        {
            string d = j.Dest ?? (cfg.ToFolder && cfg.DestDir != "" ? cfg.DestDir : Path.GetDirectoryName(Path.GetFullPath(source)));
            if (!Directory.Exists(d))
            {
                try { Directory.CreateDirectory(d); }
                catch (Exception) { throw new Problem(string.Format(L.T("Çıkarma klasörü açılamadı: {0}", "Couldn't open the extraction folder: {0}"), d)) { PickFolder = true }; }
            }
            if (new DriveInfo(Path.GetPathRoot(d)).DriveType == DriveType.CDRom)
                d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");     // diskin içindeki arşiv: yanına yazılamaz
            return d;
        }

        static void Room(Job j, string dir, long need)
        {
            long free = Free(dir);
            if (free < 0 || need <= 0 || need + (50L << 20) <= free) return;
            throw new Problem(string.Format(L.T("Yer yetmiyor: {0} gerekiyor, {1} sürücüsünde {2} boş. Hiçbir şey çıkarılmadı.", "Not enough space: {0} needed, {2} free on {1}. Nothing was extracted."), Fmt.Size(need), Path.GetPathRoot(dir).TrimEnd('\\'), Fmt.Size(free))) { PickFolder = true };
        }

        public static long Free(string dir)
        {
            try { return new DriveInfo(Path.GetPathRoot(dir)).AvailableFreeSpace; } catch { return -1; }
        }

        public static string Unique(string path)
        {
            string p = path;
            for (int i = 2; Directory.Exists(p) && Directory.GetFileSystemEntries(p).Length > 0 || File.Exists(p); i++) p = path + " (" + i + ")";
            if (Directory.Exists(p)) Directory.Delete(p);     // boş klasör: Directory.Move hedefin olmamasını ister
            return p;
        }
    }

    static class Fmt
    {
        public static string Size(long n)
        {
            double v = n;
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return v.ToString(i == 0 || v >= 100 ? "0" : "0.0") + " " + u[i];
        }
    }

    /// <summary>
    /// Dönüştürülen disklerin geçici yeri. Dosya hangi sürücüdeyse oraya (C: gereksiz dolmasın), yer yoksa başka sürücüye.
    /// Disk çıkarılınca ve program açılırken sahipsiz kalanlar silinir. Yalnızca kendi "bo-*.iso" dosyalarına dokunur.
    /// </summary>
    static class Cache
    {
        static string ListPath { get { return Path.Combine(Settings.LocalFolder, "cache-dirs.txt"); } }

        static string DirOn(string root)
        {
            string local = Path.Combine(Settings.LocalFolder, "discs");
            return root.Equals(Path.GetPathRoot(local), StringComparison.OrdinalIgnoreCase) ? local : Path.Combine(root, ".BrokenOpener");
        }

        public static string NewFile(string source, long need)
        {
            var roots = new List<string>();
            roots.Add(Path.GetPathRoot(Path.GetFullPath(source)));
            var rest = new List<DriveInfo>();
            foreach (var d in DriveInfo.GetDrives()) try { if (d.DriveType == DriveType.Fixed && d.IsReady && d.DriveFormat == "NTFS") rest.Add(d); } catch { }
            rest.Sort(delegate (DriveInfo a, DriveInfo b) { return b.AvailableFreeSpace.CompareTo(a.AvailableFreeSpace); });
            foreach (var d in rest) if (!roots.Contains(d.Name)) roots.Add(d.Name);
            foreach (var r in roots)
            {
                try
                {
                    var di = new DriveInfo(r);
                    if (di.DriveType != DriveType.Fixed || di.DriveFormat != "NTFS" || di.AvailableFreeSpace < need + (200L << 20)) continue;
                    string dir = DirOn(r);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir).Attributes |= dir.EndsWith(".BrokenOpener") ? FileAttributes.Hidden : 0;
                    Remember(dir);
                    string f = Path.Combine(dir, "bo-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".iso");
                    File.WriteAllText(f + ".txt", Path.GetFullPath(source));      // program yeniden açılınca hangi dosyadan geldiği bilinsin
                    return f;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (ArgumentException) { }
            }
            throw new Problem(string.Format(L.T("Bu diski takmak için {0} geçici yer gerekiyor, hiçbir sürücüde o kadar boş yer yok.", "Mounting this disc needs {0} of temporary space, and no drive has that much free."), Fmt.Size(need))) { Retry = true };
        }

        static void Remember(string dir)
        {
            Directory.CreateDirectory(Settings.LocalFolder);
            var l = new List<string>(File.Exists(ListPath) ? File.ReadAllLines(ListPath) : new string[0]);
            if (!l.Contains(dir)) { l.Add(dir); File.WriteAllLines(ListPath, l.ToArray()); }
        }

        static bool Ours(string f) { string n = Path.GetFileName(f); return n.StartsWith("bo-") && n.EndsWith(".iso"); }

        public static void Delete(string f)
        {
            if (f == null || !Ours(f)) return;
            for (int i = 0; i < 10; i++)
            {
                try { File.Delete(f); File.Delete(f + ".txt"); return; }
                catch (IOException) { Thread.Sleep(200); }
                catch (UnauthorizedAccessException) { Thread.Sleep(200); }
            }
        }

        /// <summary>Bizim dönüştürdüğümüz bir diskse asıl dosyası, değilse null.</summary>
        public static string SourceOf(string f)
        {
            try { return Ours(f) && File.Exists(f + ".txt") ? File.ReadAllText(f + ".txt").Trim() : null; } catch { return null; }
        }

        /// <summary>Program kaldırılırken: takılı geçici diskleri de çıkarıp hepsini siler.</summary>
        public static void RemoveAll()
        {
            foreach (var m in VDisk.List()) if (SourceOf(m.ImagePath) != null && VDisk.Detach(m.ImagePath) == 0) Delete(m.ImagePath);
            Clean();
            try { if (File.Exists(ListPath)) foreach (var d in File.ReadAllLines(ListPath)) try { Directory.Delete(d, false); } catch { } } catch { }      // boşsa
        }

        /// <summary>Takılı olmayan eski geçici diskleri siler.</summary>
        public static void Clean()
        {
            try
            {
                if (!File.Exists(ListPath)) return;
                var live = VDisk.List();
                foreach (var dir in File.ReadAllLines(ListPath))
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (var f in Directory.GetFiles(dir, "bo-*.iso"))
                        if (Ours(f) && !live.Exists(delegate (Mounted m) { return VDisk.Same(m.ImagePath, f); })) try { File.Delete(f); File.Delete(f + ".txt"); } catch { }
                }
            }
            catch { }
        }
    }

    /// <summary>
    /// Çıkarma sürerken kullanılan "~bo…" klasörleri. Adları %LocalAppData%\BrokenOpener\partial.txt'ye yazılır;
    /// elektrik kesilir ya da program zorla kapatılırsa yarım kalanlar sonraki açılışta silinir.
    /// </summary>
    static class Partial
    {
        static readonly object gate = new object();
        static string ListPath { get { return Path.Combine(Settings.LocalFolder, "partial.txt"); } }
        static List<string> Read() { return new List<string>(File.Exists(ListPath) ? File.ReadAllLines(ListPath) : new string[0]); }

        public static string New(string parent)
        {
            string d;
            do d = Path.Combine(Path.GetFullPath(parent), "~bo" + Guid.NewGuid().ToString("N").Substring(0, 6)); while (Directory.Exists(d));
            lock (gate)
            {
                Directory.CreateDirectory(Settings.LocalFolder);
                var l = Read();
                l.Add(d);
                File.WriteAllLines(ListPath, l.ToArray());
            }
            Directory.CreateDirectory(d);
            return d;
        }

        public static void Delete(string d)
        {
            // virüs tarayıcısı yeni dosyaları kısa süre açık tutabilir
            for (int i = 0; i < 10 && Directory.Exists(d); i++)
                try { Directory.Delete(d, true); } catch { Thread.Sleep(200); }
            if (Directory.Exists(d)) return;        // listede kalsın, sonraki açılışta yine denenir
            try { lock (gate) { var l = Read(); l.Remove(d); if (l.Count == 0) File.Delete(ListPath); else File.WriteAllLines(ListPath, l.ToArray()); } } catch { }
        }

        /// <summary>Program açılırken, yeni iş başlamadan önceki listeyle çağrılır.</summary>
        public static void Clean(List<string> old)
        {
            foreach (var d in old) if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(d), "^~bo[0-9a-f]{6}$")) Delete(d);
        }

        public static List<string> Left() { try { lock (gate) return Read(); } catch { return new List<string>(); } }
    }

    /// <summary>Daha önce çıkarılan arşivler: %AppData%\BrokenOpener\extracted.txt (arşiv, klasör).</summary>
    static class History
    {
        static readonly object gate = new object();
        static string FilePath { get { return Path.Combine(Settings.Folder, "extracted.txt"); } }

        public static List<string[]> All()
        {
            lock (gate)
            {
                var l = new List<string[]>();
                try { if (File.Exists(FilePath)) foreach (var s in File.ReadAllLines(FilePath)) { var p = s.Split('\t'); if (p.Length >= 2) l.Add(p); } } catch { }
                return l;
            }
        }

        public static string FolderOf(string source)
        {
            foreach (var p in All()) if (VDisk.Same(p[0], source) && Directory.Exists(p[1])) return p[1];
            return null;
        }

        public static void Remember(string source, string folder)
        {
            lock (gate)
            {
                var l = All();
                l.RemoveAll(delegate (string[] p) { return VDisk.Same(p[0], source); });
                l.Insert(0, new[] { source, folder });
                if (l.Count > 200) l.RemoveRange(200, l.Count - 200);
                try
                {
                    Directory.CreateDirectory(Settings.Folder);
                    File.WriteAllLines(FilePath, l.ConvertAll(delegate (string[] p) { return string.Join("\t", p); }).ToArray());
                }
                catch { }
            }
        }
    }
}
