using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Globalization;
using System.IO;
using SuperNewRoles.Patches;
using SuperNewRoles.Roles;
using SuperNewRoles.Mode;

namespace SuperNewRoles.Modules.Compatibility;

internal sealed class OfficialSNRProtocol
{
    public string Version { get; set; }
    public string Hash { get; set; }
    public string RpcMap { get; set; }
    public Dictionary<int, string> RpcMethods { get; set; }
    public string[] Options { get; set; }
    public int[] RoleIds { get; set; }

    internal bool Matches(IReadOnlyDictionary<int, string> methods)
        => RpcMethods.All(entry => methods.TryGetValue(entry.Key, out var signature) && signature == entry.Value);

    internal bool Recognizes(string version, string hash, string rpcMap)
        => SNRVersionCompatibility.AreCompatible(Version, version) && Hash == hash && RpcMap == rpcMap;
}

internal static class SNRProtocolCompatibility
{
    internal const string ExtensionMarker = "SHR.Protocol.1";
    internal static OfficialSNRProtocol Current { get; private set; }

    internal static OfficialSNRProtocol LoadProfile(string version)
    {
        using var stream = typeof(SNRProtocolCompatibility).Assembly.GetManifestResourceStream(
            $"SuperNewRoles.Resources.Compatibility.SNR-{version}.json");
        if (stream == null) return null;
        using var reader = new StreamReader(stream);
        return ParseProfile(reader.ReadToEnd());
    }

    internal static OfficialSNRProtocol ParseProfile(string json)
    {
        var data = JsonParser.Parse(json) as Dictionary<string, object>
            ?? throw new FormatException("Official protocol profile must be a JSON object.");
        return new OfficialSNRProtocol
        {
            Version = (string)data["Version"],
            Hash = (string)data["Hash"],
            RpcMap = (string)data["RpcMap"],
            RpcMethods = ((Dictionary<string, object>)data["RpcMethods"])
                .ToDictionary(entry => int.Parse(entry.Key, CultureInfo.InvariantCulture), entry => (string)entry.Value),
            Options = ((List<object>)data["Options"]).Cast<string>().ToArray(),
            RoleIds = ((List<object>)data["RoleIds"]).Select(value => Convert.ToInt32(value, CultureInfo.InvariantCulture)).ToArray()
        };
    }

    internal static void Initialize(string version, IReadOnlyDictionary<int, string> methods)
    {
        Current = null;
        OfficialSNRProtocol profile;
        try { profile = LoadProfile(version); }
        catch (Exception error)
        {
            Logger.Error($"Official protocol {version} could not be loaded: {error}", "SNR.Compatibility");
            return;
        }
        if (profile == null) return;
        if (!profile.Matches(methods))
        {
            Logger.Warning($"Official protocol {version} is unavailable: a required RPC differs.", "SNR.Compatibility");
            return;
        }
        Current = profile;
        Logger.Info($"Official protocol ready version={version} rpc={profile.RpcMethods.Count} map={profile.RpcMap}", "SNR.Compatibility");
    }

    internal static SyncErrorType? Validate(OfficialSNRProtocol profile, string version, string hash, string rpcMap,
        string fullRpcMap, string localFullRpcMap, bool amongUsCompatible)
    {
        if (profile == null || !profile.Recognizes(version, hash, rpcMap)) return null;
        if (!amongUsCompatible) return SyncErrorType.AmongUsVersionMismatch;
        if (!string.IsNullOrEmpty(fullRpcMap) && fullRpcMap != localFullRpcMap) return SyncErrorType.RpcMapMismatch;
        return SyncErrorType.NotMismatch;
    }

    internal static (string Hash, string RpcMap) Advertisement(OfficialSNRProtocol profile, string version,
        string actualHash, string actualRpcMap)
        => profile != null && SNRVersionCompatibility.AreCompatible(profile.Version, version)
            ? (profile.Hash, profile.RpcMap) : (actualHash, actualRpcMap);

    internal static bool IsOfficialPeer(byte playerId)
        => Current != null && !SyncVersion.VersionData.FullRpcMapByPlayer.ContainsKey(playerId)
            && SyncVersion.VersionData.VersionMap.TryGetValue(playerId, out var version)
            && SyncVersion.VersionData.HashByPlayer.TryGetValue(playerId, out var hash)
            && SyncVersion.VersionData.RpcMapByPlayer.TryGetValue(playerId, out var rpcMap)
            && Current.Recognizes(version, hash, rpcMap);

    internal static bool HasOfficialPeers => Current != null && AmongUsClient.Instance != null
        && AmongUsClient.Instance.allClients.ToArray().Any(peer => peer.Character?.Data != null
            && !peer.Character.AmOwner && !peer.Character.Data.Disconnected && IsOfficialPeer(peer.Character.PlayerId));
    internal static RoleId RoleForOfficial(OfficialSNRProtocol profile, RoleId role)
        => profile.RoleIds.Contains((int)role) ? role : RoleId.Crewmate;

