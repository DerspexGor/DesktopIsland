using System.Text.Json;

namespace DesktopIsland.Services;

/// <summary>
/// manifest.json расширения. Читается терпимо: если известен Id, запись есть всегда,
/// а что с ней не так, перечислено в Errors. С ошибками расширение включать нельзя.
/// </summary>
public sealed class ExtensionManifest
{
    public const string UnknownName = "Unknown Extension";
    public const string DefaultIcon = "Assets/icon.svg";

    public required string Id { get; init; }
    public string Name { get; private set; } = UnknownName;
    public SemVer? Version { get; private set; }
    public int? ApiVersion { get; private set; }
    public string Assembly { get; private set; } = "";
    public string? Author { get; private set; }
    public string? Description { get; private set; }
    public Uri? Website { get; private set; }

    /// <summary>Путь к SVG внутри папки расширения, через '/'.</summary>
    public string Icon { get; private set; } = DefaultIcon;

    public SemVer? MinCoreVersion { get; private set; }
    public SemVer? MaxCoreVersion { get; private set; }

    public List<string> Errors { get; } = [];

    /// <summary>
    /// null: Id узнать не удалось, причина в failure. fallbackId: имя папки установленного расширения,
    /// для архива не передаётся.
    /// </summary>
    public static ExtensionManifest? Read(string json, string? fallbackId, out string? failure)
    {
        failure = null;
        JsonDocument doc;

        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return Broken(fallbackId, $"manifest.json is not valid JSON: {ex.Message}", out failure);
        }

        using (doc)
        {
            var root = doc.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
                return Broken(fallbackId, "manifest.json must contain an object", out failure);

            string? declared = Text(root, "id");
            string? id = IsValidId(declared) ? declared : IsValidId(fallbackId) ? fallbackId : null;

            if (id is null)
            {
                failure = "manifest.json has no valid 'id'";
                return null;
            }

            var manifest = new ExtensionManifest { Id = id };

            if (declared != id)
                manifest.Errors.Add("Field 'id' is missing or invalid");
            else if (fallbackId is not null && !string.Equals(fallbackId, id, StringComparison.OrdinalIgnoreCase))
                manifest.Errors.Add($"Folder name must match the Id '{id}'");

            manifest.ReadFields(root);
            return manifest;
        }
    }

    /// <summary>null: совместимо. Иначе причина для пользователя.</summary>
    public string? CompatibilityProblem(int apiVersion, SemVer coreVersion)
    {
        if (ApiVersion is { } api && api != apiVersion)
            return $"Requires extension API {api}, this version supports {apiVersion}";

        if (MinCoreVersion is not null && coreVersion.CompareTo(MinCoreVersion) < 0)
            return $"Requires DesktopIsland {MinCoreVersion} or newer";

        if (MaxCoreVersion is not null && coreVersion.CompareTo(MaxCoreVersion) > 0)
            return $"Supports DesktopIsland up to {MaxCoreVersion}";

        return null;
    }

    public static bool IsValidId(string? id) =>
        id is { Length: > 0 and <= 32 }
        && id[0] != '-'
        && id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')
        && !IsReservedName(id);

    // Windows не даёт создать папку с таким именем
    private static bool IsReservedName(string id) =>
        id is "con" or "prn" or "aux" or "nul"
        || (id.Length == 4 && (id.StartsWith("com") || id.StartsWith("lpt")) && id[3] is >= '1' and <= '9');

    private static ExtensionManifest? Broken(string? fallbackId, string error, out string? failure)
    {
        if (!IsValidId(fallbackId))
        {
            failure = error;
            return null;
        }

        failure = null;
        var manifest = new ExtensionManifest { Id = fallbackId! };
        manifest.Errors.Add(error);
        return manifest;
    }

    private void ReadFields(JsonElement root)
    {
        if (Text(root, "name") is { } name)
            Name = name;
        else
            Errors.Add("Field 'name' is missing");

        if (SemVer.TryParse(Text(root, "version"), out var version))
            Version = version;
        else
            Errors.Add("Field 'version' must look like 1.2.3");

        if (root.TryGetProperty("apiVersion", out var api) && api.ValueKind == JsonValueKind.Number
            && api.TryGetInt32(out int number))
            ApiVersion = number;
        else
            Errors.Add("Field 'apiVersion' must be a number");

        string assembly = Text(root, "assembly") ?? "";

        // Только имя файла: DLL не может лежать вне своей папки
        if (assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) && assembly.IndexOfAny(['/', '\\', ':']) < 0)
            Assembly = assembly;
        else
            Errors.Add("Field 'assembly' must be a DLL file name");

        Author = Text(root, "author");
        Description = Text(root, "description");

        // Необязательные: неподходящее значение просто не показывается
        if (Uri.TryCreate(Text(root, "website"), UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            Website = uri;

        if (Text(root, "icon") is { } icon && IsSafeSvgPath(icon))
            Icon = icon;

        MinCoreVersion = CoreVersion(root, "minCoreVersion");
        MaxCoreVersion = CoreVersion(root, "maxCoreVersion");
    }

    private SemVer? CoreVersion(JsonElement root, string key)
    {
        if (!root.TryGetProperty(key, out _))
            return null;

        if (SemVer.TryParse(Text(root, key), out var version))
            return version;

        Errors.Add($"Field '{key}' must look like 1.2.3");
        return null;
    }

    private static bool IsSafeSvgPath(string path) =>
        path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
        && path.IndexOfAny(['\\', ':']) < 0
        && path.Split('/').All(part => part is not ("" or "." or ".."));

    private static string? Text(JsonElement root, string key) =>
        root.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            && value.GetString()?.Trim() is { Length: > 0 } text
            ? text
            : null;
}
