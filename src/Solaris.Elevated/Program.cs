using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Solaris.Elevated;

// Códigos de saída:
// 0 = ok e verificado
// 2 = pedido recusado pela lista fechada
// 3 = falha
// 4 = cancelado pelo usuário
// 5 = nada a fazer
// 6 = limpeza parcial
// 7 = Proteção do Sistema desabilitada (ponto de restauração)
// 8 = Limite de frequência de ponto de restauração (24h do Windows)
// 9 = Bloqueado por mecanismo de proteção/política do Windows ou falta de assinatura válida
// 10 = Operação concluída com sucesso, mas requer reinicialização do sistema (3010)
static class Program
{
    static int Main(string[] args)
    {
        try
        {
            return Policy.Classify(args) switch
            {
                Kind.Service => Run("sc.exe", "config", args[0].Substring("service:".Length), "start=", args[1]),
                Kind.Appraiser => Run("schtasks.exe", "/Change", "/TN",
                    @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser",
                    args[1] == "enabled" ? "/Enable" : "/Disable"),
                Kind.Hags => Hags(args[1]),
                Kind.Sfc => Sfc(),
                Kind.CleanWindowsTemp => CleanWindowsTemp(),
                Kind.RestorePoint => CreateRestorePoint(),
                Kind.SsdTrim => SetSsdTrim(args[1] == "enable"),
                Kind.OptimizeDrive => OptimizeDrive(args[1]),
                Kind.Defender => SetDefenderRealtime(args[1] == "enable"),
                Kind.WuPause => SetWindowsUpdatePause(args[1]),
                Kind.Hvci => SetHvci(args[1] == "enable"),
                Kind.DriverExport => ExportDrivers(args[1]),
                Kind.DriverInstall => InstallDriver(args[1]),
                _ => 2,
            };
        }
        catch { return 3; }
    }

