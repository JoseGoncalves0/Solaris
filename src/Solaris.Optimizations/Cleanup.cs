using System;
using System.Collections.Generic;
using System.IO;

namespace Solaris.Optimizations;

public sealed record CleanupPlan(string Root, List<string> Files, long Bytes);

/// Limpeza sem privilégio de admin, só em pastas calculadas pelo programa (nunca por %TEMP%).
public static class Cleanup
{
    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public static string UserTemp => Sub("Temp");
    public static string ShaderCache => Sub("D3DSCache");

    static string Sub(string name)
    {
        if (string.IsNullOrWhiteSpace(Local) || !Path.IsPathFullyQualified(Local))
            throw new InvalidOperationException("Não foi possível determinar a pasta do usuário.");
        return Path.Combine(Local, name);
    }

    public static CleanupPlan Scan(string root, TimeSpan minAge, string? exclude = null)
    {
        var files = new List<string>();
        long bytes = 0;
        var dir = new DirectoryInfo(root);
        if (!dir.Exists) return new(root, files, 0);
        if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidOperationException("A pasta é um atalho do sistema de arquivos (junção). Por segurança, nada será apagado.");

        var limit = DateTime.UtcNow - minAge;
        var opts = new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var stack = new Stack<DirectoryInfo>();
        stack.Push(dir);
        while (stack.Count > 0)
        {
            var d = stack.Pop();
            if (exclude != null && string.Equals(Path.TrimEndingDirectorySeparator(d.FullName),
                    Path.TrimEndingDirectorySeparator(Path.GetFullPath(exclude)), StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                foreach (var f in d.EnumerateFiles("*", opts))
                    if (f.LastWriteTimeUtc < limit && f.CreationTimeUtc < limit) { files.Add(f.FullName); bytes += f.Length; }
                foreach (var s in d.EnumerateDirectories("*", opts)) stack.Push(s);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return new(root, files, bytes);
    }

    /// Apaga só os arquivos listados na prévia. Pastas não são removidas.
    public static OpResult Run(CleanupPlan plan)
    {
        var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(plan.Root)) + Path.DirectorySeparatorChar;
        int ok = 0, skipped = 0;
        long freed = 0;
        foreach (var path in plan.Files)
        {
            try
            {
                var f = new FileInfo(Path.GetFullPath(path));
                if (!f.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !f.Exists || HasLink(f, plan.Root)) { skipped++; continue; }
                long size = f.Length;
                f.Delete();
                ok++; freed += size;
            }
            catch (IOException) { skipped++; }
            catch (UnauthorizedAccessException) { skipped++; }
        }
        return new(ok > 0 || plan.Files.Count == 0,
            $"{ok} arquivo(s) apagado(s), {freed / 1048576.0:0.#} MB liberados. {skipped} ignorado(s) (em uso, protegidos ou já removidos).");
    }

    static bool HasLink(FileInfo f, string root)
    {
        if (f.Attributes.HasFlag(FileAttributes.ReparsePoint)) return true;
        var stop = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        for (var d = f.Directory; d != null; d = d.Parent)
        {
            if (d.Attributes.HasFlag(FileAttributes.ReparsePoint)) return true;
            if (string.Equals(Path.TrimEndingDirectorySeparator(d.FullName), stop, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }
}
