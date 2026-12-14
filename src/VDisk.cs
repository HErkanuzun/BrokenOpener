using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace BrokenOpener
{
    /// <summary>Windows'a takılı bir disk kalıbı (bizim ya da Explorer'ın taktığı).</summary>
    class Mounted
    {
        public string ImagePath;   // C:\...\oyun.iso
        public string Root;        // "F:\"
        public string Label = "", FileSystem = "";
        public long Size;
        public bool Optical;       // false: VHD/VHDX
    }

    /// <summary>
    /// Sanal sürücü: Windows'un kendi sanal disk motoru (virtdisk.dll). Ek sürücü yazılımı kurulmaz.
    /// ISO bağlamak yönetici izni istemez; VHD/VHDX ister (program kendini UAC onayıyla yardımcı olarak çalıştırır).
    /// </summary>
    static class VDisk
    {
        const uint DeviceIso = 1, DeviceVhd = 2, DeviceVhdx = 3;
        const uint AccessAttachRo = 0x00010000, AccessDetach = 0x00040000, AccessInfo = 0x00080000;
        const uint AttachReadOnly = 1, AttachPermanent = 4;
        public const int ErrSharing = 32, ErrCancelled = 1223;

        [StructLayout(LayoutKind.Sequential)] struct StorageType { public uint Device; public Guid Vendor; }

        [DllImport("virtdisk.dll", CharSet = CharSet.Unicode)]
        static extern int OpenVirtualDisk(ref StorageType t, string path, uint access, uint flags, IntPtr prm, out IntPtr h);
        [DllImport("virtdisk.dll", CharSet = CharSet.Unicode)]
        static extern int AttachVirtualDisk(IntPtr h, IntPtr sd, uint flags, uint provider, IntPtr prm, IntPtr overlapped);
        [DllImport("virtdisk.dll", CharSet = CharSet.Unicode)]
        static extern int DetachVirtualDisk(IntPtr h, uint flags, uint provider);
        [DllImport("virtdisk.dll", CharSet = CharSet.Unicode)]
        static extern int GetStorageDependencyInformation(SafeFileHandle h, uint flags, int cb, IntPtr info, ref int used);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sd, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetVolumePathNamesForVolumeName(string vol, [Out] char[] names, int len, out int ret);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        static StorageType TypeOf(string path)
        {
            var t = new StorageType();
            string e = Path.GetExtension(path).ToLowerInvariant();
            t.Device = e == ".vhd" ? DeviceVhd : e == ".vhdx" ? DeviceVhdx : DeviceIso;
            t.Vendor = new Guid("EC984AEC-A0F9-47e9-901F-71415A66345B");   // Microsoft
            return t;
        }

        public static bool IsHardDisk(string path) { return TypeOf(path).Device != DeviceIso; }

        /// <summary>Kalıbı takar (program kapansa da takılı kalır). 0: oldu; değilse Windows hata kodu.</summary>
        public static int Attach(string path)
        {
            var t = TypeOf(path);
            IntPtr h;
            int r = OpenVirtualDisk(ref t, path, AccessAttachRo | AccessInfo, 0, IntPtr.Zero, out h);
            if (r != 0) return r;
            try { return AttachVirtualDisk(h, IntPtr.Zero, AttachReadOnly | AttachPermanent, 0, IntPtr.Zero, IntPtr.Zero); }
            finally { CloseHandle(h); }
        }

        public static int Detach(string path)
        {
            var t = TypeOf(path);
            IntPtr h;
            int r = OpenVirtualDisk(ref t, path, AccessDetach, 0, IntPtr.Zero, out h);
            if (r != 0) return r;
            try { return DetachVirtualDisk(h, 0, 0); }
            finally { CloseHandle(h); }
        }

        /// <summary>VHD/VHDX için: aynı işi UAC onayıyla açılan yardımcı kopya yapar.</summary>
        public static int Elevated(string verb, string path)
        {
            var psi = new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath, verb + " \"" + path + "\"");
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            try
            {
                using (var p = Process.Start(psi)) { p.WaitForExit(); return p.ExitCode; }
            }
            catch (Win32Exception ex) { return ex.NativeErrorCode; }
        }

        /// <summary>Takılı bütün kalıplar. Harfsiz birimler listeye girmez.</summary>
        public static List<Mounted> List()
        {
            var l = new List<Mounted>();
            foreach (var d in DriveInfo.GetDrives())
            {
                if (d.DriveType != DriveType.CDRom && d.DriveType != DriveType.Fixed) continue;
                string img = ImageOf(d.Name.Substring(0, 2));
                if (img == null) continue;
                var m = new Mounted();
                m.ImagePath = img;
                m.Root = d.Name;
                m.Optical = d.DriveType == DriveType.CDRom;
                try { if (d.IsReady) { m.Label = d.VolumeLabel; m.FileSystem = d.DriveFormat; m.Size = d.TotalSize; } } catch { }
                l.Add(m);
            }
            return l;
        }

        public static Mounted Find(string path)
        {
            foreach (var m in List()) if (Same(m.ImagePath, path)) return m;
            return null;
        }

        public static bool Same(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        /// <summary>Takıldıktan sonra sürücü harfinin gelmesini ve okunur olmasını bekler.</summary>
        public static Mounted WaitFor(string path, int ms)
        {
            int t0 = Environment.TickCount;
            Mounted m = null;
            while (Environment.TickCount - t0 < ms)
            {
                m = Find(path);
                if (m != null && m.Size > 0) return m;
                Thread.Sleep(150);
            }
            return m;
        }

        // Sürücünün arkasındaki dosya ("F:" → "C:\...\oyun.iso"); sanal değilse null
        static string ImageOf(string drive)
        {
            using (var h = CreateFile(@"\\.\" + drive, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;
                const int size = 32768;
                IntPtr mem = Marshal.AllocHGlobal(size);
                try
                {
                    for (int i = 0; i < 128; i += 4) Marshal.WriteInt32(mem, i, 0);
                    Marshal.WriteInt32(mem, 0, 2);          // STORAGE_DEPENDENCY_INFO_VERSION_2
                    int used = 0;
                    if (GetStorageDependencyInformation(h, 1, size, mem, ref used) != 0) return null;
                    if (Marshal.ReadInt32(mem, 4) < 1) return null;
                    // 8 bayt başlık, sonra STORAGE_DEPENDENCY_INFO_TYPE_2: bayraklar 4+4, tür 20, ata 4, sonra dört dizgi işaretçisi
                    // (aygıt adı, barındıran birim, bağlı birim, birim içindeki yol)
                    int o = 8 + 4 + 4 + 20 + 4;
                    string host = Str(mem, o + IntPtr.Size), rel = Str(mem, o + IntPtr.Size * 3);
                    if (host == null || rel == null) return null;
                    string root = LetterOf(host);
                    return root == null ? host.TrimEnd('\\') + rel : root.TrimEnd('\\') + rel;
                }
                catch { return null; }
                finally { Marshal.FreeHGlobal(mem); }
            }
        }

        static string Str(IntPtr mem, int off)
        {
            IntPtr p = Marshal.ReadIntPtr(mem, off);
            return p == IntPtr.Zero ? null : Marshal.PtrToStringUni(p);
        }

        // "\\?\Volume{...}" → "C:\"
        static string LetterOf(string volume)
        {
            var buf = new char[1024];
            int n;
            if (!GetVolumePathNamesForVolumeName(volume.TrimEnd('\\') + "\\", buf, buf.Length, out n)) return null;
            string s = new string(buf, 0, Math.Max(0, n));
            int z = s.IndexOf('\0');
            if (z >= 0) s = s.Substring(0, z);
            return s == "" ? null : s;
        }

        // ------------------------------------------------------------------ Sürücüyü kullanan programlar
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder sb, ref int len);

        /// <summary>Bu klasörden çalışan ilk programın adı (kurulum sürerken diski çıkarmamak için); yoksa null.</summary>
        public static string RunningFrom(string root)
        {
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    IntPtr h = OpenProcess(0x1000, false, p.Id);   // QUERY_LIMITED_INFORMATION: yönetici programlarda da çalışır
                    if (h == IntPtr.Zero) continue;
                    try
                    {
                        var sb = new StringBuilder(1024);
                        int n = sb.Capacity;
                        if (QueryFullProcessImageName(h, 0, sb, ref n) && sb.ToString().StartsWith(root, StringComparison.OrdinalIgnoreCase))
                            return Path.GetFileName(sb.ToString());
                    }
                    finally { CloseHandle(h); }
                }
            return null;
        }
    }
}
