using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace BrokenOpener
{
    static class Program
    {
        internal const string MutexName = "BrokenOpener_SingleInstance";
        internal const string ShowEvent = "BrokenOpener_Show", ExitEvent = "BrokenOpener_Exit";

        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

        internal static bool Signal(string name)
        {
            try { using (var e = EventWaitHandle.OpenExisting(name)) return e.Set(); }
            catch { return false; }
        }

        [STAThread]
        static int Main(string[] args)
        {
            // VHD/VHDX takıp çıkarmak için yönetici olarak açılan yardımcı: işi yapar, hata koduyla kapanır
            if (args.Length == 2 && args[0] == "--attach") return VDisk.Attach(args[1]);
            if (args.Length == 2 && args[0] == "--detach") return VDisk.Detach(args[1]);
            // Kaldırma: dosya türlerini eski programlarına geri verir, geçici diskleri temizler
            if (args.Length == 1 && args[0] == "--unregister") { Assoc.RemoveAll(); Cache.RemoveAll(); return 0; }

            // Kurulum paketi dosyaları değiştirmeden önce çalışan kopyayı düzgünce kapatır
            if (Array.IndexOf(args, "--exit") >= 0)
            {
                if (Signal(ExitEvent))
                    using (var m = new Mutex(false, MutexName))
                    {
                        try { if (m.WaitOne(30000)) m.ReleaseMutex(); }
                        catch (AbandonedMutexException) { }
                    }
                return 0;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var cfg = Settings.Load();
            if (cfg.Lang != "") L.Set(cfg.Lang);

            Inbox.Post(args);
            using (var mtx = new Mutex(false, MutexName))
            {
                bool owned;
                try { owned = mtx.WaitOne(0); }
                catch (AbandonedMutexException) { owned = true; }
                if (!owned)
                {
                    // Zaten açık: dosyalar o pencereye gider, pencere öne gelir
                    AllowSetForegroundWindow(-1);
                    if (!Signal(ShowEvent))
                        MessageBox.Show(L.T("Broken Opener zaten açık.", "Broken Opener is already running."), AppInfo.Name);
                    return 0;
                }

                try
                {
                    using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEvent))
                    using (var exit = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEvent))
                    {
                        var form = new MainForm(cfg);
                        var listener = new Thread(delegate ()
                        {
                            var handles = new WaitHandle[] { show, exit };
                            while (true)
                            {
                                int i;
                                try { i = WaitHandle.WaitAny(handles); } catch { return; }
                                try
                                {
                                    while (!form.IsHandleCreated && !form.IsDisposed) Thread.Sleep(50);
                                    if (i == 0) form.BeginInvoke((MethodInvoker)form.BringToFront2);
                                    else form.BeginInvoke((MethodInvoker)form.RequestExit);
                                }
                                catch { return; }
                            }
                        });
                        listener.IsBackground = true;
                        listener.Start();
                        Application.Run(form);
                    }
                }
                finally { mtx.ReleaseMutex(); }
            }
            return 0;
        }
    }

    /// <summary>Explorer'dan gelen dosyalar: her çift tıklama yeni bir kopya başlatır, kopya yolu buraya bırakıp açık pencereye haber verir.</summary>
    static class Inbox
    {
        static string Dir { get { return Path.Combine(Settings.LocalFolder, "inbox"); } }

        public static void Post(string[] args)
        {
            var lines = new List<string>();
            bool browse = false;
            foreach (var a in args)
            {
                if (a == "--browse") { browse = true; continue; }
                if (a.StartsWith("--")) continue;
                string full;
                try { full = Path.GetFullPath(a.Trim('"')); } catch { continue; }
                lines.Add((browse ? "browse|" : "open|") + full);
            }
            if (lines.Count == 0) return;
            try
            {
                Directory.CreateDirectory(Dir);
                string p = Path.Combine(Dir, DateTime.Now.Ticks + "-" + System.Diagnostics.Process.GetCurrentProcess().Id);
                File.WriteAllLines(p + ".tmp", lines.ToArray(), Encoding.UTF8);
                File.Move(p + ".tmp", p + ".txt");
            }
            catch { }
        }

        /// <summary>Bekleyenleri alır ve kutudan siler.</summary>
        public static List<string[]> Take()
        {
            var l = new List<string[]>();
            try
            {
                if (!Directory.Exists(Dir)) return l;
                var files = Directory.GetFiles(Dir, "*.txt");
                Array.Sort(files);
                foreach (var f in files)
                {
                    foreach (var s in File.ReadAllLines(f, Encoding.UTF8)) { int i = s.IndexOf('|'); if (i > 0) l.Add(new[] { s.Substring(0, i), s.Substring(i + 1) }); }
                    File.Delete(f);
                }
            }
            catch { }
            return l;
        }
    }
}
