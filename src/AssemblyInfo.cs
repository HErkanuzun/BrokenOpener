using System.Reflection;
using System.Resources;
using System.Runtime.InteropServices;

// exe'nin "Özellikler > Ayrıntılar" bilgileri
[assembly: AssemblyTitle("Broken Opener")]
[assembly: AssemblyDescription("Opens disc images, archives and virtual disks, and finds the setup inside")]
[assembly: AssemblyCompany("HErkanuzun")]
[assembly: AssemblyProduct("Broken Opener")]
[assembly: AssemblyCopyright("Copyright (c) 2026 HErkanuzun. MIT License.")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0")]
[assembly: NeutralResourcesLanguage("en")]
[assembly: ComVisible(false)]

namespace BrokenOpener
{
    static class AppInfo
    {
        public const string Name = "Broken Opener";
        public const string Version = "1.0";
        public const string Repo = "https://github.com/HErkanuzun/BrokenOpener";
    }
}
