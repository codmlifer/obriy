using System.Security.Cryptography;
using System.Text.Json;

namespace Obriy.Core;

public sealed record UpdatePackage(Version Version, string FileName, Uri Url, long Size, string Sha256);

/// <summary>Розбір випуску GitHub: чи є новіша версія та який файл завантажити.</summary>
public static class UpdateFeed
{
    public const string Latest = "https://api.github.com/repos/codmlifer/obriy/releases/latest";

    /// <summary>
    /// Повертає пакет, лише якщо версія новіша. Файл без контрольної суми або з чужого сайту не приймаємо:
    /// він запускатиметься на комп'ютері користувача.
    /// </summary>
    public static UpdatePackage? Parse(string json, Uri feed, Version current, bool installed)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (Flag(root, "draft") || Flag(root, "prerelease")) return null;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) || version.Build < 0 || version.Revision >= 0)
            throw new FormatException("Незрозуміла версія випуску: " + tag);
        if (version <= new Version(current.Major, current.Minor, Math.Max(0, current.Build))) return null;

        var name = $"Obriy-{version}-" + (installed ? "setup.exe" : "portable.zip");
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != name) continue;
            var url = new Uri(asset.GetProperty("browser_download_url").GetString() ?? "");
            var trusted = feed.IsLoopback
                ? url.GetLeftPart(UriPartial.Authority) == feed.GetLeftPart(UriPartial.Authority)
                : url.Scheme == Uri.UriSchemeHttps && url.Host == "github.com" && url.IsDefaultPort;
            if (!trusted) throw new FormatException("Файл оновлення лежить на невідомому сайті: " + url.Host);
            var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
            if (!digest.StartsWith("sha256:") || digest.Length != 71) throw new FormatException("У файла оновлення немає контрольної суми");
            return new UpdatePackage(version, name, url, asset.GetProperty("size").GetInt64(), digest[7..].ToUpperInvariant());
        }
        throw new FormatException("У випуску немає файла " + name);
    }

    public static bool Matches(string path, UpdatePackage package)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length != package.Size) return false;
        using var stream = file.OpenRead();
        return Convert.ToHexString(SHA256.HashData(stream)) == package.Sha256;
    }

    private static bool Flag(JsonElement root, string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}

/// <summary>Заміна файлів програми новими. Якщо щось не вдалося, повертає попередні.</summary>
public static class FolderUpdate
{
    public static void Apply(string source, string target, string backup)
    {
        if (Directory.Exists(backup)) Directory.Delete(backup, true);
        var replaced = new List<string>();
        var added = new List<string>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(source, file);
                var destination = Path.Combine(target, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                if (File.Exists(destination))
                {
                    var saved = Path.Combine(backup, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
                    File.Copy(destination, saved);
                    replaced.Add(relative);
                }
                else added.Add(relative);
                File.Copy(file, destination, overwrite: true);
            }
        }
        catch
        {
            foreach (var relative in replaced)
            {
                // Файл, на якому все спинилося, міг лишитися незмінним і зайнятим — інші однаково повертаємо
                try { File.Copy(Path.Combine(backup, relative), Path.Combine(target, relative), overwrite: true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            foreach (var relative in added)
            {
                try { File.Delete(Path.Combine(target, relative)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            throw;
        }
    }
}
