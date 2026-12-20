using System.Globalization;
using System.IO;

namespace Solaris.App.Services;

public static class AccentPreferences
{
    public const string DefaultHex = "#FF7A1A";

    public static bool TryNormalize(string? text, out string hex)
    {
        hex = DefaultHex;
        string value = (text ?? "").Trim();
        if (value.StartsWith('#')) value = value[1..];
        if (value.Length != 6 || !uint.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _))
            return false;
        hex = "#" + value.ToUpperInvariant();
        return true;
    }

    public static string Load(string path)
    {
        try { return File.Exists(path) && TryNormalize(File.ReadAllText(path), out string hex) ? hex : DefaultHex; }
        catch (IOException) { return DefaultHex; }
        catch (UnauthorizedAccessException) { return DefaultHex; }
    }

    public static void Save(string path, string value)
    {
        if (!TryNormalize(value, out string hex)) throw new ArgumentException("Cor HEX inválida.", nameof(value));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, hex);
    }
}
