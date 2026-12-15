using System;
using System.Collections.Generic;
using System.Linq;

namespace SuperNewRoles.Modules;

public sealed class DirectoryRoom
{
    public string Title { get; init; }
    public string Region { get; init; }
    public string Matchmaker { get; init; }
    public string ModVersion { get; init; }
    public string Mode { get; init; }
    public int GameId { get; init; }
    public int Players { get; init; }
    public int MaxPlayers { get; init; }
    public int MapId { get; init; }
    public ushort Port { get; init; }
    public int RemainingSeconds { get; init; } = 180;

    public bool IsExpired(double elapsedSeconds) => elapsedSeconds >= RemainingSeconds;
}

public static class RoomDirectoryProtocol
{
    public const string DefaultEndpoint = "https://snr-plus-rooms.oyasai0831ohyasai.workers.dev";

    public static (int PublicRooms, int StartedRooms) ParseSummary(string json)
    {
        if (json == null || json.Length > 262144 || JsonParser.Parse(json) is not Dictionary<string, object> root ||
            !root.TryGetValue("publicRooms", out var available) || !root.TryGetValue("startedRooms", out var started) ||
            !int.TryParse(available?.ToString(), out int publicRooms) || !int.TryParse(started?.ToString(), out int startedRooms) ||
            publicRooms < 0 || startedRooms < 0) throw new FormatException("Invalid room counts");
        return (publicRooms, startedRooms);
    }

    public static string Endpoint(string value)
    {
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.UserInfo.Length != 0 || uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0)
            return null;
        return uri.GetLeftPart(UriPartial.Authority);
    }

    public static List<DirectoryRoom> Parse(string json)
    {
        if (json.Length > 262144 || JsonParser.Parse(json) is not Dictionary<string, object> root ||
            !root.TryGetValue("rooms", out var value) || value is not List<object> rooms || rooms.Count > 100)
            throw new FormatException("Invalid room list");
        var result = new List<DirectoryRoom>();
        long serverTime = root.TryGetValue("serverTime", out var rawTime) && long.TryParse(rawTime?.ToString(), out long parsedTime) ? parsedTime : 0;
        foreach (var item in rooms)
        {
            try
            {
                var row = (Dictionary<string, object>)item;
                if (row.TryGetValue("state", out var state) && state?.ToString() != "Lobby") continue;
                int remaining = 180;
                if (serverTime > 0 && row.TryGetValue("expiresAt", out var rawExpiry))
                {
                    if (!long.TryParse(rawExpiry?.ToString(), out long expiry) || expiry <= serverTime) continue;
                    remaining = expiry - (double)serverTime >= 180 ? 180 : (int)(expiry - serverTime);
                }
                string Text(string key) => row[key] as string ?? throw new FormatException();
                int Number(string key) => int.Parse(row[key].ToString(), System.Globalization.CultureInfo.InvariantCulture);
                string title = Text("title"), region = Text("region"), matchmaker = Text("matchmaker");
                int players = Number("players"), max = Number("maxPlayers"), gameId = Number("gameId"), port = Number("port"), map = Number("mapId");
                if (title.Length is 0 or > 48 || title.Any(c => c is '<' or '>' || char.IsControl(c)) ||
                    players < 1 || max is < 2 or > 15 || players > max || gameId == 0 || port is < 1 or > 65535 || map is < 0 or > 64 ||
                    region is not ("Asia" or "NorthAmerica" or "Europe" or "Custom") ||
                    (region == "Custom" && Endpoint(matchmaker) == null)) continue;
                string version = Text("modVersion"), mode = Text("mode");
                if (version.Length > 40 || mode.Length > 40 || (version + mode).Any(c => c is '<' or '>' || char.IsControl(c))) continue;
                result.Add(new DirectoryRoom { Title = title, Region = region, Matchmaker = matchmaker, Players = players,
                    MaxPlayers = max, GameId = gameId, Port = (ushort)port, MapId = map, ModVersion = version, Mode = mode, RemainingSeconds = remaining });
            }
            catch (Exception) { }
        }
        return result;
    }
}
