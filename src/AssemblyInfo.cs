using System.Reflection;
using System.Resources;
using System.Runtime.InteropServices;

// exe'nin "Özellikler > Ayrıntılar" bilgileri
[assembly: AssemblyTitle("Broken Opener")]
[assembly: AssemblyDescription("Opens disc images, archives and virtual disks, and finds the setup inside")]
[assembly: AssemblyCompany("HErkanuzun")]
[assembly: AssemblyProduct("Broken Opener")]
[assembly: AssemblyCopyright("Copyright (c) 2026 HErkanuzun. MIT License.")]
[assembly: AssemblyVersion("0.2.0.0")]
[assembly: AssemblyFileVersion("0.2.0.0")]
[assembly: AssemblyInformationalVersion("0.2")]
[assembly: NeutralResourcesLanguage("en")]
[assembly: ComVisible(false)]

namespace BrokenOpener
{
    static class AppInfo
    {
        public const string Name = "Broken Opener";
        public const string Version = "0.2";
        public const string Channel = "beta";      // "stable" ya da "beta": beta GitHub'da ön sürüm olarak yayımlanır
        public static string Full { get { return Version + (Channel == "stable" ? "" : " " + Channel); } }
        public const string Repo = "https://github.com/HErkanuzun/BrokenOpener";
    }
}
