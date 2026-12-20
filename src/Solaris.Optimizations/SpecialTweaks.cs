using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Solaris.Optimizations;

/// Altera só o item SwapEffectUpgradeEnable dentro da string do DirectX, preservando o resto.
public sealed class WindowedGamesTweak : Tweak
{
    const string Path_ = @"Software\Microsoft\DirectX\UserGpuPreferences";
    const string ValueName = "DirectXUserGlobalSettings";
    const string Token = "SwapEffectUpgradeEnable";

    public override State Target => new() { [Token] = "1" };

    static string[] Parts()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Path_);
        var raw = k?.GetValue(ValueName);
        if (raw == null) return Array.Empty<string>();
        if (raw is not string s) throw new InvalidDataException("Configuração do DirectX em formato inesperado.");
        return s.Split(';', StringSplitOptions.RemoveEmptyEntries);
    }

    static bool IsToken(string part) => part.StartsWith(Token + "=", StringComparison.OrdinalIgnoreCase);

    public override State Read()
    {
        var part = Parts().LastOrDefault(IsToken);
        var v = part?.Substring(Token.Length + 1);
        if (v != null && v != "0" && v != "1")
            throw new InvalidDataException("SwapEffectUpgradeEnable tem um valor inesperado. Nada será alterado.");
        return new State { [Token] = v };
    }

    public override Task WriteAsync(State state)
    {
        if (state.Count != 1 || !state.TryGetValue(Token, out var value) || (value != null && value != "0" && value != "1"))
            throw new InvalidDataException("Valor inválido para jogos em janela.");
        var parts = Parts().Where(p => !IsToken(p)).ToList();
        if (value != null) parts.Add(Token + "=" + value);
        using var k = Registry.CurrentUser.CreateSubKey(Path_);
        if (parts.Count == 0) k.DeleteValue(ValueName, false);
        else k.SetValue(ValueName, string.Join(";", parts) + ";", RegistryValueKind.String);
        return Task.CompletedTask;
    }
}

public sealed class PowerPlanTweak : Tweak
{
    const string HighPerformance = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

    [DllImport("powrprof.dll")]
    static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr guid);
    [DllImport("powrprof.dll")]
    static extern uint PowerSetActiveScheme(IntPtr root, ref Guid guid);
    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr mem);

    public override State Target => new() { ["plano"] = HighPerformance };

    public override State Read()
    {
        uint r = PowerGetActiveScheme(IntPtr.Zero, out var p);
        if (r != 0) throw new Win32Exception((int)r);
        try { return new State { ["plano"] = Marshal.PtrToStructure<Guid>(p).ToString() }; }
        finally { LocalFree(p); }
    }

    public override Task WriteAsync(State state)
    {
        if (state.Count != 1 || !state.TryGetValue("plano", out var text) || !Guid.TryParse(text, out var guid))
            throw new InvalidDataException("Plano de energia inválido.");
        uint r = PowerSetActiveScheme(IntPtr.Zero, ref guid);
        if (r != 0) throw new InvalidOperationException(
            $"O Windows recusou a troca do plano (código {r}). Alguns notebooks não oferecem o plano Alto desempenho.");
        return Task.CompletedTask;
    }
}
