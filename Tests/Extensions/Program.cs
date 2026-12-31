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

Console.WriteLine($"{total - failed}/{total} passed");
return failed == 0 ? 0 : 1;
