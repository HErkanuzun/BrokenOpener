using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BrokenOpener
{
    // Koyu temalı onay penceresi. word verilirse kullanıcının o kelimeyi yazması gerekir.
    class ConfirmDialog : Form, ISurface
    {
        readonly TitleBar titleBar = new TitleBar();
        protected override void WndProc(ref Message m) { if (!Frame.Handle(this, ref m, titleBar.Height)) base.WndProc(ref m); }
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); titleBar.Invalidate(); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); titleBar.Invalidate(); }
        public void PaintSurface(Graphics g, Rectangle r) { Glass.Backdrop(g, ClientSize, Point.Empty, r); }
        protected override void OnPaintBackground(PaintEventArgs e) { PaintSurface(e.Graphics, e.ClipRectangle); }
        protected override void OnControlAdded(ControlEventArgs e) { base.OnControlAdded(e); Glass.SeeThrough(e.Control); }
        readonly TextBox input;
        readonly FlatButton ok;

        public ConfirmDialog(string title, string body, string word, string okText, bool danger, string cancelText = null)
        {
            Text = AppInfo.Name;
            Icon = Theme.AppIcon(32);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.None;
            int w = Theme.P(500), pad = Theme.P(24), y = titleBar.Height + Theme.P(4);
            titleBar.MinMax = false;
            titleBar.Dock = DockStyle.Top;
            Controls.Add(titleBar);
            DoubleBuffered = true;

            var t = new Label();
            t.Text = title;
            t.Font = new Font(Font.FontFamily, 13f, FontStyle.Bold);
            t.ForeColor = danger ? Theme.Danger : Theme.Text;
            t.SetBounds(pad, y, w - pad * 2, Theme.P(30));
            Controls.Add(t);
            y += Theme.P(38);

            var b = new Label();
            b.Text = body;
            b.ForeColor = Theme.Text;
            using (var g = CreateGraphics())
                b.SetBounds(pad, y, w - pad * 2, (int)Math.Ceiling(g.MeasureString(body, Font, w - pad * 2).Height) + Theme.P(4));
            Controls.Add(b);
            y = b.Bottom + Theme.P(14);

            if (!string.IsNullOrEmpty(word))
            {
                var hint = new Label();
                hint.Text = L.T("Onaylamak için büyük harflerle şunu yaz: ", "To confirm, type this in capitals: ") + word;
                hint.ForeColor = Theme.Sub;
                hint.SetBounds(pad, y, w - pad * 2, Theme.P(22));
                Controls.Add(hint);
                y += Theme.P(26);
                input = new TextBox();
                input.BorderStyle = BorderStyle.FixedSingle;
                input.BackColor = Theme.Field;
                input.ForeColor = Theme.Text;
                input.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
                input.SetBounds(pad, y, w - pad * 2, Theme.P(30));
                input.TextChanged += delegate { ok.Enabled = input.Text.Trim() == word; };
                Controls.Add(input);
                y = input.Bottom + Theme.P(18);
            }

            var cancel = new FlatButton(cancelText ?? L.T("Vazgeç", "Cancel"), BtnKind.Secondary);
            cancel.Font = Font;
            cancel.SetBounds(w - pad - Theme.P(300) - Theme.P(10), y, Theme.P(150), Theme.P(40));
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);

            ok = new FlatButton(okText, BtnKind.Primary);
            ok.Font = Font;
            ok.SetBounds(w - pad - Theme.P(150), y, Theme.P(150), Theme.P(40));
            ok.Enabled = string.IsNullOrEmpty(word);
            ok.Click += delegate { if (ok.Enabled) { DialogResult = DialogResult.OK; Close(); } };
            Controls.Add(ok);
            y += Theme.P(40) + pad;

            ClientSize = new Size(w, y);
            CancelButton = null;
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Frame.Apply(this); }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (input != null) input.Focus();
        }

        protected override bool ProcessDialogKey(Keys k)
        {
            if (k == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessDialogKey(k);
        }

        public static bool Ask(IWin32Window owner, string title, string body, string word, string okText, bool danger)
        {
            using (var d = new ConfirmDialog(title, body, word, okText, danger)) return d.ShowDialog(owner) == DialogResult.OK;
        }

        /// <summary>İki seçenekli soru; her iki düğmenin de kendi adı var. true: okText seçildi.</summary>
        public static bool Choose(IWin32Window owner, string title, string body, string okText, string otherText)
        {
            using (var d = new ConfirmDialog(title, body, null, okText, false, otherText)) return d.ShowDialog(owner) == DialogResult.OK;
        }

        public static void Info(IWin32Window owner, string title, string body)
        {
            using (var d = new ConfirmDialog(title, body, null, L.T("Tamam", "OK"), false))
            {
                foreach (Control c in d.Controls)
                    if (c is FlatButton && ((FlatButton)c).Kind == BtnKind.Secondary) c.Visible = false;
                d.ShowDialog(owner);
            }
        }
    }
}

