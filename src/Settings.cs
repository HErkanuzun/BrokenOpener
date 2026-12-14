using System;
using System.IO;

namespace BrokenOpener
{
    // Basit ayar dosyası: %AppData%\BrokenOpener\settings.txt (anahtar=değer)
    class Settings
    {
        public string Lang = "";
        public string Window = "";        // x,y,w,h,maximized
        public bool ToFolder = false;     // arşivler hep DestDir'e çıkarılsın (kapalı: dosyanın yanına)
        public string DestDir = "";
        public bool Deep = true;          // arşivin içinden çıkan arşiv ve diskleri de aç
        public bool ScanFirst = true;     // kurulumdan önce Defender taraması
        public bool PeekFirst = false;    // arşivi çıkarmadan önce içini göster

        // Testler gerçek ayarlara dokunmasın diye başka klasör gösterilebilir
        static readonly string home = Environment.GetEnvironmentVariable("BROKENOPENER_HOME");

        public static string Folder
        {
            get { return string.IsNullOrEmpty(home) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BrokenOpener") : home; }
        }

        /// <summary>Geçici şeyler: dönüştürülen diskler, gelen dosya kutusu.</summary>
        public static string LocalFolder
        {
            get { return string.IsNullOrEmpty(home) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BrokenOpener") : Path.Combine(home, "local"); }
        }

        static string FilePath
        {
            get
            {
                Directory.CreateDirectory(Folder);
                return Path.Combine(Folder, "settings.txt");
            }
        }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                    switch (k)
                    {
                        case "lang": s.Lang = v; break;
                        case "window": s.Window = v; break;
                        case "tofolder": s.ToFolder = v == "1"; break;
                        case "destdir": s.DestDir = v; break;
                        case "deep": s.Deep = v == "1"; break;
                        case "scanfirst": s.ScanFirst = v == "1"; break;
                        case "peekfirst": s.PeekFirst = v == "1"; break;
                    }
                }
            }
            catch { }
            return s;
        }

        static string B(bool b) { return b ? "1" : "0"; }

        public void Save()
        {
            try
            {
                File.WriteAllLines(FilePath, new[] { "lang=" + Lang, "window=" + Window, "tofolder=" + B(ToFolder), "destdir=" + DestDir,
                    "deep=" + B(Deep), "scanfirst=" + B(ScanFirst), "peekfirst=" + B(PeekFirst) });
            }
            catch { }
        }
    }
}
