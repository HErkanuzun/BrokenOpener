using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace BrokenOpener
{
    /// <summary>Arşivden tek tek açılan dosyaların geçici yeri. Program açılırken eskiler silinir.</summary>
    static class Viewer
    {
        static string Dir { get { return Path.Combine(Settings.LocalFolder, "view"); } }

        public static string NewFolder()
        {
            string d = Path.Combine(Dir, Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(d);
            return d;
        }

        public static void Clean()
        {
            try { if (Directory.Exists(Dir)) foreach (var d in Directory.GetDirectories(Dir)) try { Directory.Delete(d, true); } catch { } } catch { }
        }
    }

    /// <summary>Arşivin içi, çıkarmadan: klasörlerde gez, ara, tek dosyayı aç, seçtiklerini ya da hepsini çıkar.</summary>
    class BrowseForm : Form, ISurface
    {
        class Node
        {
            public string Name, Path;
            public bool Dir;
            public long Size;
            public int Files;
            public DateTime Time;
            public readonly Dictionary<string, Node> Kids = new Dictionary<string, Node>(StringComparer.OrdinalIgnoreCase);
            public Node Up;
        }

        readonly TitleBar titleBar = new TitleBar();
        protected override void WndProc(ref Message m) { if (!Frame.Handle(this, ref m, titleBar.Height)) base.WndProc(ref m); }
        protected override void SetBoundsCore(int x, int y, int w, int h, BoundsSpecified s) { base.SetBoundsCore(x, y, w, Frame.FixHeight(this, w, h), s); }
        public void PaintSurface(Graphics g, Rectangle r) { Glass.Backdrop(g, ClientSize, Point.Empty, r); }
        protected override void OnPaintBackground(PaintEventArgs e) { PaintSurface(e.Graphics, e.ClipRectangle); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); Invalidate(true); }
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); titleBar.Invalidate(); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); titleBar.Invalidate(); }

        readonly string path;
        readonly IAsk ask;
        readonly Settings cfg;
        readonly Action<string> openAll;
        readonly FlatButton btnUp, btnSome, btnAll;
        readonly Label lblPath, lblInfo;
        readonly TextField search;
        readonly SpaceList list;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        Node root, here;
        ZipResult zip;
        string pw = "", busy;
        double progress = -1;
        volatile bool cancel;

        public BrowseForm(string path, IAsk ask, Settings cfg, Action<string> openAll)
        {
            this.path = path;
            this.ask = ask;
            this.cfg = cfg;
            this.openAll = openAll;
            Text = Path.GetFileName(path) + " - " + AppInfo.Name;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.None;
            Icon = Theme.AppIcon(32);
            StartPosition = FormStartPosition.CenterParent;
            DoubleBuffered = true;
            titleBar.Dock = DockStyle.Top;
            Controls.Add(titleBar);

            btnUp = Btn(L.T("‹ Üst klasör", "‹ Up"), BtnKind.Secondary, delegate { Up(); });
            lblPath = new Label { ForeColor = Theme.Text, BackColor = Color.Transparent, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            Controls.Add(lblPath);
            search = new TextField { Font = Font, Hint = L.T("Ara", "Search") };
            search.Box.TextChanged += delegate { Fill(); };
            Controls.Add(search);
            list = new SpaceList { Font = Font };
            list.Empty = L.T("Okunuyor…", "Reading…");
            list.Activated += delegate (ListItem i) { Go((Node)i.Tag); };
            list.BackRequested += delegate { Up(); };
            list.CheckChanged += delegate { ShowInfo(); };
            list.SelectedChanged += delegate { ShowInfo(); };
            list.MenuRequested += delegate (ListItem i, Point p) { RowMenu((Node)i.Tag, p); };
            Controls.Add(list);
            lblInfo = new Label { ForeColor = Theme.Sub, BackColor = Color.Transparent, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            Controls.Add(lblInfo);
            btnSome = Btn(L.T("Seçilenleri çıkar…", "Extract selected…"), BtnKind.Secondary, delegate { ExtractSome(); });
            btnAll = Btn(L.T("Hepsini çıkar ve aç", "Extract all and open"), BtnKind.Primary, delegate { openAll(path); Close(); });
            btnSome.Enabled = btnAll.Enabled = btnUp.Enabled = false;

            MinimumSize = SizeFromClientSize(new Size(P(620), P(420)));
            ClientSize = new Size(P(880), P(620));
            tick.Interval = 100;
            tick.Tick += delegate { if (busy != null) ShowInfo(); };
            tick.Start();
        }

        static int P(float v) { return Theme.P(v); }
        FlatButton Btn(string t, BtnKind k, EventHandler h) { var b = new FlatButton(t, k) { Font = Font }; b.Click += h; Controls.Add(b); return b; }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Frame.Apply(this); }
        protected override void OnFormClosed(FormClosedEventArgs e) { cancel = true; tick.Dispose(); base.OnFormClosed(e); }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Escape) { Close(); return true; }
            if (key == (Keys.Control | Keys.F)) { search.Box.Focus(); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }

        void DoLayout()
        {
            if (btnAll == null) return;
            int pad = P(18), w = ClientSize.Width - pad * 2, y = titleBar.Height + P(4), sw = Math.Min(P(240), w / 3);
            btnUp.SetBounds(pad, y, P(120), P(38));
            search.SetBounds(pad + w - sw, y, sw, P(38));
            lblPath.SetBounds(btnUp.Right + P(12), y, search.Left - btnUp.Right - P(24), P(38));
            y += P(50);
            int by = ClientSize.Height - pad - P(40);
            list.SetBounds(pad, y, w, by - y - P(14));
            btnAll.SetBounds(pad + w - P(190), by, P(190), P(40));
            btnSome.SetBounds(btnAll.Left - P(10) - P(170), by, P(170), P(40));
            lblInfo.SetBounds(pad, by, btnSome.Left - pad - P(12), P(40));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Work(L.T("İçindekiler okunuyor…", "Reading the contents…"), delegate
            {
                if (!SevenZip.Ready) throw new Problem(L.T("Arşiv motoru (programın yanındaki 7zip klasörü) eksik; Broken Opener'ı yeniden kur.", "The archive engine (the 7zip folder next to the program) is missing; reinstall Broken Opener."));
                var miss = Detect.MissingParts(path);
                zip = Opener.Unlock(path, ask, delegate { return cancel; }, out pw);
                if (zip.Entries.Count == 0)
                {
                    if (zip.Fail == Fail.MissingVolume || miss.Count > 0) throw new Problem(L.T("Arşivin bazı parçaları eksik; içi okunamadı.", "Some parts of the archive are missing; its contents couldn't be read."));
                    throw new Problem(Detect.Look(path).Kind == Kind.Image ? L.T("Bu disk kalıbının içine takmadan bakılamıyor. \"Hepsini çıkar ve aç\" onu sanal sürücüye takar.", "This disc image can't be read without mounting. \"Extract all and open\" mounts it.") : L.T("Arşivin içi okunamadı; dosya bozuk, yarım ya da arşiv değil.", "Couldn't read the contents; the file is damaged, incomplete or not an archive."));
                }
                root = Tree(zip);
            }, delegate (Exception ex)
            {
                if (ex is OperationCanceledException) { Close(); return; }
                btnAll.Enabled = true;
                if (ex != null) { list.Empty = ex.Message; list.Invalidate(); return; }
                here = root;
                Fill();
                list.Focus();
            });
        }

        // İşi arka planda yapar, bitince (hata varsa onunla) arayüze döner
        void Work(string text, Action job, Action<Exception> done)
        {
            busy = text;
            progress = -1;
            ShowInfo();
            var t = new Thread(delegate ()
            {
                Exception err = null;
                try { job(); } catch (Exception ex) { err = ex; }
                try { BeginInvoke((MethodInvoker)delegate { busy = null; done(err); ShowInfo(); }); } catch (InvalidOperationException) { }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        static Node Tree(ZipResult z)
        {
            var root = new Node { Name = "", Path = "", Dir = true };
            foreach (var e in z.Entries)
            {
                var n = root;
                var parts = e.Path.Split('\\', '/');
                string p = "";
                for (int i = 0; i < parts.Length; i++)
                {
                    if (parts[i] == "") continue;
                    p = p == "" ? parts[i] : p + "\\" + parts[i];
                    Node k;
                    if (!n.Kids.TryGetValue(parts[i], out k)) { k = new Node { Name = parts[i], Path = p, Dir = true, Up = n }; n.Kids[parts[i]] = k; }
                    n = k;
                }
                if (n == root) continue;
                n.Dir = e.Dir || n.Kids.Count > 0;
                n.Time = e.Time;
                if (!n.Dir)
                {
                    n.Size = e.Size;
                    for (var u = n.Up; u != null; u = u.Up) { u.Size += e.Size; u.Files++; }
                }
            }
            return root;
        }

        void Fill()
        {
            if (here == null) return;
            string q = search.Box.Text.Trim();
            var l = new List<Node>();
            if (q == "") l.AddRange(here.Kids.Values);
            else Search(root, q, l);
            l.Sort(delegate (Node a, Node b) { return a.Dir != b.Dir ? (a.Dir ? -1 : 1) : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            var rows = new List<ListItem>();
            foreach (var n in l)
            {
                var i = new ListItem { Title = n.Name, Size = Fmt.Size(n.Size), Checkable = true, Tag = n };
                string e = Detect.Ext(n.Name);
                i.Sub = q != "" ? n.Path : n.Dir ? string.Format(L.T("{0} dosya", "{0} files"), n.Files) : e.TrimStart('.').ToUpperInvariant();
                i.Right = n.Time.Year > 1980 ? n.Time.ToString("dd.MM.yyyy") : "";
                i.Dot = n.Dir ? Theme.Accent : Detect.In(Detect.ProgramExt, e) ? Theme.Warn : Detect.In(Detect.ImageExt, e) || Detect.In(Detect.ArchiveExt, e) ? Color.FromArgb(178, 132, 255) : Detect.In(Detect.VideoExt, e) || Detect.In(Detect.AudioExt, e) ? Color.FromArgb(88, 166, 255) : Theme.Sub;
                if (Detect.In(Detect.ProgramExt, e) && System.Text.RegularExpressions.Regex.IsMatch(n.Name, "setup|install|kur", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) { i.Badge = L.T("kurulum", "setup"); i.BadgeColor = Theme.Warn; }
                rows.Add(i);
            }
            list.Empty = q != "" ? L.T("Bu adda bir şey yok.", "Nothing with that name.") : L.T("Klasör boş.", "The folder is empty.");
            list.SetItems(rows, false);
            lblPath.Text = q != "" ? string.Format(L.T("{0} sonuç", "{0} found"), l.Count) : here == root ? Path.GetFileName(path) : here.Path;
            btnUp.Enabled = here != root || q != "";
            ShowInfo();
        }

        static void Search(Node n, string q, List<Node> l)
        {
            foreach (var k in n.Kids.Values)
            {
                if (l.Count >= 1000) return;
                if (k.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0) l.Add(k);
                if (k.Kids.Count > 0) Search(k, q, l);
            }
        }

        // İşaretliler; işaret yoksa üstünde durulan satır
        List<Node> Chosen()
        {
            var l = new List<Node>();
            foreach (var i in list.Items) if (i.Checked) l.Add((Node)i.Tag);
            if (l.Count == 0 && list.Selected != null) l.Add((Node)list.Selected.Tag);
            return l;
        }

        void ShowInfo()
        {
            if (btnSome == null) return;
            if (busy != null)
            {
                lblInfo.Text = busy + (progress >= 0 ? "  " + (int)(progress * 100) + "%" : "");
                btnSome.Enabled = false;
                return;
            }
            var c = Chosen();
            long s = 0;
            foreach (var n in c) s += n.Size;
            btnSome.Enabled = root != null && c.Count > 0;
            lblInfo.Text = root == null ? "" : c.Count > 0 ? string.Format(L.T("{0} seçili · {1}", "{0} selected · {1}"), c.Count, Fmt.Size(s)) : string.Format(L.T("{0} dosya · {1}", "{0} files · {1}"), zip.Files, Fmt.Size(root.Size));
        }

        void Up()
        {
            if (search.Box.Text != "") { search.Box.Text = ""; return; }
            if (here == null || here.Up == null) return;
            var from = here;
            here = here.Up;
            Fill();
            list.Select(from);
        }

        void Go(Node n)
        {
            if (busy != null) return;
            if (n.Dir) { here = n; if (search.Box.Text != "") search.Box.Text = ""; else Fill(); return; }
            if (Detect.In(Detect.ProgramExt, Detect.Ext(n.Name)))
            {
                // kurulumlar yanındaki dosyalara ihtiyaç duyar; tek başına çıkarılınca çoğu çalışmaz
                if (ConfirmDialog.Choose(this, n.Name, L.T("Bir kurulum genellikle yanındaki dosyalar olmadan çalışmaz. Arşivin hepsi çıkarılıp kurulum öyle açılsın mı?", "A setup usually doesn't work without the files next to it. Extract the whole archive and open the setup from there?"),
                    L.T("Hepsini çıkar", "Extract all"), L.T("Vazgeç", "Cancel"))) { openAll(path); Close(); }
                return;
            }
            string dir = Viewer.NewFolder();
            Work(string.Format(L.T("{0} açılıyor…", "Opening {0}…"), n.Name), delegate
            {
                var r = SevenZip.Extract(path, dir, pw, new[] { n.Path }, true, delegate (double p, string f) { progress = p; }, delegate { return cancel; });
                if (r.Fail != Fail.None) throw new Problem(L.T("Dosya arşivden çıkarılamadı. ", "Couldn't extract the file. ") + r.Detail);
            }, delegate (Exception ex)
            {
                if (ex != null) { ConfirmDialog.Info(this, n.Name, ex.Message); return; }
                try { using (Process.Start(Path.Combine(dir, n.Name))) { } }
                catch (Win32Exception w) { if (w.NativeErrorCode != 1223) ConfirmDialog.Info(this, n.Name, w.NativeErrorCode == 1155 ? L.T("Bu dosya türü için kurulu bir program yok.", "No installed program opens this file type.") : w.Message); }
            });
        }

        void ExtractSome()
        {
            var c = Chosen();
            if (c.Count == 0 || busy != null) return;
            string to = Dialogs.PickFolder(this, cfg.ToFolder && cfg.DestDir != "" ? cfg.DestDir : Path.GetDirectoryName(path));
            if (to == null) return;
            long need = 0;
            var only = new List<string>();
            foreach (var n in c) { need += n.Size; only.Add(n.Path); }
            long free = Opener.Free(to);
            if (free >= 0 && need + (50L << 20) > free) { ConfirmDialog.Info(this, L.T("Yer yetmiyor", "Not enough space"), string.Format(L.T("{0} gerekiyor, o sürücüde {1} boş.", "{0} needed, {1} free on that drive."), Fmt.Size(need), Fmt.Size(free))); return; }
            string last = null;
            Work(L.T("Çıkarılıyor…", "Extracting…"), delegate
            {
                string tmp = Path.Combine(to, "~bo" + Guid.NewGuid().ToString("N").Substring(0, 6));
                Directory.CreateDirectory(tmp);
                try
                {
                    var r = SevenZip.Extract(path, tmp, pw, only, false, delegate (double p, string f) { progress = p; }, delegate { return cancel; });
                    if (r.Fail == Fail.Cancelled) throw new OperationCanceledException();
                    if (r.Fail != Fail.None) throw new Problem(L.T("Çıkarılamadı. ", "Couldn't extract. ") + r.Detail);
                    // seçilenler arşivdeki tam yoluyla değil, kendi adıyla gelsin
                    foreach (var n in c)
                    {
                        string from = Path.Combine(tmp, n.Path);
                        if (File.Exists(from)) { last = FreeName(Path.Combine(to, n.Name)); File.Move(from, last); }
                        else if (Directory.Exists(from)) { last = Opener.Unique(Path.Combine(to, n.Name)); Directory.Move(from, last); }
                    }
                }
                finally { try { Directory.Delete(tmp, true); } catch { } }
            }, delegate (Exception ex)
            {
                if (ex is OperationCanceledException) return;
                if (ex != null) { ConfirmDialog.Info(this, L.T("Çıkarılamadı", "Couldn't extract"), ex.Message); return; }
                if (last != null) try { Process.Start("explorer.exe", "/select,\"" + last + "\""); } catch (Win32Exception) { }
            });
        }

        static string FreeName(string f)
        {
            string p = f;
            for (int i = 2; File.Exists(p) || Directory.Exists(p); i++) p = Path.Combine(Path.GetDirectoryName(f), Path.GetFileNameWithoutExtension(f) + " (" + i + ")" + Path.GetExtension(f));
            return p;
        }

        void RowMenu(Node n, Point at)
        {
            var m = DarkMenu.Make(Font);
            DarkMenu.Item(m, L.T("Aç", "Open"), busy == null, false, delegate { Go(n); });
            DarkMenu.Item(m, L.T("Çıkar…", "Extract…"), busy == null, false, delegate { ExtractSome(); });
            m.Closed += delegate { BeginInvoke((MethodInvoker)delegate { m.Dispose(); }); };
            m.Show(list, at);
        }
    }
}