    static int Run(string tool, params string[] args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, tool))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        if (!p.WaitForExit(30000)) { p.Kill(); return 3; }
        return p.ExitCode == 0 ? 0 : 3;
    }

    static (int Code, string Output, string Error) RunPowerShell(string script, int timeoutMs = 60000)
    {
        var ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var psi = new ProcessStartInfo(ps)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", script })
            psi.ArgumentList.Add(a);

        using var p = Process.Start(psi)!;
        var outTask = p.StandardOutput.ReadToEndAsync();
        var errTask = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs)) { p.Kill(); return (3, "", "Timeout"); }
        return (p.ExitCode, outTask.Result, errTask.Result);
    }

    static int Hags(string value)
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", writable: true);
        if (k == null) return 3;
        if (value == "absent") k.DeleteValue("HwSchMode", false);
        else k.SetValue("HwSchMode", int.Parse(value, CultureInfo.InvariantCulture), RegistryValueKind.DWord);
        return 0;
    }

    static int Sfc()
    {
        var sys = Environment.SystemDirectory;
        var psi = new ProcessStartInfo(Path.Combine(sys, "cmd.exe"), "/d /c \"\"" + Path.Combine(sys, "sfc.exe") + "\" /scannow & pause\"")
            { UseShellExecute = true, WorkingDirectory = sys };
        return Process.Start(psi) != null ? 0 : 3;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int MessageBoxW(IntPtr hwnd, string text, string caption, uint type);

    // Só arquivos soltos na raiz de Windows\Temp, sem entrar em subpastas.
    static int CleanWindowsTemp()
    {
        var dir = new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"));
        if (!dir.Exists || dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) return 3;
        var limit = DateTime.UtcNow.AddHours(-24);
        var opts = new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        List<FileInfo> files = dir.EnumerateFiles("*", opts).Where(f => f.LastWriteTimeUtc < limit).ToList();
        if (files.Count == 0) return 5;
        double mb = files.Sum(f => f.Length) / 1048576.0;
        string text = $"{files.Count} arquivo(s), {mb:0.#} MB, em {dir.FullName}\n" +
                      "(somente arquivos soltos nessa pasta, sem alteração há mais de 24 h)\n\nApagar? Isso não pode ser desfeito.";
        const uint YesNo = 0x4, Warning = 0x30, DefaultNo = 0x100, TopMost = 0x40000;
        if (MessageBoxW(IntPtr.Zero, text, "SOLARIS - Temporários do Windows", YesNo | Warning | DefaultNo | TopMost) != 6) return 4;
        int deleted = 0;
        foreach (var f in files)
        {
            try { f.Delete(); deleted++; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        if (deleted == files.Count) return 0;
        return deleted > 0 ? 6 : 3;
    }

    static int CreateRestorePoint()
    {
        using (var sr = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore"))
        {
            if (sr?.GetValue("DisableSR") is int d && d == 1) return 7;
        }

        const string script = @"
$ErrorActionPreference = 'Stop'
$sysDrive = $env:SystemDrive + '\'
$srKey = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SPP\Clients' -ErrorAction SilentlyContinue
$clients = $srKey.'{09F7EDC5-294E-4180-AFEF-FBBD997373A8}'
if (-not $clients -or ($clients -join ';') -notmatch [regex]::Escape($env:SystemDrive)) {
    # Ainda tenta verificar via WMI/Checkpoint se a proteção estiver habilitada por outra chave
}
$desc = 'SOLARIS - Antes das otimizações - ' + (Get-Date -Format 'dd/MM/yyyy HH:mm:ss')
$before = @(Get-ComputerRestorePoint -ErrorAction SilentlyContinue | Select-Object -ExpandProperty SequenceNumber)
$beforeMax = if ($before.Count -gt 0) { ($before | Measure-Object -Maximum).Maximum } else { 0 }
$warn = $null
try {
    Checkpoint-Computer -Description $desc -RestorePointType 'MODIFY_SETTINGS' -WarningVariable warn -WarningAction SilentlyContinue
} catch {
    $msg = $_.Exception.Message
    if ($msg -match 'disabled|desabilitad|desativad|0x81000203|service cannot be started') { exit 7 }
    exit 3
}
if ($warn) {
    $w = ($warn | Out-String)
    if ($w -match '1440|frequency|frequência|24') { exit 8 }
    if ($w -match 'disabled|desabilitad|desativad') { exit 7 }
}
$after = @(Get-ComputerRestorePoint -ErrorAction SilentlyContinue | Select-Object -ExpandProperty SequenceNumber)
$afterMax = if ($after.Count -gt 0) { ($after | Measure-Object -Maximum).Maximum } else { 0 }
if ($afterMax -gt $beforeMax) { exit 0 }
exit 3";
        var (code, _, _) = RunPowerShell(script, 120000);
        return code is 0 or 7 or 8 ? code : 3;
    }

    static int SetSsdTrim(bool enable)
    {
        int code = Run("fsutil.exe", "behavior", "set", "DisableDeleteNotify", enable ? "0" : "1");
        if (code != 0) return 3;
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "fsutil.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        };
        foreach (var a in new[] { "behavior", "query", "DisableDeleteNotify" }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        string output = p.StandardOutput.ReadToEnd();
        p.WaitForExit(10000);
        string wanted = enable ? "= 0" : "= 1";
        return output.Contains(wanted, StringComparison.Ordinal) ? 0 : 3;
    }

    static int OptimizeDrive(string drive)
    {
        var di = new DriveInfo(drive + "\\");
        if (!di.IsReady || di.DriveType != DriveType.Fixed) return 2;
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "defrag.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add(drive);
        psi.ArgumentList.Add("/O");
        using var p = Process.Start(psi)!;
        if (!p.WaitForExit(300000)) { p.Kill(); return 3; }
        return p.ExitCode == 0 ? 0 : 3;
    }

    static int SetDefenderRealtime(bool enable)
    {
        string targetBool = enable ? "$false" : "$true";
        string expectedRunning = enable ? "$true" : "$false";
        string script = $@"
$ErrorActionPreference = 'Stop'
$st = Get-MpComputerStatus
if ({targetBool} -and $st.IsTamperProtected) {{ exit 9 }}
try {{
    Set-MpPreference -DisableRealtimeMonitoring {targetBool}
}} catch {{
    exit 9
}}
Start-Sleep -Milliseconds 350
$after = Get-MpComputerStatus
if ($after.RealTimeProtectionEnabled -eq {expectedRunning}) {{ exit 0 }}
exit 9";
        var (code, _, _) = RunPowerShell(script, 30000);
        return code is 0 or 9 ? code : 3;
    }

    static int SetWindowsUpdatePause(string arg)
    {
        using (var pol = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate"))
        {
            if (pol?.GetValue("SetDisableUXWUAccess") is int v && v == 1) return 9;
        }

        const string path = @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";
        using var k = Registry.LocalMachine.CreateSubKey(path);
        if (k == null) return 3;

        string[] keys =
        {
            "PauseFeatureUpdatesStartTime",
            "PauseFeatureUpdatesEndTime",
            "PauseQualityUpdatesStartTime",
            "PauseQualityUpdatesEndTime",
            "PauseUpdatesStartTime",
            "PauseUpdatesExpiryTime",
        };

        if (arg == "clear")
        {
            foreach (var name in keys) k.DeleteValue(name, throwOnMissingValue: false);
            return k.GetValue("PauseUpdatesExpiryTime") == null ? 0 : 3;
        }

        int days = int.Parse(arg, CultureInfo.InvariantCulture);
        var now = DateTime.UtcNow;
        var expiry = now.AddDays(days);
        string startIso = now.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        string endIso = expiry.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

        k.SetValue("PauseFeatureUpdatesStartTime", startIso, RegistryValueKind.String);
        k.SetValue("PauseFeatureUpdatesEndTime", endIso, RegistryValueKind.String);
        k.SetValue("PauseQualityUpdatesStartTime", startIso, RegistryValueKind.String);
        k.SetValue("PauseQualityUpdatesEndTime", endIso, RegistryValueKind.String);
        k.SetValue("PauseUpdatesStartTime", startIso, RegistryValueKind.String);
        k.SetValue("PauseUpdatesExpiryTime", endIso, RegistryValueKind.String);

        var readBack = k.GetValue("PauseUpdatesExpiryTime") as string;
        return readBack == endIso ? 0 : 3;
    }

    static int SetHvci(bool enable)
    {
        const string path = @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity";
        using var k = Registry.LocalMachine.CreateSubKey(path);
        if (k == null) return 3;
        int target = enable ? 1 : 0;
        k.SetValue("Enabled", target, RegistryValueKind.DWord);
        return k.GetValue("Enabled") is int v && v == target ? 0 : 3;
    }

    static int ExportDrivers(string destination)
    {
        var dir = Directory.CreateDirectory(destination);
        if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) return 2;

        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "pnputil.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("/export-driver");
        psi.ArgumentList.Add("*");
        psi.ArgumentList.Add(dir.FullName);

        using var p = Process.Start(psi)!;
        if (!p.WaitForExit(300000)) { p.Kill(); return 3; }
        return p.ExitCode == 0 ? 0 : 3;
    }

    static int InstallDriver(string infPath)
    {
        var fi = new FileInfo(infPath);
        if (!fi.Exists || fi.Attributes.HasFlag(FileAttributes.ReparsePoint)) return 2;
        if (fi.Directory == null || fi.Directory.Attributes.HasFlag(FileAttributes.ReparsePoint)) return 2;

        // Verifica se existe arquivo .cat na pasta com assinatura digital válida antes de instalar.
        var cats = fi.Directory.GetFiles("*.cat", SearchOption.TopDirectoryOnly);
        if (cats.Length == 0) return 9;

        string catArgs = string.Join(" ", cats.Select(c => $"'{c.FullName.Replace("'", "''")}'"));
        string checkSigScript = $@"
$ok = $false
foreach ($f in @({catArgs})) {{
    $sig = Get-AuthenticodeSignature -FilePath $f -ErrorAction SilentlyContinue
    if ($sig -and $sig.Status -eq 'Valid') {{ $ok = $true; break }}
}}
if ($ok) {{ exit 0 }} else {{ exit 9 }}";
        var (sigCode, _, _) = RunPowerShell(checkSigScript, 20000);
        if (sigCode != 0) return 9;

        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "pnputil.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("/add-driver");
        psi.ArgumentList.Add(fi.FullName);
        psi.ArgumentList.Add("/install");

        using var p = Process.Start(psi)!;
        if (!p.WaitForExit(180000)) { p.Kill(); return 3; }

        // 0 = sucesso; 3010 = ERROR_SUCCESS_REBOOT_REQUIRED
        if (p.ExitCode == 0) return 0;
        if (p.ExitCode == 3010) return 10;
        return 3;
    }
}
