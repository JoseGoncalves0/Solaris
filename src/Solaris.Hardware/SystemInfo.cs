using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Solaris.Hardware;

/// Informações estáticas, somente leitura (registro e API do Windows).
/// Valor que não pode ser lido vira "Não disponível".
public sealed class SystemInfo
{
    public const string NA = "Não disponível";

    public string ComputerName { get; private set; } = NA;
    public string CpuName { get; private set; } = NA;
    public string CpuVendor { get; private set; } = NA;
    public string CpuBaseClock { get; private set; } = NA;
    public string Cores { get; private set; } = NA;
    public string Threads { get; private set; } = NA;
    public string Gpus { get; private set; } = NA;
    public string BoardMaker { get; private set; } = NA;
    public string BoardModel { get; private set; } = NA;
    public string BiosVersion { get; private set; } = NA;
    public string BiosDate { get; private set; } = NA;
    public string OsName { get; private set; } = NA;
    public string OsBuild { get; private set; } = NA;
    public string OsArch { get; private set; } = NA;
    public double? InstalledMemoryGb { get; private set; }

    public static SystemInfo Read()
    {
        const string cpu = @"HARDWARE\DESCRIPTION\System\CentralProcessor\0";
        const string bios = @"HARDWARE\DESCRIPTION\System\BIOS";
        const string os = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

        var i = new SystemInfo
        {
            ComputerName = Environment.MachineName,
            CpuName = Reg(cpu, "ProcessorNameString"),
            CpuVendor = Reg(cpu, "VendorIdentifier"),
            Threads = Environment.ProcessorCount.ToString(),
            BoardMaker = Reg(bios, "BaseBoardManufacturer"),
            BoardModel = Reg(bios, "BaseBoardProduct"),
            BiosVersion = Reg(bios, "BIOSVersion"),
            BiosDate = Reg(bios, "BIOSReleaseDate"),
            OsArch = RuntimeInformation.OSArchitecture.ToString(),
            Gpus = ReadGpus(),
            InstalledMemoryGb = ReadInstalledMemoryGb(),
        };

        var mhz = Reg(cpu, "~MHz");
        if (mhz != NA) i.CpuBaseClock = mhz + " MHz";

        int cores = CountCores();
        if (cores > 0) i.Cores = cores.ToString();

        var product = Reg(os, "ProductName");
        var build = Reg(os, "CurrentBuildNumber");
        // O registro continua dizendo "Windows 10" no Windows 11.
        if (int.TryParse(build, out int b) && b >= 22000)
            product = product.Replace("Windows 10", "Windows 11");
        i.OsName = product;
        var version = Reg(os, "DisplayVersion");
        i.OsBuild = version == NA ? build : $"{version} (build {build})";
        return i;
    }

    static string Reg(string path, string name)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(path);
            var v = k?.GetValue(name)?.ToString()?.Trim();
            return string.IsNullOrEmpty(v) ? NA : v;
        }
        catch { return NA; }
    }

    static string ReadGpus()
    {
        var names = new List<string>();
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (root == null) return NA;
            foreach (var sub in root.GetSubKeyNames().Where(s => s.Length == 4 && s.All(char.IsDigit)))
            {
                try
                {
                    using var k = root.OpenSubKey(sub);
                    var name = k?.GetValue("DriverDesc")?.ToString();
                    var driver = k?.GetValue("DriverVersion")?.ToString();
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var line = string.IsNullOrWhiteSpace(driver) ? name : $"{name}  (driver {driver})";
                    if (!names.Contains(line)) names.Add(line);
                }
                catch { }
            }
        }
        catch { }
        return names.Count == 0 ? NA : string.Join("\n", names);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetPhysicallyInstalledSystemMemory(out ulong totalMemoryInKilobytes);

    static double? ReadInstalledMemoryGb()
    {
        return GetPhysicallyInstalledSystemMemory(out ulong kilobytes) && kilobytes > 0
            ? kilobytes / 1048576d : null;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetLogicalProcessorInformationEx(int relationship, IntPtr buffer, ref uint length);

    static int CountCores()
    {
        uint len = 0;
        GetLogicalProcessorInformationEx(0, IntPtr.Zero, ref len);
        if (len == 0) return 0;
        var buf = Marshal.AllocHGlobal((int)len);
        try
        {
            if (!GetLogicalProcessorInformationEx(0, buf, ref len)) return 0;
            int count = 0, offset = 0;
            while (offset < len)
            {
                int size = Marshal.ReadInt32(buf, offset + 4);
                if (size <= 0) break;
                if (Marshal.ReadInt32(buf, offset) == 0) count++;
                offset += size;
            }
            return count;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }
}
