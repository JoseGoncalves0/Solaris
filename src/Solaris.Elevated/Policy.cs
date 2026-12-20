using System;
using System.IO;

namespace Solaris.Elevated;

public enum Kind
{
    Invalid,
    Service,
    Hags,
    Appraiser,
    Sfc,
    CleanWindowsTemp,
    RestorePoint,
    SsdTrim,
    OptimizeDrive,
    Defender,
    WuPause,
    Hvci,
    DriverExport,
    DriverInstall,
}

/// Lista fechada. Qualquer combinação fora daqui é recusada antes de tocar no Windows.
public static class Policy
{
    public static Kind Classify(string[] args)
    {
        if (args.Length == 1)
        {
            return args[0] switch
            {
                "sfc" => Kind.Sfc,
                "clean-windows-temp" => Kind.CleanWindowsTemp,
                "restore-point" => Kind.RestorePoint,
                _ => Kind.Invalid,
            };
        }
        if (args.Length != 2) return Kind.Invalid;
        if (args[0] == "optimize-drive" && IsDriveLetter(args[1])) return Kind.OptimizeDrive;
        if (args[0] == "driver-export" && IsSafeExportPath(args[1])) return Kind.DriverExport;
        if (args[0] == "driver-install" && IsSafeInfPath(args[1])) return Kind.DriverInstall;

        return (args[0], args[1]) switch
        {
            ("service:SysMain" or "service:WSearch", "auto" or "delayed-auto" or "demand" or "disabled") => Kind.Service,
            ("hags", "absent" or "1" or "2") => Kind.Hags,
            ("appraiser", "enabled" or "disabled") => Kind.Appraiser,
            ("ssd-trim", "enable" or "disable") => Kind.SsdTrim,
            ("defender", "enable" or "disable") => Kind.Defender,
            ("wupause", "clear" or "1" or "7" or "14" or "30") => Kind.WuPause,
            ("hvci", "enable" or "disable") => Kind.Hvci,
            _ => Kind.Invalid,
        };
    }

    static bool IsDriveLetter(string s) =>
        s.Length == 2 && char.IsAsciiLetter(s[0]) && s[1] == ':';

    static bool IsSafeExportPath(string s)
    {
        if (string.IsNullOrWhiteSpace(s) || !Path.IsPathFullyQualified(s)) return false;
        try
        {
            string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(s));
            string root = Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full) ?? "");
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase)) return false;
            string win = Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            if (full.StartsWith(win, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
        catch { return false; }
    }

    static bool IsSafeInfPath(string s)
    {
        if (string.IsNullOrWhiteSpace(s) || !Path.IsPathFullyQualified(s)) return false;
        try
        {
            string full = Path.GetFullPath(s);
            return full.EndsWith(".inf", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }
}