    internal static bool NeedsNativeProxy(bool hostMode, bool officialPeer, bool knownRole)
        => hostMode && officialPeer && !knownRole;

    internal static bool UsesNativeControls(PlayerControl player)
        => player != null && NeedsNativeProxy(ModeManager.IsMode(ModeId.SuperHostRoles), IsOfficialPeer(player.PlayerId),
            Current?.RoleIds.Contains((int)((ExPlayerControl)player).Role) == true);

    internal static bool CanSendRpc(byte playerId, int rpcId)
        => !IsOfficialPeer(playerId) || Current.RpcMethods.ContainsKey(rpcId);

    internal static Dictionary<ushort, byte> RemapOptions(Dictionary<ushort, byte> values,
        IReadOnlyDictionary<ushort, string> source, IReadOnlyDictionary<string, ushort> destination)
    {
        var result = new Dictionary<ushort, byte>();
        foreach (var entry in values)
            if (source.TryGetValue(entry.Key, out var id) && destination.TryGetValue(id, out ushort index))
                result[index] = entry.Value;
        return result;
    }

    internal static Dictionary<ushort, string> OptionKeys(IEnumerable<(ushort Index, string Id)> options)
    {
        var result = new Dictionary<ushort, string>();
        var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in options.OrderBy(entry => entry.Index))
        {
            int occurrence = occurrences.TryGetValue(entry.Id, out var count) ? count : 0;
            occurrences[entry.Id] = occurrence + 1;
            result[entry.Index] = entry.Id + "\0" + occurrence;
        }
        return result;
    }

    internal static Dictionary<ushort, byte> ReadOfficialOptions(Dictionary<ushort, byte> values)
    {
        if (values == null || AmongUsClient.Instance?.AmHost != false || Current == null) return values;
        var host = GameData.Instance?.GetHost();
        if (host == null || !IsOfficialPeer(host.PlayerId)) return values;
        return RemapOptions(values, OptionKeys(Current.Options.Select((id, index) => ((ushort)index, id))),
            OptionKeys(CustomOptionManager.CustomOptions.Select(option => (option.IndexId, option.Id)))
                .ToDictionary(entry => entry.Value, entry => entry.Key));
    }

    internal static Dictionary<string, byte> GetOfficialNamedOptions(byte playerId, MethodBase method, object[] args)
    {
        if (method.DeclaringType != typeof(CustomOptionManager)
            || method.Name != nameof(CustomOptionManager._RpcSyncOptionsAll)
            || !IsOfficialPeer(playerId)
            || args[0] is not Dictionary<ushort, byte> options) return null;

        var officialIds = Current.Options.GroupBy(id => id, StringComparer.Ordinal)
            .Where(group => group.Count() == 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        return CustomOptionManager.CustomOptions.GroupBy(option => option.Id, StringComparer.Ordinal)
            .Where(group => officialIds.Contains(group.Key) && group.Count() == 1
                && options.ContainsKey(group.First().IndexId))
            .ToDictionary(group => group.Key, group => options[group.First().IndexId], StringComparer.Ordinal);
    }

    internal static object[] PrepareArguments(byte playerId, MethodBase method, object[] args)
    {
        if (!IsOfficialPeer(playerId)) return args;
        if (method.DeclaringType == typeof(PlayerControlRpcExtensions)
            && method.Name is nameof(PlayerControlRpcExtensions.RpcCustomSetRole) or nameof(PlayerControlRpcExtensions.RpcCustomSetRoleInGame)
            && args[1] is RoleId assignedRole)
        {
            var result = (object[])args.Clone();
            result[1] = RoleForOfficial(Current, assignedRole);
            return result;
        }
        if (method.DeclaringType == typeof(RoleOptionManager))
        {
            if (method.Name == nameof(RoleOptionManager.RpcSyncRoleOption) && args[0] is RoleId role
                && !Current.RoleIds.Contains((int)role)) return null;
            if (method.Name == nameof(RoleOptionManager._RpcSyncRoleOptionsAll)
                && args[0] is Dictionary<byte, (byte, int)> roles)
            {
                var result = (object[])args.Clone();
                result[0] = roles.Where(entry => Current.RoleIds.Contains(entry.Key))
                    .ToDictionary(entry => entry.Key, entry => entry.Value);
                return result;
            }
        }
        if (method.DeclaringType != typeof(CustomOptionManager)
            || method.Name != nameof(CustomOptionManager._RpcSyncOptionsAll)
            || args[0] is not Dictionary<ushort, byte> options) return args;
        var mapped = (object[])args.Clone();
        mapped[0] = RemapOptions(options, OptionKeys(CustomOptionManager.CustomOptions.Select(option => (option.IndexId, option.Id))),
            OptionKeys(Current.Options.Select((id, index) => ((ushort)index, id)))
                .ToDictionary(entry => entry.Value, entry => entry.Key));
        return mapped;
    }
}
