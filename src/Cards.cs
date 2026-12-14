using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace BrokenOpener
{
    // ------------------------------------------------------------------ Bırakma alanı / süren iş
    /// <summary>Boştayken "dosyayı buraya bırak"; iş sürerken adı, adımı, ilerlemesi ve Vazgeç düğmesi.</summary>
    class DropZone : Ctl
    {
        public readonly FlatButton Pick, Peek, Cancel;
        Job job;
        int waiting;
        bool over;

        public DropZone(Font f)
        {
            Font = f;
            Cursor = Cursors.Default;
            Pick = Child(new FlatButton(L.T("Dosya seç", "Choose a file"), BtnKind.Primary));
            Peek = Child(new FlatButton(L.T("Arşivin içine bak", "Look inside an archive"), BtnKind.Secondary));
            Cancel = Child(new FlatButton(L.T("Vazgeç", "Cancel"), BtnKind.Secondary));
            Cancel.Visible = false;
        }

        FlatButton Child(FlatButton b) { b.Font = Font; Controls.Add(b); return b; }

        public bool Over { get { return over; } set { if (over == value) return; over = value; Invalidate(); } }

        public void Show(Job j, int wait)
        {
            bool was = job != null;
            job = j;
            waiting = wait;
            if (was != (j != null))
            {
                Pick.Visible = Peek.Visible = j == null;
                Cancel.Visible = j != null;
                Arrange();
            }
            Invalidate();
        }

        static int P(float v) { return Theme.P(v); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }

        void Arrange()
        {
            int h = P(40), y = Height - P(26) - h, a = P(150), b = P(190);
            Pick.SetBounds(Width / 2 - (a + b + P(10)) / 2, y, a, h);
            Peek.SetBounds(Pick.Right + P(10), y, b, h);
            Cancel.SetBounds(Width - P(24) - P(120), (Height - h) / 2, P(120), h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Theme.Prep(e, this);
            var r = new RectangleF(1, 1, Width - 2.5f, Height - 2.5f);
            Glass.Card(g, r, P(18), over ? Theme.Accent : Color.Empty);
            if (job == null)
            {
                using (var p = Theme.Round(new RectangleF(r.X + P(8), r.Y + P(8), r.Width - P(16), r.Height - P(16)), P(13)))
                using (var pen = new Pen(over ? Theme.Accent : Color.FromArgb(70, 255, 255, 255), P(1.6f))) { pen.DashStyle = DashStyle.Dash; g.DrawPath(pen, p); }
                Art.Open(g, new RectangleF(Width / 2f - P(26), P(24), P(52), P(52)));
                using (var bold = new Font(Font.FontFamily, 13f, FontStyle.Bold))
                    Theme.Draw(g, over ? L.T("Bırak, gerisini ben hallederim", "Drop it, I'll do the rest") : L.T("İndirdiğin dosyayı buraya bırak", "Drop your download here"), bold,
                        new RectangleF(P(16), P(82), Width - P(32), P(28)), Theme.Text, StringAlignment.Center, StringAlignment.Center, false);
                Theme.Draw(g, "ISO · BIN/CUE · MDF · NRG · IMG · RAR · 7z · ZIP · TAR · VHD · EXE · MSI …", Font,
                    new RectangleF(P(16), P(110), Width - P(32), P(22)), Theme.Sub, StringAlignment.Center, StringAlignment.Center, false);
                return;
            }
            float x = P(26), w = Cancel.Left - P(20) - x, cy = Height / 2f;
            using (var bold = new Font(Font.FontFamily, 13f, FontStyle.Bold))
                Theme.Draw(g, job.Title, bold, new RectangleF(x, cy - P(44), w, P(28)), Theme.Text, StringAlignment.Near, StringAlignment.Center, false);
            string s = job.Cancel ? L.T("Durduruluyor…", "Stopping…") : job.Step;
            double pr = job.Progress;
            if (pr >= 0 && !job.Cancel) s += "  " + (int)(pr * 100) + "%";
            if (waiting > 0) s += string.Format(L.T("   ·   {0} dosya sırada", "   ·   {0} more waiting"), waiting);
            Theme.Draw(g, s, Font, new RectangleF(x, cy - P(15), w, P(24)), Theme.Accent, StringAlignment.Near, StringAlignment.Center, false);
            Progress(g, new RectangleF(x + P(2), cy + P(20), w - P(4), P(6)), pr);
        }

        public static void Progress(Graphics g, RectangleF bar, double p)
        {
            Theme.Fill(g, bar, bar.Height / 2, Theme.Field);
            if (p >= 0) { if (p > 0) Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * (float)p), bar.Height), bar.Height / 2, Theme.Accent); return; }
            float seg = bar.Width * 0.25f, pos = (float)((Environment.TickCount & 0x7FFFFFFF) % 1600 / 1600.0) * (bar.Width + seg) - seg;
            float a = Math.Max(bar.X, bar.X + pos), b = Math.Min(bar.Right, bar.X + pos + seg);
            if (b > a) Theme.Fill(g, new RectangleF(a, bar.Y, b - a, bar.Height), bar.Height / 2, Theme.Accent);
        }
    }

    // ------------------------------------------------------------------ Çizimler
    static class Art
    {
        static int P(float v) { return Theme.P(v); }

        // Kutudan çıkan ok
        public static void Open(Graphics g, RectangleF r)
        {
            using (var pen = new Pen(Theme.Accent, r.Width * 0.075f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                float x = r.X, y = r.Y, w = r.Width, h = r.Height;
                g.DrawLines(pen, new[] { new PointF(x + w * 0.10f, y + h * 0.55f), new PointF(x + w * 0.10f, y + h * 0.90f), new PointF(x + w * 0.90f, y + h * 0.90f), new PointF(x + w * 0.90f, y + h * 0.55f) });
                g.DrawLine(pen, x + w * 0.5f, y + h * 0.08f, x + w * 0.5f, y + h * 0.62f);
                g.DrawLines(pen, new[] { new PointF(x + w * 0.29f, y + h * 0.42f), new PointF(x + w * 0.5f, y + h * 0.64f), new PointF(x + w * 0.71f, y + h * 0.42f) });
            }
        }

        // Disk: turkuaz, ortası delik; sürücü harfi rozeti
        public static void Disc(Graphics g, RectangleF r, string letter, Font f)
        {
            using (var b = new LinearGradientBrush(r, Glass.AccentHi, Color.FromArgb(28, 140, 126), 60f)) g.FillEllipse(b, r);
            using (var b = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) { g.FillPie(b, r.X, r.Y, r.Width, r.Height, 200, 28); g.FillPie(b, r.X, r.Y, r.Width, r.Height, 20, 28); }
            float c = r.Width * 0.34f;
            using (var b = new SolidBrush(Color.FromArgb(120, 10, 30, 28))) g.FillEllipse(b, r.X + (r.Width - c) / 2, r.Y + (r.Height - c) / 2, c, c);
            c = r.Width * 0.15f;
            using (var b = new SolidBrush(Color.FromArgb(24, 28, 34))) g.FillEllipse(b, r.X + (r.Width - c) / 2, r.Y + (r.Height - c) / 2, c, c);
            if (letter != "") Badge(g, r, letter, f);
        }

        public static void Badge(Graphics g, RectangleF r, string s, Font f)
        {
            using (var bold = new Font(f.FontFamily, 9f, FontStyle.Bold))
            {
                var m = g.MeasureString(s, bold);
                var b = new RectangleF(r.Right - m.Width * 0.75f, r.Bottom - m.Height * 0.95f, m.Width + P(6), m.Height + P(2));
                Theme.Fill(g, b, b.Height / 2, Color.FromArgb(24, 28, 34));
                Theme.Stroke(g, b, b.Height / 2, Theme.Accent, P(1.5f));
                Theme.Draw(g, s, bold, b, Theme.Text, StringAlignment.Center, StringAlignment.Center, false);
            }
        }

        public static void Folder(Graphics g, RectangleF r)
        {
            using (var p = new GraphicsPath())
            {
                float x = r.X, y = r.Y + r.Height * 0.14f, w = r.Width, h = r.Height * 0.72f;
                p.AddLines(new[] { new PointF(x, y + h), new PointF(x, y), new PointF(x + w * 0.36f, y), new PointF(x + w * 0.46f, y + h * 0.16f), new PointF(x + w, y + h * 0.16f), new PointF(x + w, y + h) });
                p.CloseFigure();
                using (var b = new SolidBrush(Color.FromArgb(28, 140, 126))) g.FillPath(b, p);
                var front = new RectangleF(x, y + h * 0.30f, w, h * 0.70f);
                using (var b = new LinearGradientBrush(front, Glass.AccentHi, Theme.Accent, 90f)) using (var q = Theme.Round(front, P(4))) g.FillPath(b, q);
            }
        }

        public static void Page(Graphics g, RectangleF r, string ext, Font f, Color c)
        {
            var p = new RectangleF(r.X + r.Width * 0.14f, r.Y, r.Width * 0.72f, r.Height);
            Theme.Fill(g, p, P(7), Theme.Field);
            Theme.Stroke(g, p, P(7), c, P(1.6f));
            using (var bold = new Font(f.FontFamily, ext.Length > 4 ? 7.5f : 9f, FontStyle.Bold))
                Theme.Draw(g, ext, bold, p, c, StringAlignment.Center, StringAlignment.Center, false);
        }

        public static void Warn(Graphics g, RectangleF r)
        {
            using (var p = new GraphicsPath())
            {
                p.AddPolygon(new[] { new PointF(r.X + r.Width / 2, r.Y + r.Height * 0.1f), new PointF(r.Right - r.Width * 0.04f, r.Bottom - r.Height * 0.1f), new PointF(r.X + r.Width * 0.04f, r.Bottom - r.Height * 0.1f) });
                using (var b = new SolidBrush(Color.FromArgb(50, Theme.Warn))) g.FillPath(b, p);
                using (var pen = new Pen(Theme.Warn, P(2.4f))) { pen.LineJoin = LineJoin.Round; g.DrawPath(pen, p); }
            }
            using (var pen = new Pen(Theme.Warn, P(3.4f))) { pen.StartCap = pen.EndCap = LineCap.Round; g.DrawLine(pen, r.X + r.Width / 2, r.Y + r.Height * 0.40f, r.X + r.Width / 2, r.Y + r.Height * 0.60f); g.DrawLine(pen, r.X + r.Width / 2, r.Y + r.Height * 0.75f, r.X + r.Width / 2, r.Y + r.Height * 0.755f); }
        }
    }

    // ------------------------------------------------------------------ Açılan şeyin kartı
    class ItemCard : Ctl
    {
        public readonly Item Item;
        public readonly FlatButton Main, Look, More, Off;
        readonly Font bold, small, btnBold;

        public ItemCard(Item it, Font f)
        {
            Item = it;
            Font = f;
            Cursor = Cursors.Default;
            bold = new Font(f.FontFamily, 12f, FontStyle.Bold);
            small = new Font(f.FontFamily, 8.5f);
            btnBold = new Font(f, FontStyle.Bold);
            Main = Child(new FlatButton("", BtnKind.Primary));
            Look = Child(new FlatButton(L.T("Klasörü aç", "Open folder"), BtnKind.Secondary));
            More = Child(new FlatButton("•••", BtnKind.Ghost));
            Off = Child(new FlatButton(it.Kind == ItemKind.Disc ? L.T("Diski çıkar", "Eject") : L.T("Kapat", "Dismiss"), BtnKind.Ghost));
            Sync();
        }

        FlatButton Child(FlatButton b) { b.Font = Font; Controls.Add(b); return b; }

        protected override void Dispose(bool d)
        {
            if (d) { bold.Dispose(); small.Dispose(); btnBold.Dispose(); }
            base.Dispose(d);
        }

        static int P(float v) { return Theme.P(v); }

        // ------------------------------------------------------------------ Ne yapılabilir?
        public enum Act { None, Setup, Run, Movie, Video, Song, Doc, Fix }

        public static Act ActionOf(Item i)
        {
            if (i.Kind == ItemKind.Problem) return i.Fix == null ? Act.None : Act.Fix;
            if (i.C.HasInstaller) return Act.Setup;
            if (i.C.Movie != null) return Act.Movie;
            if (i.C.MainVideo != null && (i.C.Setups.Count == 0 || Len(i.C.MainVideo) > 200L << 20)) return Act.Video;
            if (i.C.Setups.Count > 0) return i.C.Setups[0].Install ? Act.Setup : Act.Run;
            if (i.C.Songs.Count > 0) return Act.Song;
            if (i.Kind == ItemKind.File && i.C.Notes.Count > 0) return Act.Doc;
            return Act.None;
        }

        static long Len(string p) { try { return new FileInfo(p).Length; } catch { return 0; } }

        public void Sync()
        {
            switch (ActionOf(Item))
            {
                case Act.Setup: Main.Text = L.T("Kur", "Install"); break;
                case Act.Run: Main.Text = L.T("Çalıştır", "Run"); break;
                case Act.Movie: case Act.Video: Main.Text = L.T("Oynat", "Play"); break;
                case Act.Song: Main.Text = L.T("Dinle", "Listen"); break;
                case Act.Doc: Main.Text = L.T("Aç", "Open"); break;
                case Act.Fix: Main.Text = Item.FixText; break;
                default: Main.Visible = false; break;
            }
            Look.Visible = Item.Root != null;
            More.Visible = Item.Kind != ItemKind.Problem;
            if (!Main.Visible) Look.Kind = BtnKind.Primary;
            Main.Enabled = Off.Enabled = Item.Busy == null;
            Arrange();
            Invalidate();
        }

        bool Stacked { get { return Width < P(800); } }

        int Arrange()
        {
            int h = P(38), x = Width - P(18), total = 0;
            int y = Stacked ? Height - h - P(14) : (Height - h) / 2;
            using (var g = CreateGraphics())
                foreach (var b in new[] { Main, Look, More, Off })
                {
                    if (!b.Visible) continue;
                    int w = b == More ? P(48) : Math.Max(P(b == Main ? 110 : 84), (int)g.MeasureString(b.Text, b.Kind == BtnKind.Primary ? btnBold : Font).Width + P(30));
                    x -= w;
                    b.SetBounds(x, y, w, h);
                    x -= P(8);
                    total += w + P(8);
                }
            return total;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); if (Main != null) Arrange(); }

        // ------------------------------------------------------------------ Metinler
        string Line1()
        {
            var i = Item;
            if (i.Kind == ItemKind.Problem) return Path.GetDirectoryName(i.Source) ?? "";
            string s = i.TypeName;
            if (i.Size > 0) s += " · " + Fmt.Size(i.Size);
            if (i.Kind == ItemKind.Disc) s += " · " + Path.GetFileName(i.Source);
            else if (i.Root != null) s += " · " + i.Root;
            return s;
        }

        string Line2(out Color c)
        {
            var i = Item;
            c = Theme.Sub;
            if (i.Busy != null) { c = Theme.Accent; return i.Busy; }
            switch (ActionOf(i))
            {
                case Act.Setup:
                case Act.Run:
                    var s = i.C.Setups[0];
                    c = s.Warning != "" ? Theme.Warn : Theme.Ok;
                    string t = (s.Install ? L.T("Kurulum: ", "Setup: ") : L.T("Program: ", "Program: ")) + s.Name;
                    if (s.Tech != "") t += " · " + s.Tech;
                    if (s.Warning == "" && Detect.Ext(s.Path) != ".msu") t += s.ToCheck ? L.T(" · imza denetleniyor…", " · checking signature…") : s.Signer == null ? L.T(" · imzasız", " · unsigned") : s.Signer == "" ? L.T(" · imzası geçersiz", " · invalid signature") : L.T(" · imzalayan ", " · signed by ") + s.Signer;
                    int more = i.C.Setups.Count - 1;
                    if (more > 0) t += string.Format(L.T(" · {0} program daha (•••)", " · {0} more (•••)"), more);
                    return t;
                case Act.Movie: c = Theme.Ok; return L.T("Film diski (DVD / Blu-ray)", "Movie disc (DVD / Blu-ray)");
                case Act.Video: c = Theme.Ok; return "Video: " + Path.GetFileName(i.C.MainVideo) + (i.C.Videos.Count > 1 ? string.Format(L.T(" · {0} video daha", " · {0} more videos"), i.C.Videos.Count - 1) : "");
                case Act.Song: c = Theme.Ok; return i.C.Songs.Count == 1 ? Path.GetFileName(i.C.Songs[0]) : string.Format(L.T("{0} müzik dosyası", "{0} music files"), i.C.Songs.Count);
                case Act.Doc: return "";
                default: return string.Format(L.T("{0} dosya · içinde kurulum yok, klasörden kullanabilirsin", "{0} files · no setup inside, use them from the folder"), i.C.Files);
            }
        }

        string Note()
        {
            if (Item.Note != "") return Item.Note;
            if (Item.C.Setups.Count > 0 && ActionOf(Item) <= Act.Run) return Item.C.Setups[0].Warning;
            return "";
        }

        string AudioNote() { return Item.Audio == null ? "" : string.Format(L.T("Diskte {0} müzik parçası da var; sanal sürücüde çalmazlar, ••• menüsünden WAV olarak çıkarabilirsin.", "The disc also has {0} music tracks; they can't play from a virtual drive, but ••• can extract them as WAV."), Item.Audio.Count); }

        public int Measure(int width)
        {
            Width = width;
            float tw = TextW();
            using (var g = CreateGraphics())
            {
                float h = P(16) + bold.Height + P(4) + Font.Height + P(6);
                Color c;
                string l2 = Item.Kind == ItemKind.Problem ? "" : Line2(out c);
                if (l2 != "") h += g.MeasureString(l2, Font, (int)tw - P(16)).Height + P(4);
                foreach (var n in new[] { Note(), AudioNote() }) if (n != "") h += g.MeasureString(n, Font, (int)tw).Height + P(4);
                h += P(14);
                h = Math.Max(h, P(104));
                if (Stacked) h += P(48);
                return (int)Math.Ceiling(h);
            }
        }

        float TextW() { return Stacked ? Width - P(108) - P(18) : Math.Max(P(200), Width - P(108) - Arrange() - P(26)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Theme.Prep(e, this);
            var i = Item;
            bool bad = i.Kind == ItemKind.Problem;
            Glass.Card(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), P(14), bad ? Theme.Warn : Color.Empty);

            float ih = Stacked ? Height - P(48) : Height;
            var ic = new RectangleF(P(26), (ih - P(54)) / 2f, P(54), P(54));
            if (bad) Art.Warn(g, ic);
            else if (i.Kind == ItemKind.Disc) Art.Disc(g, ic, i.Root.TrimEnd('\\'), Font);
            else if (i.Kind == ItemKind.Folder) Art.Folder(g, ic);
            else Art.Page(g, ic, Detect.Ext(i.Source).TrimStart('.').ToUpperInvariant(), Font, Theme.Accent);

            float x = P(104), w = TextW(), y = P(16);
            Theme.Draw(g, i.Title, bold, new RectangleF(x, y, w, bold.Height + P(4)), Theme.Text, StringAlignment.Near, StringAlignment.Near, false);
            y += bold.Height + P(4);
            Theme.Draw(g, Line1(), Font, new RectangleF(x, y, w, Font.Height + P(4)), Theme.Sub, StringAlignment.Near, StringAlignment.Near, false);
            y += Font.Height + P(6);
            Color c = Theme.Sub;
            string l2 = bad ? "" : Line2(out c);
            if (l2 != "")
            {
                float d = P(8), cy = y + Font.Height / 2f, h2 = g.MeasureString(l2, Font, (int)w - P(16)).Height;
                using (var b = new SolidBrush(c)) g.FillEllipse(b, x + P(2), cy - d / 2, d, d);
                Theme.Draw(g, l2, Font, new RectangleF(x + P(16), y, w - P(16), h2 + P(2)), Theme.Mix(c, Theme.Text, 0.35f), StringAlignment.Near, StringAlignment.Near, true);
                y += h2 + P(4);
            }
            string n = Note(), a = AudioNote();
            if (n != "")
            {
                float nh = g.MeasureString(n, Font, (int)w).Height;
                Theme.Draw(g, n, Font, new RectangleF(x, y, w, nh + P(2)), bad ? Theme.Text : Theme.Warn, StringAlignment.Near, StringAlignment.Near, true);
                y += nh + P(4);
            }
            if (a != "") Theme.Draw(g, a, Font, new RectangleF(x, y, w, g.MeasureString(a, Font, (int)w).Height + P(2)), Theme.Sub, StringAlignment.Near, StringAlignment.Near, true);
            if (i.Busy != null) DropZone.Progress(g, new RectangleF(P(14), Height - P(7), Width - P(28), P(3)), -1);
        }
    }
}
