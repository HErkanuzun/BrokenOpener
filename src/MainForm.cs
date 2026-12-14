using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BrokenOpener
{
    class MainForm : Form, ISurface, IAsk
    {
        const int WM_DEVICECHANGE = 0x219;
        readonly TitleBar titleBar = new TitleBar();
        readonly AppHeader header = new AppHeader();
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_DEVICECHANGE) syncAt = Environment.TickCount + 600;      // Explorer'dan disk çıkarıldı / takıldı
            if (!Frame.Handle(this, ref m, (TopLevel ? titleBar.Height : 0) + header.Height)) base.WndProc(ref m);
        }
        protected override void SetBoundsCore(int x, int y, int w, int h, BoundsSpecified s) { base.SetBoundsCore(x, y, w, Frame.FixHeight(this, w, h), s); }
        public void PaintSurface(Graphics g, Rectangle r) { Glass.Backdrop(g, ClientSize, Point.Empty, r); }
        protected override void OnPaintBackground(PaintEventArgs e) { PaintSurface(e.Graphics, e.ClipRectangle); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(true); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); titleBar.Invalidate(); }

        readonly Settings cfg;
        readonly Opener opener;
        readonly BufferedPanel page = new BufferedPanel();
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        readonly List<Item> items = new List<Item>();
        readonly List<ItemCard> cards = new List<ItemCard>();
        int syncAt;
        bool syncing, wasBusy;

        DropZone zone;
        Label secOpen, secSettings, lblFoot, lblDest, lblEmpty;
        Seg segLang, segDest;
        FlatButton btnAbout, btnDest;
        Toggle tglDisc, tglArchive, tglDeep, tglScan, tglPeek;

        public MainForm(Settings cfg)
        {
            this.cfg = cfg;
            opener = new Opener(this, cfg);
            Text = AppInfo.Name + " " + AppInfo.Full;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            AutoScaleMode = AutoScaleMode.None;
            Icon = Theme.AppIcon(32);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            AllowDrop = true;
            using (var g = CreateGraphics()) Theme.S = Math.Max(1f, g.DpiX / 96f);

            page.Dock = DockStyle.Fill;
            page.BackColor = Theme.Bg;
            page.AutoScroll = true;
            page.Resize += delegate { DoLayout(); };
            Controls.Add(page);
            BrokenUi.GlassScroll.Attach(page, Theme.Bg, Theme.Accent);
            BrokenUi.GlassScroll.Under = Glass.PaintUnder;
            header.Dock = DockStyle.Top;
            Controls.Add(header);
            titleBar.ShowTitle = false;
            titleBar.Dock = DockStyle.Top;
            titleBar.Visible = !Plugin.Hosted;
            Controls.Add(titleBar);

            BuildUi();
            InitialSize();
            tick.Interval = 100;
            tick.Tick += delegate { OnTick(); };
            tick.Start();
        }

        static int P(float v) { return Theme.P(v); }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Frame.Apply(this); }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            var left = Partial.Left();
            opener.Start();
            Assoc.RefreshPath();
            var t = new Thread(delegate () { Partial.Clean(left); Cache.Clean(); Viewer.Clean(); });
            t.IsBackground = true;
            t.Start();
            SyncDrives();
            TakeInbox();
        }

        protected override void OnActivated(EventArgs e) { base.OnActivated(e); titleBar.Invalidate(); syncAt = Environment.TickCount; }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (opener.Current != null && e.CloseReason == CloseReason.UserClosing && !forced)
            {
                if (!ConfirmDialog.Ask(this, L.T("İş sürüyor", "Still working"), L.T("Dosya daha açılıyor. Kapatırsan yarım kalan dosyalar silinir.", "A file is still being opened. If you close now, the partial files are removed."), null, L.T("Yine de kapat", "Close anyway"), true)) { e.Cancel = true; return; }
            }
            opener.CancelAll();
            // 7z kapansın, yarım klasör silinsin: disk yoğunsa sürebilir, pencere beklerken görünmesin (--exit en çok 30 sn bekler)
            if (opener.Current != null && TopLevel) Opacity = 0;
            for (int i = 0; i < 200 && opener.Current != null; i++) { Application.DoEvents(); Thread.Sleep(100); }
            if (TopLevel)
            {
                var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                cfg.Window = r.X + "," + r.Y + "," + r.Width + "," + r.Height + "," + (WindowState == FormWindowState.Maximized ? "1" : "0");
            }
            cfg.Save();
            base.OnFormClosing(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == (Keys.Control | Keys.O)) { PickFile(false); return true; }
            if (key == (Keys.Control | Keys.V) && Clipboard.ContainsFileDropList()) { foreach (string f in Clipboard.GetFileDropList()) OpenFile(f); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }

        bool forced;
        /// <summary>Kurulum paketi ya da Broken Hub güncellerken: soru sorulmaz, süren iş iptal edilip temizlenir.</summary>
        public void RequestExit()
        {
            forced = true;
            opener.CancelAll();
            var open = new List<Form>();
            foreach (Form f in Application.OpenForms) if (f != this && f.GetType().Assembly == GetType().Assembly) open.Add(f);      // Broken Hub'ın pencerelerine dokunma
            foreach (var f in open) { f.DialogResult = DialogResult.Cancel; if (!f.Modal) f.Close(); }
            // Açık soru penceresi önce kapansın (BeginInvoke yetmez: aynı mesajda çalışır, pencere kapanmadan buraya girilir)
            var later = new System.Windows.Forms.Timer();
            later.Interval = 50;
            later.Tick += delegate { later.Dispose(); Close(); };
            later.Start();
        }

        // ------------------------------------------------------------------ Broken Hub'ın içinde (Plugin.cs)
        public void HostActivated() { syncAt = Environment.TickCount + 300; }

        public void HostLang(string code)
        {
            if (L.Lang == code) return;
            L.Set(code);
            RebuildUi();
        }

        public void BringToFront2()
        {
            if (!TopLevel) { Plugin.ShowPage(); TakeInbox(); return; }
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Show();
            Activate();
            BringToFront();
            TakeInbox();
        }

        void TakeInbox()
        {
            foreach (var m in Inbox.Take()) if (m[0] == "browse") Browse(m[1]); else OpenFile(m[1]);
        }

        void InitialSize()
        {
            if (Plugin.Hosted) return;
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            var frame = SizeFromClientSize(Size.Empty);
            MinimumSize = SizeFromClientSize(new Size(P(620), P(480)));
            ClientSize = new Size(Math.Min(P(1000), wa.Width - frame.Width), Math.Min(P(760), wa.Height - frame.Height));
            try
            {
                var p = cfg.Window.Split(',');
                if (p.Length == 5)
                {
                    var r = new Rectangle(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]));
                    bool visible = false;
                    foreach (var sc in Screen.AllScreens)
                        if (sc.WorkingArea.IntersectsWith(new Rectangle(r.X + 40, r.Y + 10, Math.Max(1, r.Width - 80), 40))) visible = true;
                    if (visible && r.Width >= MinimumSize.Width && r.Height >= MinimumSize.Height)
                    {
                        StartPosition = FormStartPosition.Manual;
                        Bounds = r;
                        if (p[4] == "1") WindowState = FormWindowState.Maximized;
                    }
                }
            }
            catch { }
        }

        // ------------------------------------------------------------------ Arayüz
        T Add<T>(T c) where T : Control
        {
            if (!(c is Label)) c.Font = Font;
            page.Controls.Add(c);
            return c;
        }

        Label Section(string text)
        {
            var l = new Label();
            l.Text = L.Upper(text);
            l.ForeColor = Theme.Sub;
            l.BackColor = Color.Transparent;
            l.AutoSize = true;
            page.Controls.Add(l);
            l.Font = new Font(Font.FontFamily, 8f, FontStyle.Bold);
            return l;
        }

        Label Small(string text)
        {
            var l = new Label();
            l.Text = text;
            l.ForeColor = Theme.Sub;
            l.BackColor = Color.Transparent;
            l.Font = new Font(Font.FontFamily, 8.5f);
            l.AutoSize = true;
            page.Controls.Add(l);
            return l;
        }

        Toggle Switch(string text, bool on, Action<bool> changed)
        {
            var t = Add(new Toggle(text));
            t.Checked = on;
            t.Changed += changed;
            return t;
        }

        void BuildUi()
        {
            SuspendLayout();
            Font = new Font("Segoe UI", 9.5f);

            segLang = new Seg();
            segLang.Items = new[] { "TR", "EN" };
            segLang.Font = new Font("Segoe UI", 8.5f);
            segLang.Selected = Math.Max(0, Array.IndexOf(L.Codes, L.Lang));
            segLang.Changed += delegate (int i)
            {
                cfg.Lang = L.Codes[i];
                cfg.Save();
                L.Set(cfg.Lang);
                BeginInvoke((MethodInvoker)RebuildUi);
            };
            btnAbout = new FlatButton(L.T("Hakkında", "About"), BtnKind.Ghost);
            btnAbout.Font = Font;
            btnAbout.Click += delegate { using (var a = new AboutDialog()) a.ShowDialog(this); };
            header.Logo = Theme.Logo();
            header.Title = AppInfo.Name + (AppInfo.Channel == "stable" ? "" : " " + AppInfo.Channel);
            header.Subtitle = L.T("İndirdiğin dosyayı açar, içindeki kurulumu bulur.", "Opens what you downloaded and finds the setup inside.");
            header.Font = Font;
            header.ClearActions();
            header.AddAction(btnAbout, P(90));
            if (!Plugin.Hosted) header.AddAction(segLang, P(96));      // Hub'ın içinde dili Hub belirler
            header.Invalidate();

            zone = Add(new DropZone(Font));
            zone.Pick.Click += delegate { PickFile(false); };
            zone.Peek.Click += delegate { PickFile(true); };
            zone.Cancel.Click += delegate { opener.CancelAll(); };

            secOpen = Section(L.T("Açık olanlar", "Open now"));
            lblEmpty = Small(L.T("Taktığın diskler ve çıkardığın arşivler burada listelenir.", "Mounted discs and extracted archives are listed here."));
            lblEmpty.Font = Font;

            secSettings = Section(L.T("Ayarlar", "Settings"));
            tglDisc = Switch(L.T("Disk kalıplarına çift tıklayınca burada aç (ISO, BIN, MDF, NRG, IMG, VHD…)", "Double-clicking disc images opens them here (ISO, BIN, MDF, NRG, IMG, VHD…)"), Assoc.IsOn(Assoc.Disc), delegate (bool on) { Associate(Assoc.Disc, on); });
            tglArchive = Switch(L.T("Arşivlere çift tıklayınca burada aç (RAR, 7z, TAR, 001, CAB…)", "Double-clicking archives opens them here (RAR, 7z, TAR, 001, CAB…)"), Assoc.IsOn(Assoc.Archive), delegate (bool on) { Associate(Assoc.Archive, on); });
            tglDeep = Switch(L.T("Arşivin içinden çıkan disk ve arşivleri de kendiliğinden aç", "Also open discs and archives found inside an archive"), cfg.Deep, delegate (bool on) { cfg.Deep = on; cfg.Save(); });
            tglPeek = Switch(L.T("Arşivi çıkarmadan önce içini göster", "Show an archive's contents before extracting"), cfg.PeekFirst, delegate (bool on) { cfg.PeekFirst = on; cfg.Save(); });
            tglScan = Switch(L.T("Kurulumu açmadan önce Windows Defender ile tara", "Scan the setup with Windows Defender before running it"), cfg.ScanFirst && Defender.Available, delegate (bool on) { cfg.ScanFirst = on; cfg.Save(); });
            tglScan.Enabled = Defender.Available;
            lblDest = Small(L.T("Arşivler nereye çıkarılsın?", "Where should archives be extracted?"));
            lblDest.Font = Font;
            lblDest.ForeColor = Theme.Text;
            segDest = Add(new Seg());
            segDest.Items = new[] { L.T("Dosyanın yanına", "Next to the file"), L.T("Hep aynı klasöre", "Always one folder") };
            segDest.Selected = cfg.ToFolder && cfg.DestDir != "" ? 1 : 0;
            segDest.Changed += delegate (int i)
            {
                if (i == 1 && cfg.DestDir == "" && !PickDest()) { segDest.Selected = 0; return; }
                cfg.ToFolder = i == 1;
                cfg.Save();
                ShowDest();
            };
            btnDest = Add(new FlatButton("", BtnKind.Ghost));
            btnDest.Click += delegate { PickDest(); };

            lblFoot = Small(L.T("Sanal sürücü Windows'un kendi motorudur; ek sürücü yazılımı kurulmaz. Dosyaların bilgisayarından çıkmaz. Kurulumu yalnızca güvendiğin kaynaktan indirdiysen çalıştır.",
                                "The virtual drive is Windows' own engine; no extra driver is installed. Your files never leave this computer. Only run setups you got from a source you trust."));

            foreach (var it in items) NewCard(it);
            ShowDest();
            ResumeLayout();
            DoLayout();
        }

        void RebuildUi()
        {
            SuspendLayout();
            var old = new List<Control>();
            foreach (Control c in page.Controls) old.Add(c);
            page.Controls.Clear();
            cards.Clear();
            foreach (var c in old) c.Dispose();
            BuildUi();
            ResumeLayout();
        }

        void ShowDest()
        {
            btnDest.Visible = cfg.ToFolder && cfg.DestDir != "";
            btnDest.Text = cfg.DestDir.Length > 46 ? cfg.DestDir.Substring(0, 12) + "…" + cfg.DestDir.Substring(cfg.DestDir.Length - 32) : cfg.DestDir;
            DoLayout();
        }

        bool PickDest()
        {
            string d = Dialogs.PickFolder(this, cfg.DestDir != "" ? cfg.DestDir : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
            if (d == null) return false;
            cfg.DestDir = d;
            cfg.Save();
            ShowDest();
            return true;
        }

        void DoLayout()
        {
            if (lblFoot == null || lblFoot.IsDisposed) return;
            int W = page.ClientSize.Width, H = page.ClientSize.Height;
            int pad = W < P(680) ? P(16) : P(28);
            int w = Math.Min(P(1040), W - pad * 2), x = (W - w) / 2;
            int height = Place(x, 0, w);
            bool fits = height + pad * 2 <= H;
            Place(x, P(8) - page.VerticalScroll.Value, w);
            page.AutoScrollMinSize = fits ? Size.Empty : new Size(0, height + P(8) + pad);
            page.Invalidate();
        }

        int Place(int x, int y0, int w)
        {
            int y = y0;
            zone.SetBounds(x, y, w, P(206));
            y = zone.Bottom + P(20);
            secOpen.Location = new Point(x, y);
            y += P(24);
            lblEmpty.Visible = cards.Count == 0;
            if (cards.Count == 0) { lblEmpty.Location = new Point(x, y); y += P(30); }
            foreach (var c in cards)
            {
                int h = c.Measure(w);
                c.SetBounds(x, y, w, h);
                y = c.Bottom + P(10);
            }
            y += P(12);
            secSettings.Location = new Point(x, y);
            y += P(22);
            foreach (var t in new[] { tglDisc, tglArchive, tglScan, tglDeep, tglPeek }) { t.SetBounds(x, y, w, P(32)); y += P(36); }
            y += P(6);
            lblDest.Location = new Point(x, y + P(9));
            int sx = x + lblDest.PreferredWidth + P(16), sw = P(320);
            if (sx + sw > x + w) { sx = x; y += P(34); }
            segDest.SetBounds(sx, y, Math.Min(sw, w), P(36));
            if (btnDest.Visible)
            {
                int bw = TextRenderer.MeasureText(btnDest.Text, Font).Width + P(36);
                if (segDest.Right + P(8) + bw <= x + w) btnDest.SetBounds(segDest.Right + P(8), y, bw, P(36));
                else { y += P(40); btnDest.SetBounds(x, y, Math.Min(w, bw), P(36)); }
            }
            y += P(52);
            lblFoot.MaximumSize = new Size(w, 0);
            lblFoot.Location = new Point(x, y);
            return y + lblFoot.PreferredSize.Height - y0;
        }

        // ------------------------------------------------------------------ Dosya alma
        static string[] Dropped(DragEventArgs e) { return e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null; }

        protected override void OnDragEnter(DragEventArgs e) { base.OnDragEnter(e); e.Effect = Dropped(e) != null ? DragDropEffects.Copy : DragDropEffects.None; zone.Over = e.Effect != DragDropEffects.None; }
        protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); zone.Over = false; }
        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            zone.Over = false;
            var f = Dropped(e);
            if (f == null) return;
            Activate();
            BeginInvoke((MethodInvoker)delegate { foreach (var p in f) OpenFile(p); });      // Explorer bırakmanın bitmesini beklemesin
        }

        void PickFile(bool peek)
        {
            using (var d = new OpenFileDialog())
            {
                d.Title = peek ? L.T("İçine bakılacak arşiv", "Archive to look inside") : L.T("Açılacak dosya", "File to open");
                d.Multiselect = !peek;
                d.Filter = L.T("Bütün dosyalar", "All files") + "|*.*";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                foreach (var f in d.FileNames) if (peek) Browse(f); else OpenFile(f);
            }
        }

        void OpenFile(string path)
        {
            if (cfg.PeekFirst && File.Exists(path) && Detect.Look(Detect.MainFile(path)).Kind == Kind.Archive) { Browse(path); return; }
            opener.Enqueue(new Job { Path = path });
        }

        void Browse(string path)
        {
            var b = new BrowseForm(Detect.MainFile(path), this, cfg, delegate (string p) { opener.Enqueue(new Job { Path = p, Fresh = true }); });
            b.Show(this);
        }

        // ------------------------------------------------------------------ IAsk (iş parçacığından çağrılır)
        void Ui(MethodInvoker m) { try { if (!IsDisposed && IsHandleCreated) BeginInvoke(m); } catch (InvalidOperationException) { } }

        public string Password(string file, bool wrong)
        {
            string r = null;
            Invoke((MethodInvoker)delegate
            {
                WinShell.Flash(Plugin.Window(this));
                using (var d = new PasswordDialog(file, wrong)) if (d.ShowDialog(this) == DialogResult.OK) r = d.Value;
            });
            return r;
        }

        public bool AgainOrUse(string folder)
        {
            bool r = false;
            Invoke((MethodInvoker)delegate
            {
                r = ConfirmDialog.Choose(this, L.T("Bu arşiv daha önce çıkarılmış", "This archive was extracted before"), folder + L.T("\n\nYeniden çıkarılırsa yeni bir klasöre gider, eskisine dokunulmaz.", "\n\nExtracting again uses a new folder; the old one is left alone."),
                    L.T("Yeniden çıkar", "Extract again"), L.T("Klasörü kullan", "Use that folder"));
            });
            return r;
        }

        public void Add(Item it) { Ui(delegate { AddItem(it); if (Form.ActiveForm == null) WinShell.Flash(Plugin.Window(this)); }); }
        public void Changed() { Ui(delegate { ShowJob(); bool grow = false; foreach (var c in cards) { c.Sync(); grow |= c.Measure(c.Width) != c.Height; } if (grow) DoLayout(); }); }

        void NewCard(Item it)
        {
            var c = new ItemCard(it, Font);
            c.Main.Click += delegate { Act(it); };
            c.Look.Click += delegate { Reveal(it); };
            c.More.Click += delegate { CardMenu(c); };
            c.Off.Click += delegate { Eject(it); };
            cards.Add(c);
            page.Controls.Add(c);
        }

        void AddItem(Item it)
        {
            // aynı şey yeniden açıldıysa eski kartın yerine geçer
            foreach (var old in items.FindAll(delegate (Item o) { return o.Kind == it.Kind && (it.Mount != null ? VDisk.Same(o.Mount ?? "", it.Mount) && o.Root == it.Root : VDisk.Same(o.Source, it.Source) && (o.Root ?? "") == (it.Root ?? "")) || o.Kind == ItemKind.Problem && VDisk.Same(o.Source, it.Source); }))
            {
                if (it.Temp == null && old.Temp != null && it.Mount != null) it.Temp = old.Temp;
                Forget(old);
            }
            items.Insert(0, it);
            NewCard(it);
            var last = cards[cards.Count - 1];
            cards.RemoveAt(cards.Count - 1);
            cards.Insert(0, last);
            page.AutoScrollPosition = Point.Empty;
            DoLayout();
            if (it.C.Setups.Count > 0 && it.C.Setups[0].ToCheck)
            {
                var t = new Thread(delegate () { it.C.Setups[0].Check(); Changed(); });
                t.IsBackground = true;
                t.Start();
            }
        }

        void Forget(Item it)
        {
            items.Remove(it);
            var c = cards.Find(delegate (ItemCard k) { return k.Item == it; });
            if (c == null) return;
            cards.Remove(c);
            page.Controls.Remove(c);
            c.Dispose();
            DoLayout();
        }

        void ShowJob()
        {
            var j = opener.Current;
            zone.Show(j, opener.Waiting);
            if (j != null) WinShell.Progress(Plugin.Window(this), Math.Max(0, j.Progress), j.Progress < 0 ? WinShell.Indeterminate : WinShell.Normal);
            else if (wasBusy) WinShell.Progress(Plugin.Window(this), 0, WinShell.NoProgress);
            wasBusy = j != null;
        }

        void OnTick()
        {
            if (opener.Current != null || wasBusy) ShowJob();
            foreach (var c in cards) if (c.Item.Busy != null) c.Invalidate();
            if (syncAt != 0 && Environment.TickCount - syncAt >= 0 && opener.Current == null) { syncAt = 0; SyncDrives(); }
        }

        // Takılı diskler listesi Windows'takiyle aynı kalsın: Explorer'dan çıkarılan gider, program kapalıyken takılı kalan gelir
        void SyncDrives()
        {
            if (syncing) return;
            syncing = true;
            var known = new List<string>();
            foreach (var i in items) if (i.Kind == ItemKind.Disc) known.Add(i.Root + "|" + i.Mount);
            var t = new Thread(delegate ()
            {
                var live = new List<Mounted>();
                var fresh = new List<Item>();
                try
                {
                    live = VDisk.List();
                    foreach (var m in live)
                        if (opener.Current == null && !known.Contains(m.Root + "|" + m.ImagePath))
                        {
                            string src = Cache.SourceOf(m.ImagePath) ?? m.ImagePath;
                            var it = Opener.DiscItem(m, src, Cache.SourceOf(m.ImagePath) != null ? m.ImagePath : null, m.Optical ? L.T("Takılı disk", "Mounted disc") : L.T("Sanal hard disk", "Virtual hard disk"));
                            it.Extracted = History.FolderOf(src);
                            fresh.Add(it);
                        }
                }
                catch (IOException) { }
                Ui(delegate
                {
                    syncing = false;
                    if (opener.Current != null) return;
                    foreach (var i in items.FindAll(delegate (Item o) { return o.Kind == ItemKind.Disc && !live.Exists(delegate (Mounted m) { return m.Root == o.Root && VDisk.Same(m.ImagePath, o.Mount); }); }))
                    {
                        if (!known.Contains(i.Root + "|" + i.Mount)) continue;       // liste alındıktan sonra eklendi
                        string temp = i.Temp;
                        if (temp != null) ThreadPool.QueueUserWorkItem(delegate { Cache.Delete(temp); });
                        Forget(i);
                    }
                    foreach (var i in fresh) if (!items.Exists(delegate (Item o) { return o.Root == i.Root && o.Kind == ItemKind.Disc; })) AddItem(i);
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        // ------------------------------------------------------------------ Kart düğmeleri
        void Act(Item it)
        {
            switch (ItemCard.ActionOf(it))
            {
                case ItemCard.Act.Fix: Forget(it); it.Fix(); break;
                case ItemCard.Act.Setup: case ItemCard.Act.Run: RunSetup(it, it.C.Setups[0]); break;
                case ItemCard.Act.Movie: PlayDisc(it); break;
                case ItemCard.Act.Video: Launch(it.C.MainVideo); break;
                case ItemCard.Act.Song: Launch(it.C.Songs[0]); break;
                case ItemCard.Act.Doc: Launch(it.C.Notes[0]); break;
            }
        }

        void RunSetup(Item it, SetupFile s)
        {
            if (it.Busy != null) return;
            if (s.Warning != "") { ConfirmDialog.Info(this, s.Name, s.Warning); return; }
            if (!File.Exists(s.Path)) { ConfirmDialog.Info(this, s.Name, L.T("Dosya artık yerinde değil. Disk çıkarılmış ya da klasör silinmiş olabilir.", "The file is gone. The disc may have been ejected or the folder deleted.")); return; }
            if (!cfg.ScanFirst || !Defender.Available) { Launch(s.Path); return; }
            it.Busy = L.T("Windows Defender ile taranıyor: ", "Scanning with Windows Defender: ") + s.Name;
            Changed();
            var t = new Thread(delegate ()
            {
                int t0 = Environment.TickCount;
                string what;
                var r = Defender.Scan(s.Path, delegate { return Environment.TickCount - t0 > 90000; }, out what);
                Ui(delegate
                {
                    it.Busy = null;
                    Changed();
                    if (r == Defender.Answer.Threat && !ConfirmDialog.Ask(this, L.T("Windows Defender tehdit buldu", "Windows Defender found a threat"),
                        s.Name + (what == "" ? "" : "\n" + what) + L.T("\n\nBu dosyayı çalıştırmamanı öneririm. Torrent'lerde gerçek virüs sık görülür; \"antivirüsü kapat\" diyen açıklamalar da çoğu zaman bunun içindir.", "\n\nI recommend not running this file. Real malware is common in torrents, and notes telling you to \"turn off your antivirus\" are often there for that reason."),
                        null, L.T("Yine de çalıştır", "Run anyway"), true)) return;
                    Launch(s.Path);
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        void Launch(string path)
        {
            try
            {
                var psi = new ProcessStartInfo(path);
                psi.UseShellExecute = true;
                psi.WorkingDirectory = Path.GetDirectoryName(path);
                using (Process.Start(psi)) { }
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) return;      // UAC'ta "Hayır"
                string m = ex.NativeErrorCode == 225 || ex.NativeErrorCode == 226 ? L.T("Windows Defender bu dosyayı virüs ya da istenmeyen yazılım diye engelledi.", "Windows Defender blocked this file as a virus or unwanted software.")
                         : ex.NativeErrorCode == 1155 ? L.T("Bu dosya türü için kurulu bir program yok.", "No installed program opens this file type.") : ex.Message;
                ConfirmDialog.Info(this, L.T("Açılamadı", "Couldn't open it"), Path.GetFileName(path) + "\n\n" + m);
            }
            catch (FileNotFoundException ex) { ConfirmDialog.Info(this, L.T("Açılamadı", "Couldn't open it"), ex.Message); }
        }

        // DVD/Blu-ray klasörü: VLC varsa menüsüyle, yoksa en büyük video dosyası
        void PlayDisc(Item it)
        {
            string vlc = null;
            foreach (var v in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, v))
                using (var k = b.OpenSubKey(@"SOFTWARE\VideoLAN\VLC"))
                    if (k != null && vlc == null) { vlc = k.GetValue("") as string; if (!File.Exists(vlc ?? "")) vlc = null; }
            bool blu = Directory.Exists(Path.Combine(it.C.Movie, "BDMV"));
            if (vlc != null) try { using (Process.Start(vlc, "\"" + (blu ? "bluray:///" : "dvd:///") + it.C.Movie.Replace('\\', '/') + "\"")) { } return; } catch (Win32Exception) { }
            if (it.C.MainVideo != null) Launch(it.C.MainVideo); else Reveal(it);
        }

        void Reveal(Item it)
        {
            try
            {
                if (it.Kind == ItemKind.File) Process.Start("explorer.exe", "/select,\"" + it.Source + "\"");
                else Process.Start("explorer.exe", "\"" + it.Root + (it.Root.EndsWith("\\") ? "" : "\\") + "\"");
            }
            catch (Win32Exception) { }
        }

        void CardMenu(ItemCard card)
        {
            var it = card.Item;
            var m = DarkMenu.Make(Font);
            for (int i = 1; i < it.C.Setups.Count && i <= 10; i++)
            {
                var s = it.C.Setups[i];
                string rel = it.Root != null && s.Path.StartsWith(it.Root, StringComparison.OrdinalIgnoreCase) ? s.Path.Substring(it.Root.Length).TrimStart('\\') : s.Name;
                DarkMenu.Item(m, (s.Install ? L.T("Kur: ", "Install: ") : L.T("Çalıştır: ", "Run: ")) + rel + (s.Tech == "" ? "" : "  (" + s.Tech + ")"), true, false, delegate { RunSetup(it, s); });
            }
            if (m.Items.Count > 0) DarkMenu.Sep(m);
            int n = 0;
            foreach (var f in it.C.Notes) if (it.Kind != ItemKind.File && n++ < 4) { var f2 = f; DarkMenu.Item(m, L.T("Oku: ", "Read: ") + Path.GetFileName(f), true, false, delegate { OpenNote(f2); }); }
            if (n > 0) DarkMenu.Sep(m);
            if (it.Audio != null) DarkMenu.Item(m, string.Format(L.T("Müzikleri WAV olarak çıkar ({0} parça)", "Extract the music as WAV ({0} tracks)"), it.Audio.Count), it.Busy == null, false, delegate { opener.EnqueueAudio(it); });
            DarkMenu.Item(m, L.T("Hepsini Windows Defender ile tara", "Scan everything with Windows Defender"), Defender.Available && it.Busy == null, false, delegate { ScanAll(it); });
            DarkMenu.Item(m, L.T("Kaynak dosyayı göster", "Show the source file"), File.Exists(it.Source), false, delegate { try { Process.Start("explorer.exe", "/select,\"" + it.Source + "\""); } catch (Win32Exception) { } });
            if (it.Extracted != null && Directory.Exists(it.Extracted))
            {
                if (it.Kind == ItemKind.Disc) DarkMenu.Item(m, L.T("Çıkarılan klasörü aç", "Open the extracted folder"), true, false, delegate { try { Process.Start("explorer.exe", "\"" + it.Extracted + "\""); } catch (Win32Exception) { } });
                DarkMenu.Sep(m);
                DarkMenu.Item(m, L.T("Çıkarılan klasörü sil…", "Delete the extracted folder…"), it.Busy == null, true, delegate { DeleteFolder(it); });
            }
            m.Closed += delegate { BeginInvoke((MethodInvoker)delegate { m.Dispose(); }); };
            m.Show(card.More, new Point(0, card.More.Height + P(4)));
        }

        // .nfo'ya Windows bir şey bağlamaz: Not Defteri ile
        void OpenNote(string f)
        {
            if (Detect.Ext(f) == ".pdf") { Launch(f); return; }
            try { Process.Start("notepad.exe", "\"" + f + "\""); } catch (Win32Exception) { }
        }

        void ScanAll(Item it)
        {
            it.Busy = L.T("Windows Defender ile hepsi taranıyor…", "Scanning everything with Windows Defender…");
            Changed();
            var t = new Thread(delegate ()
            {
                string what;
                var r = Defender.Scan(it.Kind == ItemKind.File ? it.Source : it.Root, null, out what);
                it.Busy = null;
                Changed();
                Ui(delegate
                {
                    if (r == Defender.Answer.Threat) ConfirmDialog.Info(this, L.T("Windows Defender tehdit buldu", "Windows Defender found a threat"), it.Title + "\n" + what + L.T("\n\nBurada hiçbir şeyi çalıştırmamanı öneririm.", "\n\nI recommend not running anything in here."));
                    else if (r == Defender.Answer.Clean) ConfirmDialog.Info(this, L.T("Temiz", "Clean"), it.Title + L.T(": Windows Defender bir tehdit bulmadı.", ": Windows Defender found no threats."));
                    else ConfirmDialog.Info(this, L.T("Taranamadı", "Couldn't scan"), L.T("Windows Defender taramayı tamamlayamadı. Kapalı olabilir ya da başka bir virüs programı kullanıyorsun.", "Windows Defender couldn't finish the scan. It may be off, or you use another antivirus."));
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        void Eject(Item it)
        {
            if (it.Busy != null) return;
            if (it.Kind != ItemKind.Disc) { Forget(it); return; }
            string busy = VDisk.RunningFrom(it.Root);
            if (busy != null && !ConfirmDialog.Ask(this, L.T("Disk kullanılıyor", "The disc is in use"), string.Format(L.T("{0} şu an bu diskten çalışıyor. Şimdi çıkarırsan kurulum yarım kalabilir.", "{0} is running from this disc. Ejecting now may break the setup."), busy), null, L.T("Yine de çıkar", "Eject anyway"), true)) return;
            it.Busy = L.T("Çıkarılıyor…", "Ejecting…");
            Changed();
            var t = new Thread(delegate ()
            {
                int r = it.HardDisk ? VDisk.Elevated("--detach", it.Mount) : VDisk.Detach(it.Mount);
                if (r == 0) Cache.Delete(it.Temp);
                it.Busy = null;
                Ui(delegate
                {
                    if (r == 0) { Forget(it); return; }
                    Changed();
                    if (r != VDisk.ErrCancelled) ConfirmDialog.Info(this, L.T("Çıkarılamadı", "Couldn't eject"), string.Format(L.T("Windows diski bırakmadı (hata {0}). Diskteki açık dosya ve pencereleri kapatıp yeniden dene.", "Windows didn't release the disc (error {0}). Close files and windows open from it and try again."), r));
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        void DeleteFolder(Item it)
        {
            string dir = it.Extracted;
            if (!ConfirmDialog.Ask(this, L.T("Çıkarılan klasör silinsin mi?", "Delete the extracted folder?"), dir + L.T("\n\nGeri Dönüşüm Kutusu'na gider. İndirdiğin asıl arşiv yerinde kalır.", "\n\nIt goes to the Recycle Bin. The archive you downloaded stays where it is."), null, L.T("Sil", "Delete"), true)) return;
            if (it.Kind == ItemKind.Disc && it.Mount != null && it.Mount.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase))
            {
                if (VDisk.IsHardDisk(it.Mount) ? VDisk.Elevated("--detach", it.Mount) != 0 : VDisk.Detach(it.Mount) != 0) { ConfirmDialog.Info(this, L.T("Silinemedi", "Couldn't delete"), L.T("Önce diski çıkar.", "Eject the disc first.")); return; }
            }
            try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(dir, Microsoft.VisualBasic.FileIO.UIOption.AllDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
            catch (OperationCanceledException) { return; }
            catch (IOException ex) { ConfirmDialog.Info(this, L.T("Silinemedi", "Couldn't delete"), ex.Message); return; }
            Cache.Delete(it.Temp);
            Forget(it);
        }

        // ------------------------------------------------------------------ Dosya türleri
        void Associate(string id, bool on)
        {
            try { Assoc.Turn(id, on); }
            catch (UnauthorizedAccessException) { ConfirmDialog.Info(this, L.T("Ayarlanamadı", "Couldn't set it"), L.T("Windows kayıt defterine yazma izni vermedi.", "Windows didn't allow writing to the registry.")); }
            if (on)
            {
                var b = Assoc.Blocked(id);
                if (b.Count > 0 && ConfirmDialog.Choose(this, L.T("Bazı türler başka programa bağlı", "Some types belong to another program"),
                    string.Join(", ", b.ToArray()) + L.T("\n\nBunlar için daha önce Windows'ta başka bir program seçmişsin; Windows bunu yalnızca senin değiştirmene izin veriyor. Açılacak sayfada Broken Opener'ı seç.", "\n\nYou chose another program for these in Windows before, and Windows only lets you change that yourself. Pick Broken Opener on the page that opens."),
                    L.T("Ayarları aç", "Open settings"), L.T("Böyle kalsın", "Leave as is")))
                    try { Process.Start("ms-settings:defaultapps?registeredAppUser=BrokenOpener"); } catch (Win32Exception) { }
            }
            tglDisc.Checked = Assoc.IsOn(Assoc.Disc);
            tglArchive.Checked = Assoc.IsOn(Assoc.Archive);
        }
    }
}