namespace BrokenOpener
{
    // ------------------------------------------------------------------ Koyu temalı küçük pencere tabanı
    class DarkDialog : Form, ISurface
    {
        protected readonly TitleBar titleBar = new TitleBar();
        protected override void WndProc(ref Message m) { if (!Frame.Handle(this, ref m, titleBar.Height)) base.WndProc(ref m); }
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); titleBar.Invalidate(); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); titleBar.Invalidate(); }
        public void PaintSurface(Graphics g, Rectangle r) { Glass.Backdrop(g, ClientSize, Point.Empty, r); }
        protected override void OnPaintBackground(PaintEventArgs e) { PaintSurface(e.Graphics, e.ClipRectangle); }
        protected override void OnControlAdded(ControlEventArgs e) { base.OnControlAdded(e); Glass.SeeThrough(e.Control); }
        protected int W, Pad, Y;

        public DarkDialog(int width)
        {
            Text = AppInfo.Name;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.None;
            Icon = Theme.AppIcon(32);
            W = Theme.P(width);
            Pad = Theme.P(26);
            DoubleBuffered = true;
            titleBar.MinMax = false;
            titleBar.Dock = DockStyle.Top;
            Controls.Add(titleBar);
            Y = titleBar.Height + Theme.P(4);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Frame.Apply(this); }

        protected override bool ProcessDialogKey(Keys k)
        {
            if (k == Keys.Escape) { Close(); return true; }
            return base.ProcessDialogKey(k);
        }

        protected Label AddLabel(string text, Font f, Color c, int x, int width)
        {
            var l = new Label();
            l.Text = text;
            l.Font = f;
            l.ForeColor = c;
            l.BackColor = Color.Transparent;
            l.UseCompatibleTextRendering = true;
            using (var g = CreateGraphics())
                l.SetBounds(x, Y, width, (int)Math.Ceiling(g.MeasureString(text, f, width).Height) + Theme.P(2));
            Controls.Add(l);
            Y = l.Bottom;
            return l;
        }

        protected void Header(string title, string sub)
        {
            var logo = new PictureBox();
            logo.SizeMode = PictureBoxSizeMode.Zoom;
            logo.Image = Theme.Logo();
            logo.SetBounds(Pad, Y, Theme.P(52), Theme.P(52));
            Controls.Add(logo);
            int tx = Pad + Theme.P(66);
            int y0 = Y;
            Y = y0 + Theme.P(2);
            AddLabel(title, new Font(Font.FontFamily, 14f, FontStyle.Bold), Theme.Text, tx, W - tx - Pad);
            AddLabel(sub, Font, Theme.Sub, tx, W - tx - Pad);
            Y = Math.Max(Y, y0 + Theme.P(52)) + Theme.P(18);
        }
    }

    // ------------------------------------------------------------------ Hakkında
    class AboutDialog : DarkDialog
    {
        readonly Label lblUpdate;
        readonly FlatButton btnUpdate;
        string newUrl;

        public AboutDialog() : base(500)
        {
            Header(AppInfo.Name, L.T("Sürüm ", "Version ") + AppInfo.Full);
            AddLabel(L.T("Disk kalıplarını, arşivleri ve sanal diskleri açar, içindeki kurulumu bulur. Ücretsiz, kayıtsız, reklamsız. Sanal sürücü için Windows'un kendi motorunu kullanır.",
                         "Opens disc images, archives and virtual disks, and finds the setup inside. Free, no sign-up, no ads. Uses Windows' own engine for virtual drives."), Font, Theme.Text, Pad, W - Pad * 2);
            Y += Theme.P(10);
            AddLabel(L.T("Arşiv motoru: 7-Zip 26.06 © Igor Pavlov (GNU LGPL + unRAR kısıtlaması, 7-zip.org). Lisansı programın yanındaki 7zip klasöründe.",
                         "Archive engine: 7-Zip 26.06 © Igor Pavlov (GNU LGPL + unRAR restriction, 7-zip.org). Its license is in the 7zip folder next to the program."), new Font(Font.FontFamily, 8.5f), Theme.Sub, Pad, W - Pad * 2);
            Y += Theme.P(12);
            AddLabel("Copyright © 2026 HErkanuzun · MIT License", Font, Theme.Sub, Pad, W - Pad * 2);
            Y += Theme.P(4);

            var link = new LinkLabel();
            link.Text = AppInfo.Repo.Replace("https://", "");
            link.LinkColor = Theme.Accent;
            link.ActiveLinkColor = Theme.AccentHover;
            link.VisitedLinkColor = Theme.Accent;
            link.BackColor = Color.Transparent;
            link.AutoSize = true;
            link.Location = new Point(Pad, Y);
            link.LinkClicked += delegate { Open(AppInfo.Repo); };
            Controls.Add(link);
            Y += Theme.P(32);

            AddLabel(L.T("Veriler: ", "Data: ") + System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BrokenOpener"),
                     new Font(Font.FontFamily, 8.5f), Theme.Sub, Pad, W - Pad * 2);
            Y += Theme.P(18);

            lblUpdate = AddLabel(" ", Font, Theme.Sub, Pad, W - Pad * 2);
            Y += Theme.P(10);

            btnUpdate = new FlatButton(L.T("Güncellemeleri denetle", "Check for updates"), BtnKind.Secondary);
            btnUpdate.Font = Font;
            btnUpdate.SetBounds(Pad, Y, Theme.P(210), Theme.P(40));
            btnUpdate.Click += delegate { CheckUpdate(); };
            Controls.Add(btnUpdate);

            var ok = new FlatButton(L.T("Kapat", "Close"), BtnKind.Primary);
            ok.Font = Font;
            ok.SetBounds(W - Pad - Theme.P(130), Y, Theme.P(130), Theme.P(40));
            ok.Click += delegate { Close(); };
            Controls.Add(ok);
            Y += Theme.P(40) + Pad;
            ClientSize = new Size(W, Y);
        }

        static void Open(string url)
        {
            try { System.Diagnostics.Process.Start(url); } catch { }
        }

        // Sadece kullanıcı isteyince GitHub'daki son sürüme bakılır
        void CheckUpdate()
        {
            if (newUrl != null) { Open(newUrl); return; }
            btnUpdate.Enabled = false;
            lblUpdate.ForeColor = Theme.Sub;
            lblUpdate.Text = L.T("Denetleniyor…", "Checking…");
            var t = new System.Threading.Thread(delegate ()
            {
                string tag = null, err = null;
                try { tag = Updates.LatestTag(); }
                catch (Exception ex) { err = ex.Message; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        btnUpdate.Enabled = true;
                        if (err != null || tag == null)
                        {
                            lblUpdate.Text = L.T("Denetlenemedi. İnternet bağlantısını kontrol et ya da GitHub sayfasına bak.", "Couldn't check. Check your connection or visit the GitHub page.");
                            return;
                        }
                        if (Updates.IsNewer(tag, AppInfo.Version))
                        {
                            lblUpdate.ForeColor = Theme.Accent;
                            lblUpdate.Text = L.T("Yeni sürüm var: ", "A new version is available: ") + tag;
                            newUrl = AppInfo.Repo + "/releases/tag/" + tag;
                            btnUpdate.Text = L.T("İndirme sayfasını aç", "Open download page");
                        }
                        else lblUpdate.Text = L.T("En son sürümü kullanıyorsun.", "You're on the latest version.");
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }
    }

    static class Updates
    {
        public static string LatestTag()
        {
            System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072;   // TLS 1.2
            var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(AppInfo.Repo.Replace("https://github.com/", "https://api.github.com/repos/") + (AppInfo.Channel == "stable" ? "/releases/latest" : "/releases?per_page=1"));      // "latest" ön sürümleri saymaz
            req.UserAgent = "BrokenOpener/" + AppInfo.Version;
            req.Accept = "application/vnd.github+json";
            req.Timeout = 10000;
            using (var resp = req.GetResponse())
            using (var rd = new System.IO.StreamReader(resp.GetResponseStream()))
            {
                var m = System.Text.RegularExpressions.Regex.Match(rd.ReadToEnd(), "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                return m.Success ? m.Groups[1].Value : null;
            }
        }

        public static bool IsNewer(string tag, string mine)
        {
            Version a, b;
            if (!Version.TryParse(Norm(tag), out a) || !Version.TryParse(Norm(mine), out b)) return false;
            return a > b;
        }

        static string Norm(string v)
        {
            v = v.Trim().TrimStart('v', 'V');
            int i = v.IndexOfAny(new[] { '-', ' ', '+' });
            if (i > 0) v = v.Substring(0, i);
            if (v.IndexOf('.') < 0) v += ".0";
            return v;
        }
    }

    // ------------------------------------------------------------------ Arşiv parolası
    class PasswordDialog : DarkDialog
    {
        readonly TextField field = new TextField();
        public string Value { get { return field.Box.Text; } }

        public PasswordDialog(string file, bool wrong) : base(500)
        {
            AddLabel(L.T("Bu arşiv parolalı", "This archive has a password"), new Font(Font.FontFamily, 13f, FontStyle.Bold), Theme.Text, Pad, W - Pad * 2);
            Y += Theme.P(8);
            AddLabel(file, Font, Theme.Sub, Pad, W - Pad * 2);
            Y += Theme.P(8);
            AddLabel(wrong ? L.T("Bu parola açmadı. Büyük/küçük harfe ve boşluklara dikkat et.", "That password didn't work. Check capitals and spaces.")
                           : L.T("Parola çoğu zaman indirdiğin sayfada ya da yanındaki .txt/.nfo dosyasında yazar. Girdiğin parola hatırlanır ve sonraki arşivlerde kendiliğinden denenir.",
                                 "The password is usually on the page you downloaded from or in a .txt/.nfo file next to it. It's remembered and tried automatically on later archives."),
                Font, wrong ? Theme.Warn : Theme.Text, Pad, W - Pad * 2);
            Y += Theme.P(14);
            field.Font = new Font("Segoe UI", 11f);
            field.SetBounds(Pad, Y, W - Pad * 2, Theme.P(42));
            Controls.Add(field);
            Y = field.Bottom + Theme.P(18);
            var ok = new FlatButton(L.T("Aç", "Open"), BtnKind.Primary);
            ok.Font = Font;
            ok.SetBounds(W - Pad - Theme.P(150), Y, Theme.P(150), Theme.P(40));
            ok.Click += delegate { Done(); };
            Controls.Add(ok);
            var no = new FlatButton(L.T("Vazgeç", "Cancel"), BtnKind.Secondary);
            no.Font = Font;
            no.SetBounds(W - Pad - Theme.P(310), Y, Theme.P(150), Theme.P(40));
            no.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(no);
            Y += Theme.P(40) + Pad;
            ClientSize = new Size(W, Y);
        }

        void Done() { if (Value == "") return; DialogResult = DialogResult.OK; Close(); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); field.Box.Focus(); }
        protected override bool ProcessDialogKey(Keys k) { if (k == Keys.Enter) { Done(); return true; } return base.ProcessDialogKey(k); }
    }

    // ------------------------------------------------------------------ Windows'un klasör seçme penceresi
    static class Dialogs
    {
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialogRCW { }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint n, IntPtr specs); void SetFileTypeIndex(uint i); void GetFileTypeIndex(out uint i);
            void Advise(IntPtr events, out uint cookie); void Unadvise(uint cookie);
            void SetOptions(uint o); void GetOptions(out uint o);
            void SetDefaultFolder(IShellItem i); void SetFolder(IShellItem i); void GetFolder(out IShellItem i); void GetCurrentSelection(out IShellItem i);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string s); void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string s);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string s); void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string s); void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetResult(out IShellItem i);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv); void GetParent(out IShellItem i);
            void GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, out IShellItem item);

        /// <summary>null: vazgeçildi.</summary>
        public static string PickFolder(IWin32Window owner, string start)
        {
            var d = (IFileDialog)new FileOpenDialogRCW();
            uint o;
            d.GetOptions(out o);
            d.SetOptions(o | 0x20 | 0x40);      // klasör seç, sadece dosya sistemi
            d.SetTitle(L.T("Nereye çıkarılsın?", "Extract to where?"));
            try
            {
                IShellItem s;
                var iid = typeof(IShellItem).GUID;
                SHCreateItemFromParsingName(start, IntPtr.Zero, ref iid, out s);
                d.SetFolder(s);
            }
            catch { }
            if (d.Show(owner == null ? (Form.ActiveForm == null ? IntPtr.Zero : Form.ActiveForm.Handle) : owner.Handle) != 0) return null;
            IShellItem r;
            d.GetResult(out r);
            string path;
            r.GetDisplayName(0x80058000, out path);
            return path;
        }
    }
}
