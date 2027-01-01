using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace DesktopIsland.Services;

public enum PackageKind { Install, Update, Downgrade, Same }

/// <summary>Проверки пакета расширения до установки. Код не загружается. Без WinUI: компилируется тестами.</summary>
public static class PackageCheck
{
    /// <summary>broken: установленное не загружается, поэтому ту же версию можно поставить заново.</summary>
    public static PackageKind Kind(string? installed, string package, bool broken)
    {
        if (installed is null)
            return PackageKind.Install;

        if (!SemVer.TryParse(installed, out var old) || !SemVer.TryParse(package, out var next))
            return PackageKind.Update;

        return next.CompareTo(old) switch
        {
            > 0 => PackageKind.Update,
            < 0 => PackageKind.Downgrade,
            _ => broken ? PackageKind.Update : PackageKind.Same
        };
    }

    /// <summary>
    /// null: DLL и её зависимости из папки пригодны для x64. Иначе причина.
    /// isProvided: сборку с таким именем даёт само приложение или .NET.
    /// </summary>
    public static string? AssemblyProblem(string folder, string assembly, Func<string, bool> isProvided)
    {
        var queue = new Queue<string>([assembly]);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { assembly };

        while (queue.TryDequeue(out var file))
        {
            try
            {
                using var stream = File.OpenRead(Path.Combine(folder, file));
                using var pe = new PEReader(stream);

                if (!pe.HasMetadata)
                    return $"{file} is not a .NET assembly";

                if (!IsX64Compatible(pe.PEHeaders))
                    return $"{file} is not built for x64";

                var metadata = pe.GetMetadataReader();

                foreach (var handle in metadata.AssemblyReferences)
                {
                    string name = metadata.GetString(metadata.GetAssemblyReference(handle).Name);

                    if (isProvided(name))
                        continue;

                    string local = name + ".dll";

                    if (!File.Exists(Path.Combine(folder, local)))
                        return $"Missing dependency: {local} (required by {file})";

                    if (seen.Add(local))
                        queue.Enqueue(local);
                }
            }
            catch (Exception ex) when (ex is BadImageFormatException or IOException)
            {
                return $"{file} can't be read as a .NET assembly";
            }
        }

        return null;
    }

    private static bool IsX64Compatible(PEHeaders headers)
    {
        var machine = headers.CoffHeader.Machine;

        if (machine == Machine.Amd64)
            return true;

        // AnyCPU: I386 только с IL и без требования 32 бит (Prefers32Bit не мешает загрузке DLL)
        var flags = headers.CorHeader!.Flags;

        return machine == Machine.I386
            && flags.HasFlag(CorFlags.ILOnly)
            && (!flags.HasFlag(CorFlags.Requires32Bit) || flags.HasFlag(CorFlags.Prefers32Bit));
    }
}
