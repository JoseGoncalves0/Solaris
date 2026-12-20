using System.IO;

namespace Solaris.App.Services;

public static class AppPaths
{
    // Keep the existing location when running inside the source tree.
    public static string Data { get; } = Find();

    static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PROGRESSO_PROJETO.md")))
                return Path.Combine(dir.FullName, "config", "dados", Environment.MachineName, Environment.UserName);
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SOLARIS");
    }

    // Copy old portable data without overwriting or removing either copy.
    public static string? CopyLegacyData()
    {
        string legacy = Path.Combine(AppContext.BaseDirectory, "config", "dados", Environment.MachineName, Environment.UserName);
        return CopyPortableData(legacy, Data);
    }

    public static string? CopyPortableData(string legacy, string destinationRoot)
    {
        if (!Directory.Exists(legacy) || Path.GetFullPath(legacy).Equals(Path.GetFullPath(destinationRoot), StringComparison.OrdinalIgnoreCase))
            return null;
        try
        {
            string marker = Path.Combine(destinationRoot, ".portable-data-copied");
            if (File.Exists(marker)) return null;
            foreach (string file in Directory.EnumerateFiles(legacy, "*", SearchOption.AllDirectories))
            {
                string destination = Path.Combine(destinationRoot, Path.GetRelativePath(legacy, file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                if (!File.Exists(destination)) File.Copy(file, destination);
            }
            Directory.CreateDirectory(destinationRoot);
            File.WriteAllText(marker, DateTimeOffset.UtcNow.ToString("O"));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "Não foi possível copiar todos os dados portáteis anteriores. Os arquivos originais foram preservados. " + ex.Message;
        }
    }
}
