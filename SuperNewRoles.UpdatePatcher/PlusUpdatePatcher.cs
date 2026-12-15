using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Preloader.Core.Patching;
using SuperNewRoles.Modules;

namespace SuperNewRolesPlus.UpdatePatcher;

[PatcherPluginInfo("jp.ykundesu.supernewrolesnext.updater", "SuperNewRoles+ Update Patcher", "2.0.0")]
public sealed class PlusUpdatePatcher : BasePatcher
{
    public override void Initialize()
    {
        try { UpdateAsync().GetAwaiter().GetResult(); }
        catch (Exception error) { Log.LogWarning($"SuperNewRoles+ update skipped; installed DLL retained: {error.Message}"); }
    }

    private async Task UpdateAsync()
    {
        string legacyPath = Path.Combine(Paths.PatcherPluginPath, "snrupdate.json");
        File.WriteAllText(legacyPath, "{\"updateType\":\"disable\",\"version\":null,\"channel\":\"all\"}");
        string configPath = Path.Combine(Paths.PatcherPluginPath, "snrplusupdate.json");
        if (!File.Exists(configPath)) return;
        var config = JsonParser.Parse(File.ReadAllText(configPath)) as Dictionary<string, object>;
        string mode = Get(config, "updateType");
        if (mode is not ("all" or "stability" or "static")) return;
        string pluginPath = Path.Combine(Paths.PluginPath, PlusReleaseFeed.PluginFileName);
        if (!File.Exists(pluginPath))
            pluginPath = Path.Combine(Paths.PluginPath, PlusReleaseFeed.LegacyPluginFileName);
        if (!File.Exists(pluginPath)) return;
        byte[] currentBytes = File.ReadAllBytes(pluginPath);
        if (!PlusReleaseFeed.IsPlusPlugin(currentBytes)) return;
        string installedPath = Path.Combine(Paths.PatcherPluginPath, "snrplus-installed.json");
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SuperNewRolesPlus-Updater/2.0");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        string json = await client.GetStringAsync(PlusReleaseFeed.ApiUrl);
        var selected = PlusReleaseFeed.Select(PlusReleaseFeed.Parse(json), mode, Get(config, "version"), AssemblyName.GetAssemblyName(pluginPath).Version);
        if (selected == null) return;
        string currentHash = Hash(currentBytes);
        if (File.Exists(installedPath))
        {
            var installed = JsonParser.Parse(File.ReadAllText(installedPath)) as Dictionary<string, object>;
            if (Get(installed, "releaseId") == selected.Id && Get(installed, "hash") == currentHash) return;
        }
        using var download = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        download.DefaultRequestHeaders.UserAgent.ParseAdd("SuperNewRolesPlus-Updater/2.0");
        byte[] bytes = await download.GetByteArrayAsync(selected.Url);
        string hash = Hash(bytes);
        if (!string.IsNullOrEmpty(selected.Digest) && !selected.Digest.Equals("sha256:" + hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Release asset SHA256 mismatch.");
        if (!PlusReleaseFeed.IsPlusPlugin(bytes, selected.Version)) throw new InvalidDataException("Release asset is not a matching SuperNewRoles+ plugin.");
        if (currentHash != hash)
        {
            string temporary = pluginPath + ".plus-download";
            File.WriteAllBytes(temporary, bytes);
            try { File.Replace(temporary, pluginPath, pluginPath + ".plus-backup"); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            Log.LogInfo($"Updated SuperNewRoles+ to {selected.Tag}");
        }
        File.WriteAllText(installedPath, JsonParser.Serialize(new Dictionary<string, object> { ["releaseId"] = selected.Id, ["hash"] = hash }));
    }

    private static string Get(Dictionary<string, object> row, string key)
        => row != null && row.TryGetValue(key, out var value) ? value?.ToString() ?? "" : "";
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
