using DesktopIsland.Services;

int failed = 0, total = 0;

void Check(bool ok, string name)
{
    total++;
    if (ok) return;
    failed++;
    Console.WriteLine("FAIL: " + name);
}

SemVer V(string s) => SemVer.TryParse(s, out var v) ? v : throw new Exception("bad version " + s);

// Порядок из спецификации SemVer
string[] ordered = ["1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.beta", "1.0.0-beta", "1.0.0-beta.2",
                    "1.0.0-beta.11", "1.0.0-rc.1", "1.0.0", "1.0.1", "1.2.0", "1.10.0", "2.0.0"];

for (int i = 0; i + 1 < ordered.Length; i++)
    Check(V(ordered[i]).CompareTo(V(ordered[i + 1])) < 0, $"{ordered[i]} < {ordered[i + 1]}");

Check(V("1.0.0+a").Equals(V("1.0.0+b")), "build metadata is ignored");
Check(SemVer.FromVersion(new Version(0, 1, 6, 0)).Equals(V("0.1.6")), "core version");

foreach (string bad in new[] { "", "1", "1.0", "1.0.0.0", "01.0.0", "1.0.0-01", "v1.0.0", "1.0.0\n", "99999999999.0.0" })
    Check(!SemVer.TryParse(bad, out _), $"rejects '{bad}'");

const string Good = """
{ "id": "music", "name": "Music", "version": "0.2.0", "apiVersion": 1, "assembly": "Music.dll",
  "author": "Derspex_Gor", "website": "https://github.com/DerspexGor/DesktopIsland" }
""";

var m = ExtensionManifest.Read(Good, null, out var failure);
Check(m is { Errors.Count: 0, Author: "Derspex_Gor" } && failure is null && m.Website is not null, "good manifest");
Check(m!.Icon == ExtensionManifest.DefaultIcon, "default icon");
Check(m.CompatibilityProblem(1, V("0.2.0")) is null, "compatible");
Check(m.CompatibilityProblem(2, V("0.2.0")) is not null, "other API version");

var min = ExtensionManifest.Read("""{"id":"a","minCoreVersion":"0.3.0","maxCoreVersion":"0.4.0"}""", null, out _)!;
Check(min.CompatibilityProblem(1, V("0.2.0")) is not null, "core too old");
Check(min.CompatibilityProblem(1, V("0.5.0")) is not null, "core too new");
Check(min.CompatibilityProblem(1, V("0.3.5")) is null, "core in range");

var onlyId = ExtensionManifest.Read("""{"id":"x"}""", null, out _);
Check(onlyId is { Name: ExtensionManifest.UnknownName } && onlyId.Errors.Count == 4, "id only");

Check(ExtensionManifest.Read("{ broken", "music", out _) is { Errors.Count: 1 }, "broken JSON, id from folder");
Check(ExtensionManifest.Read("{ broken", null, out failure) is null && failure is not null, "broken JSON in zip");
Check(ExtensionManifest.Read("""{"name":"x"}""", null, out _) is null, "no id");
Check(ExtensionManifest.Read("[1]", null, out _) is null, "not an object");
Check(ExtensionManifest.Read(Good, "docker", out _)!.Errors.Count == 1, "folder mismatch");

foreach (string id in new[] { "-a", "A", "a/b", "..", "con", "com1", new string('a', 33) })
    Check(!ExtensionManifest.IsValidId(id), $"invalid id '{id}'");

var unsafeFields = ExtensionManifest.Read(
    """{"id":"a","assembly":"..\\a.dll","website":"file:///c:/x","icon":"../x.svg"}""", null, out _)!;
Check(unsafeFields.Assembly == "" && unsafeFields.Website is null && unsafeFields.Icon == ExtensionManifest.DefaultIcon,
    "unsafe values ignored");

Check(PackageCheck.Kind(null, "1.0.0", false) == PackageKind.Install, "new package");
Check(PackageCheck.Kind("1.0.0", "1.1.0", false) == PackageKind.Update, "newer");
Check(PackageCheck.Kind("1.1.0", "1.0.0", false) == PackageKind.Downgrade, "older");
Check(PackageCheck.Kind("1.0.0", "1.0.0", false) == PackageKind.Same, "same");
Check(PackageCheck.Kind("1.0.0", "1.0.0", true) == PackageKind.Update, "same but broken");
Check(PackageCheck.Kind("", "1.0.0", true) == PackageKind.Update, "installed without version");

