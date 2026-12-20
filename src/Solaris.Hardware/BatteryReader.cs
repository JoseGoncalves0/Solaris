using System.Management;
using System.Runtime.InteropServices;

namespace Solaris.Hardware;

public sealed record BatteryReading(string Name, int? ChargePercent, string? Status,
    long? DesignCapacityMWh, long? FullChargeCapacityMWh, long? CycleCount)
{
    public double? WearPercent => CalculateWearPercent(DesignCapacityMWh, FullChargeCapacityMWh);

    public static double? CalculateWearPercent(long? design, long? full)
    {
        if (design is null or <= 0 || full is null or <= 0) return null;
        return Math.Clamp(100.0 * (1.0 - (double)full.Value / design.Value), 0, 100);
    }

    public static string? GetStatus(long? status) => status switch
    {
        3 => "Carga completa", 4 => "Carga baixa", 5 => "Carga crítica",
        6 => "Carregando", 7 => "Carregando, carga alta",
        8 => "Carregando, carga baixa", 9 => "Carregando, carga crítica",
        11 => "Carga parcial", _ => null
    };
}

public sealed record BatteryQueryResult(bool Available, IReadOnlyList<BatteryReading> Batteries);

public static class BatteryReader
{
    // Read-only WMI queries. Optional cycle data is matched by device ID.
    public static BatteryQueryResult Read()
    {
        try
        {
            var batteries = new List<(string? Id, BatteryReading Reading)>();
            using (var search = new ManagementObjectSearcher(
                "SELECT Name, PNPDeviceID, EstimatedChargeRemaining, BatteryStatus, DesignCapacity, FullChargeCapacity FROM Win32_Battery"))
            using (var objects = search.Get())
            {
                foreach (ManagementObject item in objects)
                {
                    using (item)
                    {
                        var charge = Number(item["EstimatedChargeRemaining"]);
                        var design = Positive(item["DesignCapacity"]);
                        var full = Positive(item["FullChargeCapacity"]);
                        batteries.Add((item["PNPDeviceID"] as string, new BatteryReading(
                            string.IsNullOrWhiteSpace(item["Name"] as string) ? "Bateria" : (string)item["Name"],
                            charge is >= 0 and <= 100 ? (int)charge.Value : null,
                            BatteryReading.GetStatus(Number(item["BatteryStatus"])), design, full, null)));
                    }
                }
            }

            if (batteries.Count > 0)
            {
                var cycles = ReadCycles();
                for (int i = 0; i < batteries.Count; i++)
                {
                    var (id, reading) = batteries[i];
                    if (id != null && cycles.TryGetValue(id, out var count))
                        batteries[i] = (id, reading with { CycleCount = count });
                }
            }
            return new(true, batteries.Select(b => b.Reading).ToArray());
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or COMException)
        {
            return new(false, Array.Empty<BatteryReading>());
        }
    }

    static Dictionary<string, long> ReadCycles()
    {
        var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var search = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, Active, CycleCount FROM BatteryCycleCount");
            using var objects = search.Get();
            foreach (ManagementObject item in objects)
            {
                using (item)
                {
                    if (item["Active"] is false || item["InstanceName"] is not string name) continue;
                    // WMI appends an instance suffix such as "_0" to the PnP ID.
                    int suffix = name.LastIndexOf('_');
                    if (suffix < 0 || !int.TryParse(name[(suffix + 1)..], out _)) continue;
                    var count = Positive(item["CycleCount"]);
                    if (count.HasValue) result[name[..suffix]] = count.Value;
                }
            }
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or COMException)
        {
            // Many machines do not expose cycle counts.
        }
        return result;
    }

    static long? Number(object? value)
    {
        if (value == null) return null;
        try { return Convert.ToInt64(value); }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException) { return null; }
    }

    static long? Positive(object? value) => Number(value) is > 0 and var number ? number : null;
}
