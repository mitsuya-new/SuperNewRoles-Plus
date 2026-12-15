using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace SuperNewRoles.Modules;

public sealed record PlusRelease(string Id, string Tag, Version Version, bool Prerelease, DateTime Published,
    string Url, string Digest, string Body);

public static class PlusReleaseFeed
{
    public const string Repository = "mitsuya-new/SuperNewRoles-Plus";
    public const string PluginFileName = "SuperNewRoles-Plus.dll";
    public const string LegacyPluginFileName = "SuperNewRoles.dll";
    public const string ApiUrl = "https://api.github.com/repos/" + Repository + "/releases?per_page=100";
    public const string TagsUrl = "https://api.github.com/repos/" + Repository + "/releases/tags";

    public static bool IsOwnAsset(string url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https"
            && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) && uri.IsDefaultPort
            && uri.AbsolutePath.StartsWith("/" + Repository + "/releases/download/", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrEmpty(uri.UserInfo);

    public static List<PlusRelease> Parse(string json)
    {
        if (JsonParser.Parse(json) is not List<object> rows) throw new FormatException("Invalid GitHub release list.");
        var releases = new List<PlusRelease>();
        foreach (var row in rows.OfType<Dictionary<string, object>>())
        {
            if (row.TryGetValue("draft", out var draft) && draft is true) continue;
            string tag = Text(row, "tag_name");
            var match = Regex.Match(tag, @"^v?(\d+\.\d+\.\d+(?:\.\d+)?)(?:[^\d.].*)?$", RegexOptions.IgnoreCase);
            if (!match.Success || !Version.TryParse(match.Groups[1].Value, out var version)) continue;
            if (!row.TryGetValue("assets", out var raw) || raw is not List<object> assets) continue;
            var ownAssets = assets.OfType<Dictionary<string, object>>()
                .Where(item => IsOwnAsset(Text(item, "browser_download_url"))).ToArray();
            var asset = ownAssets.FirstOrDefault(item => Text(item, "name").Equals(PluginFileName, StringComparison.OrdinalIgnoreCase))
                ?? ownAssets.FirstOrDefault(item => Text(item, "name").Equals(LegacyPluginFileName, StringComparison.OrdinalIgnoreCase));
            if (asset == null) continue;
            DateTime.TryParse(Text(row, "published_at"), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var published);
            version = new Version(version.Major, version.Minor, version.Build, Math.Max(0, version.Revision));
            releases.Add(new PlusRelease(Text(row, "id"), tag, version,
                row.TryGetValue("prerelease", out var pre) && pre is true, published,
                Text(asset, "browser_download_url"), Text(asset, "digest"), Text(row, "body")));
        }
        return releases.OrderByDescending(item => item.Version).ThenByDescending(item => item.Published).ToList();
    }

    public static PlusRelease Select(IEnumerable<PlusRelease> releases, string mode, string tag, Version current)
    {
        if (mode == "disable") return null;
        if (mode == "static") return releases.FirstOrDefault(item => item.Tag == tag);
        if (mode is not ("all" or "stability")) return null;
        return releases.FirstOrDefault(item => (mode == "all" || !item.Prerelease) && item.Version >= current);
    }

    public static bool IsPlusPlugin(byte[] bytes, Version expectedVersion = null)
    {
        try
        {
            using var stream = new MemoryStream(bytes);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata) return false;
            var reader = pe.GetMetadataReader();
            var assembly = reader.GetAssemblyDefinition();
            if (reader.GetString(assembly.Name) is not ("SuperNewRoles-Plus" or "SuperNewRoles")) return false;
            if (expectedVersion != null && assembly.Version != expectedVersion) return false;
            foreach (var handle in assembly.GetCustomAttributes())
            {
                var attribute = reader.GetCustomAttribute(handle);
                if (attribute.Constructor.Kind != HandleKind.MemberReference) continue;
                var constructor = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
                if (constructor.Parent.Kind != HandleKind.TypeReference) continue;
                var type = reader.GetTypeReference((TypeReferenceHandle)constructor.Parent);
                if (reader.GetString(type.Name) != "AssemblyProductAttribute") continue;
                var value = reader.GetBlobReader(attribute.Value);
                return value.ReadUInt16() == 1 && value.ReadSerializedString() == "SuperNewRoles+";
            }
        }
        catch { }
        return false;
    }

    private static string Text(Dictionary<string, object> row, string key)
        => row.TryGetValue(key, out var value) ? value?.ToString() ?? "" : "";
}
