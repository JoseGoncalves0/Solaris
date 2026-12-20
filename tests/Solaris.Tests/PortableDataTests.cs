using System.IO;
using Solaris.App.Services;

static class PortableDataTests
{
    public static void Run(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("solaris-migration-").FullName;
        string source = Path.Combine(root, "source");
        string target = Path.Combine(root, "target");
        try
        {
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(source, "settings"), "old");
            File.WriteAllText(Path.Combine(source, "history"), "history");
            File.WriteAllText(Path.Combine(target, "settings"), "current");
            check(AppPaths.CopyPortableData(source, target) == null, "copia dados portáteis");
            check(File.ReadAllText(Path.Combine(target, "settings")) == "current", "preserva dados existentes");
            check(File.ReadAllText(Path.Combine(target, "history")) == "history" &&
                File.Exists(Path.Combine(source, "history")), "preserva origem e histórico");
            File.WriteAllText(Path.Combine(source, "history"), "changed");
            AppPaths.CopyPortableData(source, target);
            check(File.ReadAllText(Path.Combine(target, "history")) == "history", "não repete migração concluída");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
