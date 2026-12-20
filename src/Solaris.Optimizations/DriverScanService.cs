using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Solaris.Hardware;

namespace Solaris.Optimizations;

/// Seção 1 e 2: Varredura completa de dispositivos Plug and Play via SetupAPI / CfgMgr32 / Registro.
public static class DriverScanService
{
    const int DIGCF_PRESENT = 0x02;
    const int DIGCF_ALLCLASSES = 0x04;
    const int ERROR_NO_MORE_ITEMS = 259;

    const int SPDRP_DEVICEDESC = 0x00000000;
    const int SPDRP_HARDWAREID = 0x00000001;
    const int SPDRP_COMPATIBLEIDS = 0x00000002;
    const int SPDRP_CLASS = 0x00000007;
    const int SPDRP_CLASSGUID = 0x00000008;
    const int SPDRP_DRIVER = 0x00000009;
    const int SPDRP_MFG = 0x0000000B;
    const int SPDRP_FRIENDLYNAME = 0x0000000C;

    const uint DN_HAS_PROBLEM = 0x00000400;
    const uint DN_STARTED = 0x00000008;

    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVINFO_DATA
    {
        public uint cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevsW(IntPtr classGuid, string? enumerator, IntPtr hwndParent, int flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiEnumDeviceInfo(IntPtr deviceInfoSet, uint memberIndex, ref SP_DEVINFO_DATA deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceInstanceIdW(IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData,
        StringBuilder deviceInstanceId, int deviceInstanceIdSize, out int requiredSize);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr deviceInfoSet, ref SP_DEVINFO_DATA deviceInfoData,
        int property, out uint propertyRegDataType, byte[]? propertyBuffer, int propertyBufferSize, out int requiredSize);

    [DllImport("cfgmgr32.dll")]
    static extern int CM_Get_DevNode_Status(out uint status, out uint problemNumber, uint devInst, int flags);

    static readonly HashSet<string> IgnoredVirtualClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "SoftwareDevice", "Volume", "VolumeSnapshot", "PrintQueue"
    };

    static readonly HashSet<string> CriticalCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        "Display", "Net", "SCSIAdapter", "HDC", "NVMe", "System", "DiskDrive", "Processor"
    };

