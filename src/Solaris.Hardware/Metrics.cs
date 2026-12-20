using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Solaris.Hardware;

public sealed record Sample(
    double? CpuPercent,
    double? RamPercent, double? RamUsedGb, double? RamTotalGb,
    double? DiskFreeGb, double? DiskTotalGb, string DiskName,
    TimeSpan Uptime);

/// Leituras em tempo real pela API do Windows. null = não foi possível ler.
public sealed class MetricsReader
{
    long _idle, _total;
    bool _hasPrevious;

    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended;
    }

    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    public Sample Read()
    {
        double? cpu = null;
        if (GetSystemTimes(out long idle, out long kernel, out long user))
        {
            long total = kernel + user; // kernel já inclui idle
            if (_hasPrevious && total > _total)
                cpu = Math.Clamp(100.0 * (1.0 - (double)(idle - _idle) / (total - _total)), 0, 100);
            _idle = idle; _total = total; _hasPrevious = true;
        }

        double? ramPct = null, ramUsed = null, ramTotal = null;
        var m = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (GlobalMemoryStatusEx(ref m) && m.TotalPhys > 0)
        {
            const double GB = 1024d * 1024 * 1024;
            ramTotal = m.TotalPhys / GB;
            ramUsed = (m.TotalPhys - m.AvailPhys) / GB;
            ramPct = 100.0 * ramUsed / ramTotal;
        }

        double? free = null, size = null;
        string name = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
        try
        {
            var d = new DriveInfo(name);
            free = d.AvailableFreeSpace / (1024d * 1024 * 1024);
            size = d.TotalSize / (1024d * 1024 * 1024);
        }
        catch { }

        return new Sample(cpu, ramPct, ramUsed, ramTotal, free, size, name,
                          TimeSpan.FromMilliseconds(Environment.TickCount64));
    }
}
