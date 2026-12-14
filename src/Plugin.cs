using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace BrokenOpener
{
    /// <summary>
    /// Broken Hub'ın içinde çalışma. Hub bu exe'yi yükler, Create ile ana pencereyi alır ve kendi sayfası olarak gösterir;
    /// Plugin sınıfı olmayan araçları ise kendi penceresinde açar. Hub yalnızca buradaki genel üyeleri kullanır (yansıma ile):
    /// biri değişirse Api artırılır. Bütün araçlarda aynı dosya (ad alanı dışında).
    /// </summary>
    static class Plugin
    {
        public const int Api = 1;

        static string exe;
        static MainForm form;
        static Action show;

        public static bool Hosted { get { return form != null || creating; } }
        static bool creating;

        /// <summary>Bu aracın exe'si (Hub'ın içindeyken Application.ExecutablePath Hub'ı gösterir).</summary>
        public static string Exe { get { return exe ?? Application.ExecutablePath; } }
        public static string Dir { get { return System.IO.Path.GetDirectoryName(Exe); } }

        /// <summary>Görev çubuğu işleri için en dıştaki pencere.</summary>
        public static IntPtr Window(Control c)
        {
            var t = c.TopLevelControl ?? c;
            return t.Handle;
        }

        /// <summary>
        /// Ana pencereyi Hub'ın içine konacak hâlde verir. Araç zaten kendi penceresinde açıksa o pencereyi öne getirir ve null döner.
        /// showPage: aracın sayfası öne gelsin (ör. Explorer'da bir dosyaya çift tıklanınca). Hub'ın arayüz iş parçacığından çağrılır.
        /// </summary>
        public static Form Create(string exePath, string lang, Action showPage)
        {
            if (form != null) return form;
            Mutex mtx = null;
            bool owned = false;
            try
            {
                mtx = new Mutex(false, Program.MutexName);
                try { owned = mtx.WaitOne(0); }
                catch (AbandonedMutexException) { owned = true; }
            }
            catch (UnauthorizedAccessException) { }      // yönetici olarak açık
            if (!owned)
            {
                Program.Signal(Program.ShowEvent);
                if (mtx != null) mtx.Dispose();
                return null;
            }

            MainForm f = null;
            try
            {
                exe = exePath;
                show = showPage;
                creating = true;
                var cfg = Settings.Load();
                L.Set(lang);
                f = new MainForm(cfg);
                f.TopLevel = false;
                f.FormBorderStyle = FormBorderStyle.None;
                f.Dock = DockStyle.Fill;
                form = f;
                Glass.Embedded = f;
            }
            catch
            {
                if (f != null) f.Dispose();
                mtx.ReleaseMutex();
                mtx.Dispose();
                throw;
            }
            finally { creating = false; }

            // Başlat menüsünden ya da çift tıklamayla açılan ikinci kopya ve kurulum paketi ("--exit") bu sayfaya haber verir
            var stop = new ManualResetEvent(false);
            var showEv = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEvent);
            var exitEv = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ExitEvent);
            var listener = new Thread(delegate ()
            {
                var handles = new WaitHandle[] { stop, showEv, exitEv };
                int i;
                while ((i = WaitHandle.WaitAny(handles)) != 0)
                {
                    try { f.BeginInvoke(i == 1 ? (MethodInvoker)f.BringToFront2 : f.RequestExit); }
                    catch (InvalidOperationException) { }
                }
                showEv.Dispose();
                exitEv.Dispose();
                stop.Dispose();
            });
            listener.IsBackground = true;
            listener.Start();

            f.Disposed += delegate
            {
                stop.Set();
                form = null;
                show = null;
                Glass.Embedded = null;
                mtx.ReleaseMutex();
                mtx.Dispose();
            };
            return f;
        }

        /// <summary>Hub'ın dili değişti. Araç o sırada meşgulse dil iş bitince, yeniden açılınca değişir.</summary>
        public static void SetLang(string code) { if (form != null) form.HostLang(code); }

        /// <summary>Sayfa ya da Hub penceresi öne geldi, sürücü takıldı / çıkarıldı.</summary>
        public static void Activated() { if (form != null) form.HostActivated(); }

        /// <summary>Soru sormadan kapanır; pencerenin kapanması biraz sürebilir (yarım iş temizlenir).</summary>
        public static void Exit() { if (form != null) form.RequestExit(); }

        internal static void ShowPage() { if (show != null) show(); }
    }
}
