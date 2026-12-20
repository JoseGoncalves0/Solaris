using System;
using System.IO;
using Microsoft.Win32;
using Solaris.App.Controls;

namespace Solaris.App.Services;

public static class AppSettings
{
    static string Flag => Path.Combine(AppPaths.Data, "sem-animacoes");
    static string AccentPath => Path.Combine(AppPaths.Data, "aparencia.hex");
    static string ModePath => Path.Combine(AppPaths.Data, "aparencia.modo");
    public static bool ReadLightMode()
    {
        try { return File.Exists(ModePath) && File.ReadAllText(ModePath).Trim() == "claro"; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
    public static void SaveLightMode(bool light)
    {
        Directory.CreateDirectory(AppPaths.Data);
        File.WriteAllText(ModePath, light ? "claro" : "escuro");
    }
    public static string ReadAccent() => AccentPreferences.Load(AccentPath);
    public static void SaveAccent(string hex) => AccentPreferences.Save(AccentPath, hex);

    public static void Load() => Fx.Enabled = !File.Exists(Flag);

    public static void SetAnimations(bool on)
    {
        Directory.CreateDirectory(AppPaths.Data);
        if (on) File.Delete(Flag); else File.WriteAllText(Flag, "");
        Fx.Enabled = on;
    }

    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string Command => "\"" + Environment.ProcessPath + "\"";

    public static bool DisabledByWindows
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
            return k?.GetValue("SOLARIS") is byte[] b && b.Length > 0 && (b[0] & 1) == 1;
        }
    }

    public static bool StartsWithWindows
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(Run);
            return k?.GetValue("SOLARIS") as string == Command;
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(Run);
            if (value) k.SetValue("SOLARIS", Command);
            else k.DeleteValue("SOLARIS", false);
        }
    }
}
