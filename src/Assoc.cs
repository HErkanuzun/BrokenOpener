using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BrokenOpener
{
    /// <summary>
    /// Çift tıklayınca bu programın açılması. Yalnızca kullanıcının kendi kaydına (HKCU) yazılır; kapatınca yazılanlar silinir ve
    /// dosya türleri eski programına (WinRAR, Daemon Tools…) geri döner.
    /// </summary>
    static class Assoc
    {
        public const string Disc = "BrokenOpener.Disc", Archive = "BrokenOpener.Archive";
        const string Classes = @"Software\Classes\", Own = @"Software\BrokenOpener";

        // .zip bilerek yok: Windows onu kendi açar ve çoğu kişi öyle kalmasını ister (sağ tık → Birlikte aç'ta yine görünür)
        static readonly string[] DiscExt = { ".iso", ".cue", ".bin", ".img", ".mdf", ".mds", ".nrg", ".ccd", ".cdi", ".isz", ".b5t", ".b6t", ".bwt", ".pdi", ".vhd", ".vhdx" };
        static readonly string[] ArchiveExt = { ".rar", ".7z", ".r00", ".001", ".tar", ".gz", ".tgz", ".bz2", ".xz", ".txz", ".zst", ".cab", ".arj", ".lzh", ".lha", ".wim", ".esd", ".dmg" };

        [DllImport("shell32.dll")] static extern void SHChangeNotify(int ev, int flags, IntPtr a, IntPtr b);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        static extern int AssocQueryString(int flags, int str, string assoc, string extra, StringBuilder o, ref int n);

        static string[] Exts(string id) { return id == Disc ? DiscExt : ArchiveExt; }

        public static bool IsOn(string id)
        {
            foreach (var e in Exts(id))
                using (var k = Registry.CurrentUser.OpenSubKey(Classes + e))
                    if (k == null || !id.Equals(k.GetValue("") as string)) return false;
            return true;
        }

        /// <summary>Açık olduğu hâlde Windows'un başka programa bağlı tuttuğu uzantılar (kullanıcı daha önce "her zaman bununla aç" demiş).</summary>
        public static List<string> Blocked(string id)
        {
            var l = new List<string>();
            foreach (var e in Exts(id))
            {
                var sb = new StringBuilder(260);
                int n = sb.Capacity;
                if (AssocQueryString(0, 20, e, null, sb, ref n) == 0 && !sb.ToString().Equals(id)) l.Add(e);
            }
            return l;
        }

        static void Set(string key, string name, string value)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(key)) k.SetValue(name, value);
        }

        // Program kaydı: "Birlikte aç" menüsü ve Windows'un Varsayılan uygulamalar sayfası için
        static void Register()
        {
            string exe = Application.ExecutablePath;
            foreach (var id in new[] { Disc, Archive })
            {
                Set(Classes + id, "", id == Disc ? L.T("Disk kalıbı", "Disc image") : L.T("Arşiv", "Archive"));
                Set(Classes + id + @"\DefaultIcon", "", "\"" + exe + "\",0");
                Set(Classes + id + @"\shell\open", "MultiSelectModel", "Player");
                Set(Classes + id + @"\shell\open\command", "", "\"" + exe + "\" \"%1\"");
                Set(Classes + id + @"\shell\browse", "", L.T("Broken Opener ile içine bak", "Look inside with Broken Opener"));
                Set(Classes + id + @"\shell\browse\command", "", "\"" + exe + "\" --browse \"%1\"");
                foreach (var e in Exts(id)) Set(Own + @"\Capabilities\FileAssociations", e, id);
            }
            Set(Classes + @"Applications\BrokenOpener.exe\shell\open\command", "", "\"" + exe + "\" \"%1\"");
            Set(Classes + @"Applications\BrokenOpener.exe", "FriendlyAppName", AppInfo.Name);
            Set(Own + @"\Capabilities", "ApplicationName", AppInfo.Name);
            Set(Own + @"\Capabilities", "ApplicationDescription", L.T("Disk kalıplarını, arşivleri ve sanal diskleri açar", "Opens disc images, archives and virtual disks"));
            Set(Own + @"\Capabilities\FileAssociations", ".zip", Archive);
            Set(@"Software\RegisteredApplications", "BrokenOpener", Own + @"\Capabilities");
            Set(Classes + @".zip\OpenWithProgids", Archive, "");
        }

        public static void Turn(string id, bool on)
        {
            if (on) Register();
            foreach (var e in Exts(id))
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Classes + e))
                {
                    string cur = k.GetValue("") as string;
                    if (on)
                    {
                        if (id.Equals(cur)) continue;
                        if (!string.IsNullOrEmpty(cur)) Set(Own + @"\Previous", e, cur);     // geri vermek için
                        k.SetValue("", id);
                        using (var w = k.CreateSubKey("OpenWithProgids")) w.SetValue(id, "");
                    }
                    else if (id.Equals(cur))
                    {
                        string prev = null;
                        using (var p = Registry.CurrentUser.OpenSubKey(Own + @"\Previous")) if (p != null) prev = p.GetValue(e) as string;
                        if (prev != null) k.SetValue("", prev); else k.DeleteValue("", false);
                    }
                }
            }
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        /// <summary>Program başka klasöre taşındıysa (taşınabilir sürüm) kayıtlı yol tazelenir.</summary>
        public static void RefreshPath()
        {
            try
            {
                if (!IsOn(Disc) && !IsOn(Archive)) return;
                using (var k = Registry.CurrentUser.OpenSubKey(Classes + Disc + @"\shell\open\command"))
                    if (k != null && ((k.GetValue("") as string) ?? "").IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0) return;
                Register();
            }
            catch { }
        }

        /// <summary>Kaldırma: programın kayıt defterine yazdığı her şeyi geri alır.</summary>
        public static void RemoveAll()
        {
            foreach (var id in new[] { Disc, Archive })
            {
                try
                {
                    Turn(id, false);
                    foreach (var e in Exts(id))
                        using (var k = Registry.CurrentUser.OpenSubKey(Classes + e + @"\OpenWithProgids", true)) if (k != null) k.DeleteValue(id, false);
                    Registry.CurrentUser.DeleteSubKeyTree(Classes + id, false);
                }
                catch { }
            }
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Classes + @".zip\OpenWithProgids", true)) if (k != null) k.DeleteValue(Archive, false);
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true)) if (k != null) k.DeleteValue("BrokenOpener", false);
                Registry.CurrentUser.DeleteSubKeyTree(Classes + @"Applications\BrokenOpener.exe", false);
                Registry.CurrentUser.DeleteSubKeyTree(Own, false);
            }
            catch { }
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }
    }
}
