using System.Management;
using System.Runtime.Intrinsics.X86;
using System.Text;
using System.Text.RegularExpressions;

namespace Solaris.Hardware;

public enum HardwareVendor { Unknown, Intel, AMD, Nvidia }
public sealed record CpuIdentity(string Name, HardwareVendor Vendor, string Architecture,
    uint? Cores, uint? Threads, string? Generation, string? Signature);
public sealed record GpuIdentity(string Name, HardwareVendor Vendor, string? PnpId,
    string? DriverVersion, string? Series, double? DedicatedMemoryMb);
public sealed record MemoryModule(string? Manufacturer, ulong CapacityBytes, uint? SpeedMhz);
public sealed record HardwareProfile(CpuIdentity[] Cpus, GpuIdentity[] Gpus, MemoryModule[] Memory,
    string? Board, string? Chipset, string OsName, int? WindowsBuild, string[] Notes);

public static class HardwareIdentity
{
    public static HardwareVendor PciVendor(string? id)
    {
        var match = Regex.Match(id ?? "", @"^PCI\\VEN_([0-9A-F]{4})", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value.ToUpperInvariant() switch
        {
            "8086" => HardwareVendor.Intel, "1002" => HardwareVendor.AMD,
            "10DE" => HardwareVendor.Nvidia, _ => HardwareVendor.Unknown
        } : HardwareVendor.Unknown;
    }

    public static string? CpuGeneration(HardwareVendor vendor, int family, int model) =>
        (vendor, family, model) switch
        {
            (HardwareVendor.Intel, 6, 0x97 or 0x9A) => "Alder Lake",
            (HardwareVendor.Intel, 6, 0xB7 or 0xBA or 0xBF) => "Raptor Lake",
            (HardwareVendor.Intel, 6, 0xAA or 0xAC) => "Meteor Lake",
            (HardwareVendor.Intel, 6, 0xC5 or 0xC6) => "Arrow Lake",
            (HardwareVendor.AMD, 0x17, 0x71) => "Zen 2",
            (HardwareVendor.AMD, 0x19, >= 0x20 and <= 0x2F) => "Zen 3",
            (HardwareVendor.AMD, 0x19, 0x61) => "Zen 4",
            (HardwareVendor.AMD, 0x1A, >= 0 and <= 0x1F) => "Zen 5",
            _ => null
        };

    public static (int Family, int Model, int Stepping) DecodeSignature(int eax)
    {
        int baseFamily = (eax >> 8) & 15;
        int family = baseFamily == 15 ? baseFamily + ((eax >> 20) & 255) : baseFamily;
        int model = (eax >> 4) & 15;
        if (baseFamily is 6 or 15) model |= ((eax >> 16) & 15) << 4;
        return (family, model, eax & 15);
    }

    public static string? GpuSeries(HardwareVendor vendor, string name)
    {
        string pattern = vendor switch
        {
            HardwareVendor.Nvidia => @"\bGeForce\s+(RTX|GTX)\s+(\d{3,4})(?:[A-Za-z]+)?\b",
            HardwareVendor.AMD => @"\bRadeon\s+(RX)\s+(\d{3,4})(?:[A-Za-z]+)?\b",
            HardwareVendor.Intel => @"\bArc\s+(?:Graphics\s+)?([AB])(\d{3})(?:[A-Za-z]+)?\b",
            _ => @"(?!)"
        };
        var m = Regex.Match(name, pattern, RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        if (vendor == HardwareVendor.Intel) return "Arc " + m.Groups[1].Value.ToUpperInvariant();
        string number = m.Groups[2].Value;
        if (vendor == HardwareVendor.Nvidia)
            return "GeForce " + m.Groups[1].Value.ToUpperInvariant() + " série " + number[..(number.Length == 3 ? 1 : 2)];
        return m.Groups[1].Value.ToUpperInvariant() + " " + number[0] + (number.Length == 3 ? "00" : "000");
    }
}

public static class HardwareProfileReader
{
    public static HardwareProfile Read(SystemInfo info)
    {
        var notes = new List<string>();
        List<Dictionary<string, object?>> Query(string query)
        {
            var rows = new List<Dictionary<string, object?>>();
            try
            {
                using var searcher = new ManagementObjectSearcher(query);
                using var results = searcher.Get();
                foreach (ManagementObject item in results)
                {
                    using (item)
                    {
                        var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                        foreach (PropertyData property in item.Properties) row[property.Name] = property.Value;
                        rows.Add(row);
                    }
                }
            }
            catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            { notes.Add("Consulta WMI indisponível: " + query.Split(' ').Last()); }
            return rows;
        }
        static string? Text(Dictionary<string, object?> row, string key) =>
            row.GetValueOrDefault(key)?.ToString()?.Trim() is { Length: > 0 } s ? s : null;
        static uint? UInt(Dictionary<string, object?> row, string key) =>
            uint.TryParse(Text(row, key), out uint value) ? value : null;

        var processors = Query("SELECT Name, Manufacturer, Architecture, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor");
        string? cpuidVendor = null;
        (int Family, int Model, int Stepping)? signature = null;
        if (X86Base.IsSupported && X86Base.CpuId(0, 0).Item1 >= 1 && processors.Count == 1)
        {
            var v = X86Base.CpuId(0, 0);
            cpuidVendor = Encoding.ASCII.GetString(BitConverter.GetBytes(v.Item2)
                .Concat(BitConverter.GetBytes(v.Item4)).Concat(BitConverter.GetBytes(v.Item3)).ToArray());
            signature = HardwareIdentity.DecodeSignature(X86Base.CpuId(1, 0).Item1);
        }
        var cpus = processors.Select(row =>
        {
            var vendor = Text(row, "Manufacturer") switch
            {
                "GenuineIntel" => HardwareVendor.Intel, "AuthenticAMD" => HardwareVendor.AMD,
                _ => HardwareVendor.Unknown
            };
            bool match = (vendor == HardwareVendor.Intel && cpuidVendor == "GenuineIntel") ||
                         (vendor == HardwareVendor.AMD && cpuidVendor == "AuthenticAMD");
            string architecture = UInt(row, "Architecture") switch { 0 => "x86", 9 => "x64", 12 => "ARM64", _ => "Não disponível" };
            return new CpuIdentity(Text(row, "Name") ?? SystemInfo.NA, vendor, architecture,
                UInt(row, "NumberOfCores"), UInt(row, "NumberOfLogicalProcessors"),
                match && signature is { } sig ? HardwareIdentity.CpuGeneration(vendor, sig.Family, sig.Model) : null,
                match && signature is { } id ? $"{id.Family:X}_{id.Model:X}_{id.Stepping:X}" : null);
        }).ToArray();
        if (cpus.Length == 0) notes.Add("Identificação de CPU indisponível.");

        var gpus = Query("SELECT Name, PNPDeviceID, DriverVersion FROM Win32_VideoController").Select(row =>
        {
            string name = Text(row, "Name") ?? SystemInfo.NA;
            string? id = Text(row, "PNPDeviceID");
            var vendor = HardwareIdentity.PciVendor(id);
            return new GpuIdentity(name, vendor, id, Text(row, "DriverVersion"),
                HardwareIdentity.GpuSeries(vendor, name), null);
        }).ToArray();
        var memory = Query("SELECT Manufacturer, Capacity, Speed FROM Win32_PhysicalMemory")
            .Select(row => new MemoryModule(Text(row, "Manufacturer"),
                ulong.TryParse(Text(row, "Capacity"), out ulong size) ? size : 0, UInt(row, "Speed"))).ToArray();
        string? chipset = string.Join(" · ", Query("SELECT Name FROM Win32_PnPEntity WHERE PNPClass = 'System'")
            .Select(row => Text(row, "Name")).Where(n => n?.Contains("chipset", StringComparison.OrdinalIgnoreCase) == true)
            .Distinct()) is { Length: > 0 } found ? found : null;
        var os = Query("SELECT Caption, BuildNumber FROM Win32_OperatingSystem").FirstOrDefault();
        int? build = os != null && int.TryParse(Text(os, "BuildNumber"), out int b) ? b : null;
        string? board = info.BoardMaker != SystemInfo.NA || info.BoardModel != SystemInfo.NA
            ? $"{info.BoardMaker} {info.BoardModel}" : null;
        return new(cpus, gpus, memory, board, chipset, os == null ? info.OsName : Text(os, "Caption") ?? info.OsName,
            build, notes.ToArray());
    }

    public static HardwareProfile WithTelemetry(HardwareProfile profile, HardwareSnapshot snapshot)
    {
        var gpus = profile.Gpus.Select(gpu =>
        {
            // A capacidade total informada para uma GPU integrada pode incluir memória compartilhada.
            if (gpu.Series == null) return gpu with { DedicatedMemoryMb = null };
            var groups = snapshot.Sensors.Where(s => s.Group == TelemetryGroup.Gpu)
                .GroupBy(s => s.HardwareId)
                .Where(g => string.Equals(g.First().HardwareName.Trim(), gpu.Name.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (groups.Length != 1) return gpu with { DedicatedMemoryMb = null };
            var total = groups[0].FirstOrDefault(s => s.Kind is TelemetryKind.Data or TelemetryKind.SmallData &&
                s.Name.Contains("total", StringComparison.OrdinalIgnoreCase) &&
                (s.Name.Contains("memory", StringComparison.OrdinalIgnoreCase) ||
                 s.Name.Contains("memória", StringComparison.OrdinalIgnoreCase)));
            return gpu with { DedicatedMemoryMb = total == null ? null : total.Value * (total.Kind == TelemetryKind.Data ? 1024 : 1) };
        }).ToArray();
        return profile with { Gpus = gpus };
    }
}