    public static List<DriverDeviceInfo> ScanDevices(SystemInfo? sysInfo = null)
    {
        var devices = new List<DriverDeviceInfo>();
        string winCompat = sysInfo != null ? $"{sysInfo.OsName} ({sysInfo.OsArch})" : Environment.OSVersion.VersionString;
        string? boardMaker = sysInfo?.BoardMaker;

        IntPtr set = SetupDiGetClassDevsW(IntPtr.Zero, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
        if (set == new IntPtr(-1) || set == IntPtr.Zero)
            return devices;

        try
        {
            var data = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
            for (uint i = 0; ; i++)
            {
                if (!SetupDiEnumDeviceInfo(set, i, ref data))
                {
                    if (Marshal.GetLastWin32Error() == ERROR_NO_MORE_ITEMS) break;
                    continue;
                }

                string instanceId = GetInstanceId(set, ref data);
                if (string.IsNullOrWhiteSpace(instanceId)) continue;

                string devClass = GetRegString(set, ref data, SPDRP_CLASS) ?? "";
                if (IgnoredVirtualClasses.Contains(devClass) && !instanceId.StartsWith("ROOT\\", StringComparison.OrdinalIgnoreCase))
                    continue;

                string friendly = GetRegString(set, ref data, SPDRP_FRIENDLYNAME) ?? "";
                string desc = GetRegString(set, ref data, SPDRP_DEVICEDESC) ?? "";
                string name = !string.IsNullOrWhiteSpace(friendly) ? friendly : (!string.IsNullOrWhiteSpace(desc) ? desc : instanceId);
                string mfg = GetRegString(set, ref data, SPDRP_MFG) ?? "Desconhecido";
                string classGuid = GetRegString(set, ref data, SPDRP_CLASSGUID) ?? data.ClassGuid.ToString("B");
                string driverKey = GetRegString(set, ref data, SPDRP_DRIVER) ?? "";
                string[] hwIds = GetRegMultiString(set, ref data, SPDRP_HARDWAREID);
                string[] compatIds = GetRegMultiString(set, ref data, SPDRP_COMPATIBLEIDS);

                uint statusFlags = 0, problemCode = 0;
                bool gotNode = CM_Get_DevNode_Status(out statusFlags, out problemCode, data.DevInst, 0) == 0;
                bool hasProblem = gotNode && (statusFlags & DN_HAS_PROBLEM) != 0;
                bool isStarted = gotNode && (statusFlags & DN_STARTED) != 0;

                var drvMeta = ReadDriverClassMetadata(driverKey);
                bool hasInf = !string.IsNullOrWhiteSpace(drvMeta.InfName);
                bool isUnknown = devClass.Equals("Unknown", StringComparison.OrdinalIgnoreCase)
                              || name.Contains("Dispositivo desconhecido", StringComparison.OrdinalIgnoreCase)
                              || name.Contains("Unknown device", StringComparison.OrdinalIgnoreCase);

                string category = MapFriendlyCategory(devClass, name, hwIds);
                bool isCritical = CriticalCategories.Contains(devClass)
                               || category is "Placa de Vídeo" or "Rede (Ethernet / Wi-Fi)" or "Armazenamento (SATA / NVMe)" or "Chipset / Sistema";

                var (status, detail, stateText) = ClassifyDevice(
                    hasInf, isUnknown, hasProblem, (int)problemCode, isStarted, drvMeta);

                string? url = ResolveOfficialSupportUrl(mfg, hwIds, boardMaker);

                devices.Add(new DriverDeviceInfo(
                    InstanceId: instanceId,
                    Name: name,
                    Manufacturer: mfg,
                    Model: !string.IsNullOrWhiteSpace(desc) ? desc : name,
                    Category: category,
                    ClassGuid: classGuid,
                    HardwareIds: hwIds,
                    CompatibleIds: compatIds,
                    DriverVersion: drvMeta.Version ?? "Não instalado",
                    DriverDate: drvMeta.Date ?? "Não disponível",
                    Provider: drvMeta.Provider ?? "Não disponível",
                    InfName: drvMeta.InfName ?? "Nenhum",
                    Signer: drvMeta.SignerText,
                    IsSigned: drvMeta.IsSigned,
                    DeviceState: stateText,
                    ProblemCode: (int)problemCode,
                    WindowsCompatibility: winCompat,
                    Status: status,
                    StatusDetail: detail,
                    OfficialSupportUrl: url,
                    IsCriticalCategory: isCritical));
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        return devices
            .OrderBy(d => StatusOrder(d.Status))
            .ThenBy(d => d.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    static int StatusOrder(DriverStatus s) => s switch
    {
        DriverStatus.MissingDriver => 0,
        DriverStatus.UnknownDevice => 1,
        DriverStatus.Problem => 2,
        DriverStatus.UpdateAvailable => 3,
        DriverStatus.OptionalDriver => 4,
        DriverStatus.CannotVerify => 5,
        _ => 6,
    };

    static (DriverStatus Status, string Detail, string StateText) ClassifyDevice(
        bool hasInf, bool isUnknown, bool hasProblem, int problemCode, bool isStarted, DriverClassMeta meta)
    {
        if (isUnknown || problemCode == 28) // CM_PROB_FAILED_INSTALL (driver ausente)
        {
            return isUnknown
                ? (DriverStatus.UnknownDevice, "Dispositivo desconhecido sem driver instalado (Código 28).", "Sem driver")
                : (DriverStatus.MissingDriver, "Driver ausente para este dispositivo (Código 28).", "Driver ausente");
        }

        if (hasProblem && problemCode != 0)
        {
            return (DriverStatus.Problem, $"O Windows reportou problema no dispositivo (Código {problemCode}).", $"Erro {problemCode}");
        }

        if (!hasInf)
        {
            return (DriverStatus.MissingDriver, "Nenhum pacote INF associado a este dispositivo.", "Sem INF");
        }

        string state = isStarted ? "Funcionando normalmente" : "Conectado (inativo/pausado)";
        if (string.IsNullOrWhiteSpace(meta.Version))
        {
            return (DriverStatus.CannotVerify, "Pacote INF presente, mas a versão do driver não pôde ser lida.", state);
        }

        return (DriverStatus.Updated, "Driver instalado e operando sem erros reportados pelo Windows.", state);
    }

    sealed record DriverClassMeta(string? Version, string? Date, string? Provider, string? InfName, bool IsSigned, string SignerText);

    static DriverClassMeta ReadDriverClassMetadata(string driverKey)
    {
        if (string.IsNullOrWhiteSpace(driverKey))
            return new(null, null, null, null, false, "Sem assinatura verificada");
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + driverKey);
            if (k == null) return new(null, null, null, null, false, "Sem assinatura verificada");

            string? ver = k.GetValue("DriverVersion")?.ToString()?.Trim();
            string? date = k.GetValue("DriverDate")?.ToString()?.Trim();
            string? prov = k.GetValue("ProviderName")?.ToString()?.Trim();
            string? inf = k.GetValue("InfPath")?.ToString()?.Trim();

            bool inbox = !string.IsNullOrWhiteSpace(inf) && !inf.StartsWith("oem", StringComparison.OrdinalIgnoreCase);
            bool hasProvider = !string.IsNullOrWhiteSpace(prov);
            bool signed = inbox || (hasProvider && !string.IsNullOrWhiteSpace(inf));
            string signer = inbox
                ? "Microsoft Windows (Driver nativo / Inbox)"
                : hasProvider ? $"Assinado / Provedor: {prov}" : "Não verificado";

            return new(ver, date, prov, inf, signed, signer);
        }
        catch
        {
            return new(null, null, null, null, false, "Não verificado");
        }
    }

    static string MapFriendlyCategory(string devClass, string name, string[] hwIds)
    {
        string joined = string.Join(" ", hwIds);
        if (devClass.Equals("Display", StringComparison.OrdinalIgnoreCase)) return "Placa de Vídeo";
        if (devClass.Equals("Processor", StringComparison.OrdinalIgnoreCase)) return "Processador";
        if (devClass.Equals("Net", StringComparison.OrdinalIgnoreCase)) return "Rede (Ethernet / Wi-Fi)";
        if (devClass.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase)) return "Bluetooth";
        if (devClass.Equals("MEDIA", StringComparison.OrdinalIgnoreCase) || devClass.Equals("AudioEndpoint", StringComparison.OrdinalIgnoreCase))
            return "Áudio";
        if (devClass.Equals("USB", StringComparison.OrdinalIgnoreCase)) return "Controladores USB";
        if (devClass.Equals("DiskDrive", StringComparison.OrdinalIgnoreCase) ||
            devClass.Equals("HDC", StringComparison.OrdinalIgnoreCase) ||
            devClass.Equals("SCSIAdapter", StringComparison.OrdinalIgnoreCase) ||
            joined.Contains("NVME", StringComparison.OrdinalIgnoreCase))
            return "Armazenamento (SATA / NVMe)";
        if (devClass.Equals("HIDClass", StringComparison.OrdinalIgnoreCase) ||
            devClass.Equals("Keyboard", StringComparison.OrdinalIgnoreCase) ||
            devClass.Equals("Mouse", StringComparison.OrdinalIgnoreCase))
            return "Teclado, Mouse e HID";
        if (devClass.Equals("Monitor", StringComparison.OrdinalIgnoreCase)) return "Monitores";
        if (devClass.Equals("Camera", StringComparison.OrdinalIgnoreCase) || devClass.Equals("Image", StringComparison.OrdinalIgnoreCase))
            return "Webcam e Câmera";
        if (devClass.Equals("Printer", StringComparison.OrdinalIgnoreCase)) return "Impressoras";
        if (devClass.Equals("System", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("PCI", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Chipset", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("SMBus", StringComparison.OrdinalIgnoreCase))
            return "Chipset / Sistema";
        if (devClass.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) return "Dispositivos Desconhecidos";
        return string.IsNullOrWhiteSpace(devClass) ? "Outros Plug and Play" : devClass;
    }

    public static string? ResolveOfficialSupportUrl(string manufacturer, string[] hwIds, string? boardMaker)
    {
        string all = (manufacturer + " " + string.Join(" ", hwIds)).ToUpperInvariant();

        if (all.Contains("VEN_10DE") || all.Contains("NVIDIA"))
            return "https://www.nvidia.com/Download/index.aspx";
        if (all.Contains("VEN_1002") || all.Contains("VEN_1022") || all.Contains("AMD") || all.Contains("ADVANCED MICRO DEVICES"))
            return "https://www.amd.com/en/support";
        if (all.Contains("VEN_8086") || all.Contains("INTEL"))
            return "https://www.intel.com/content/www/us/en/download-center/home.html";
        if (all.Contains("VEN_10EC") || all.Contains("REALTEK"))
            return "https://www.realtek.com/Download/Index";
        if (all.Contains("VEN_14C3") || all.Contains("MEDIATEK"))
            return "https://www.mediatek.com/";
        if (all.Contains("VEN_17CB") || all.Contains("VEN_168C") || all.Contains("QUALCOMM") || all.Contains("ATHEROS"))
            return "https://www.qualcomm.com/support";
        if (all.Contains("VEN_14E4") || all.Contains("BROADCOM"))
            return "https://www.broadcom.com/support/download-search";

        if (!string.IsNullOrWhiteSpace(boardMaker))
        {
            string bm = boardMaker.ToUpperInvariant();
            if (bm.Contains("ASUS")) return "https://www.asus.com/support/Download-Center/";
            if (bm.Contains("GIGABYTE")) return "https://www.gigabyte.com/Support";
            if (bm.Contains("MSI") || bm.Contains("MICRO-STAR")) return "https://www.msi.com/support";
            if (bm.Contains("ASROCK")) return "https://www.asrock.com/support/index.asp";
            if (bm.Contains("DELL")) return "https://www.dell.com/support/home/";
            if (bm.Contains("LENOVO")) return "https://pcsupport.lenovo.com/";
            if (bm.Contains("HP") || bm.Contains("HEWLETT")) return "https://support.hp.com/";
            if (bm.Contains("ACER")) return "https://www.acer.com/support";
        }
        return null;
    }

    static string GetInstanceId(IntPtr set, ref SP_DEVINFO_DATA data)
    {
        var sb = new StringBuilder(512);
        return SetupDiGetDeviceInstanceIdW(set, ref data, sb, sb.Capacity, out _) ? sb.ToString() : "";
    }

    static string? GetRegString(IntPtr set, ref SP_DEVINFO_DATA data, int prop)
    {
        SetupDiGetDeviceRegistryPropertyW(set, ref data, prop, out _, null, 0, out int req);
        if (req <= 2) return null;
        var buf = new byte[req];
        if (!SetupDiGetDeviceRegistryPropertyW(set, ref data, prop, out _, buf, buf.Length, out _))
            return null;
        return Encoding.Unicode.GetString(buf).TrimEnd('\0', ' ');
    }

    static string[] GetRegMultiString(IntPtr set, ref SP_DEVINFO_DATA data, int prop)
    {
        SetupDiGetDeviceRegistryPropertyW(set, ref data, prop, out _, null, 0, out int req);
        if (req <= 2) return Array.Empty<string>();
        var buf = new byte[req];
        if (!SetupDiGetDeviceRegistryPropertyW(set, ref data, prop, out _, buf, buf.Length, out _))
            return Array.Empty<string>();
        return Encoding.Unicode.GetString(buf)
            .Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToArray();
    }
}
