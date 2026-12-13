using System;
using System.Linq;
using HarmonyLib;

namespace SuperNewRoles.Modules;

public static class CustomServer
{
    internal static bool IsBuiltInSNRHost(string address)
    {
        if (string.IsNullOrWhiteSpace(address)) return false;
        string value = address.Trim();
        if (!value.Contains("://", StringComparison.Ordinal)) value = "https://" + value;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) return false;
        string host = uri.Host.TrimEnd('.');
        return host.Equals("cs.supernewroles.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("cs-useast.supernewroles.com", StringComparison.OrdinalIgnoreCase);
    }

}
