using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Solaris.Optimizations;

/// Valores DWORD em HKEY_CURRENT_USER. Os caminhos são fixos no catálogo.
public sealed class RegistryTweak : Tweak
{
    public required (string Path, string Name, int Value)[] Values { get; init; }

    static string Key(string path, string name) => path + "|" + name;

    public override State Target
    {
        get
        {
            var s = new State();
            foreach (var v in Values) s[Key(v.Path, v.Name)] = v.Value.ToString();
            return s;
        }
    }

    public override State Read()
    {
        var s = new State();
        foreach (var v in Values)
        {
            using var k = Registry.CurrentUser.OpenSubKey(v.Path);
            var raw = k?.GetValue(v.Name);
            if (raw == null) { s[Key(v.Path, v.Name)] = null; continue; }
            if (k!.GetValueKind(v.Name) != RegistryValueKind.DWord)
                throw new InvalidDataException($"O valor {v.Name} existe com um tipo inesperado. Nada será alterado.");
            s[Key(v.Path, v.Name)] = ((int)raw).ToString();
        }
        return s;
    }

    public override Task WriteAsync(State state)
    {
        var allowed = Values.Select(v => Key(v.Path, v.Name)).ToHashSet();
        if (state.Count != allowed.Count || !state.Keys.All(allowed.Contains))
            throw new InvalidDataException("O backup não corresponde a esta otimização.");
        foreach (var value in state.Values)
            if (value != null && !int.TryParse(value, out _))
                throw new InvalidDataException("O backup contém um valor inválido.");

        foreach (var v in Values)
        {
            var value = state[Key(v.Path, v.Name)];
            if (value == null)
            {
                using var k = Registry.CurrentUser.OpenSubKey(v.Path, writable: true);
                k?.DeleteValue(v.Name, throwOnMissingValue: false);
            }
            else
            {
                using var k = Registry.CurrentUser.CreateSubKey(v.Path);
                k.SetValue(v.Name, int.Parse(value), RegistryValueKind.DWord);
            }
        }
        return Task.CompletedTask;
    }
}

/// Valores REG_SZ em HKEY_CURRENT_USER com validação de conjunto permitido.
public sealed class RegistryStringTweak : Tweak
{
    public required (string Path, string Name, string Value)[] Values { get; init; }
    public string[]? AllowedValues { get; init; }

    static string Key(string path, string name) => path + "|" + name;

    public override State Target
    {
        get
        {
            var s = new State();
            foreach (var v in Values) s[Key(v.Path, v.Name)] = v.Value;
            return s;
        }
    }

    public override State Read()
    {
        var s = new State();
        foreach (var v in Values)
        {
            using var k = Registry.CurrentUser.OpenSubKey(v.Path);
            var raw = k?.GetValue(v.Name);
            if (raw == null) { s[Key(v.Path, v.Name)] = null; continue; }
            if (k!.GetValueKind(v.Name) != RegistryValueKind.String || raw is not string str)
                throw new InvalidDataException($"O valor {v.Name} existe com um tipo inesperado. Nada será alterado.");
            s[Key(v.Path, v.Name)] = str;
        }
        return s;
    }

    public override Task WriteAsync(State state)
    {
        var allowedKeys = Values.Select(v => Key(v.Path, v.Name)).ToHashSet();
        if (state.Count != allowedKeys.Count || !state.Keys.All(allowedKeys.Contains))
            throw new InvalidDataException("O backup não corresponde a esta otimização.");

        if (AllowedValues != null)
        {
            foreach (var value in state.Values)
                if (value != null && !AllowedValues.Contains(value, StringComparer.Ordinal))
                    throw new InvalidDataException("O backup contém um valor não permitido.");
        }

        foreach (var v in Values)
        {
            var value = state[Key(v.Path, v.Name)];
            if (value == null)
            {
                using var k = Registry.CurrentUser.OpenSubKey(v.Path, writable: true);
                k?.DeleteValue(v.Name, throwOnMissingValue: false);
            }
            else
            {
                using var k = Registry.CurrentUser.CreateSubKey(v.Path);
                k.SetValue(v.Name, value, RegistryValueKind.String);
            }
        }
        return Task.CompletedTask;
    }
}