var temp = Directory.CreateTempSubdirectory().FullName;
try
{
    string self = typeof(Program).Assembly.Location;
    File.Copy(self, Path.Combine(temp, "ok.dll"));
    File.WriteAllText(Path.Combine(temp, "bad.dll"), "not a dll");

    var arm = File.ReadAllBytes(self);
    int machine = BitConverter.ToInt32(arm, 0x3C) + 4;     // поле Machine в COFF-заголовке
    arm[machine] = 0x64; arm[machine + 1] = 0xAA;
    File.WriteAllBytes(Path.Combine(temp, "arm.dll"), arm);

    Check(PackageCheck.AssemblyProblem(temp, "ok.dll", _ => true) is null, "valid assembly");
    Check(PackageCheck.AssemblyProblem(temp, "ok.dll", _ => false)?.StartsWith("Missing dependency") == true, "missing dependency");
    Check(PackageCheck.AssemblyProblem(temp, "bad.dll", _ => true) is not null, "not an assembly");
    Check(PackageCheck.AssemblyProblem(temp, "none.dll", _ => true) is not null, "no file");
    Check(PackageCheck.AssemblyProblem(temp, "arm.dll", _ => true)?.Contains("x64") == true, "wrong architecture");
}
finally
{
    Directory.Delete(temp, recursive: true);
}

var sandbox = Directory.CreateTempSubdirectory().FullName;
try
{
    string root = Path.Combine(sandbox, "ext"), data = Path.Combine(sandbox, "data");
    var ops = new ExtensionOperations(root, data);

    string Folder(string path, string content)
    {
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path, "v.txt"), content);
        return path;
    }

    string Text(params string[] parts) => File.ReadAllText(Path.Combine([root, .. parts, "v.txt"]));

    void Run(string id)
    {
        ops.Execute(ops.Find(id)!);
        ops.Complete(id);
    }

    ops.ScheduleInstall("a", Folder(Path.Combine(sandbox, "p1"), "1"), null);
    Run("a");
    Check(Text("a") == "1" && ops.All.Count == 0, "install");

    ops.ScheduleInstall("a", Folder(Path.Combine(sandbox, "p2"), "2"), "1.0.0");
    Check(Text("a") == "1" && ops.Find("a") is not null, "pending keeps current files");
    ops.Execute(ops.Find("a")!);
    ops.Execute(ops.Find("a")!);     // прерывание до Complete: повтор безопасен
    ops.Complete("a");
    Check(Text("a") == "2" && Text(".backup", "a", "1.0.0") == "1", "update with backup, repeatable");

    ops.ScheduleInstall("a", Folder(Path.Combine(sandbox, "p3"), "3"), "2.0.0");
    Directory.CreateDirectory(Path.Combine(root, ".backup", "a"));
    Directory.Move(Path.Combine(root, "a"), Path.Combine(root, ".backup", "a", "2.0.0"));   // обрыв между переносами
    Run("a");
    Check(Text("a") == "3", "interrupted update is finished");

    ops.ScheduleInstall("a", Folder(Path.Combine(sandbox, "p4"), "4"), "3.0.0");
    ops.Cancel("a");
    Check(Text("a") == "3" && ops.All.Count == 0, "cancel");

    Folder(Path.Combine(data, "a"), "d");
    ops.ScheduleUninstall("a", "3.0.0", deleteData: false);
    Run("a");
    Check(!Directory.Exists(Path.Combine(root, "a")) && Directory.Exists(Path.Combine(data, "a"))
        && ops.Backups("a").Count == 3, "uninstall keeps data and backups");
    Check(ops.RemovedWithBackups() is ["a"], "removed extension is listed for restore");

    ops.ScheduleInstall("a", Folder(Path.Combine(sandbox, "p5"), "5"), null);
    Run("a");
    ops.ScheduleUninstall("a", "5.0.0", deleteData: true);
    Run("a");
    Check(!Directory.Exists(Path.Combine(data, "a")) && ops.Backups("a").Count == 0, "full uninstall");

    File.WriteAllText(Path.Combine(root, "operations.json"), """[{"Id":"..","Kind":1,"DeleteData":true}]""");
    Check(ops.All.Count == 0, "unsafe id in journal ignored");
}
finally
{
    Directory.Delete(sandbox, recursive: true);
}

Console.WriteLine($"{total - failed}/{total} passed");
return failed == 0 ? 0 : 1;
