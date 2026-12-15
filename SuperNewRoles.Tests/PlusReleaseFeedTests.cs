using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SuperNewRoles.Modules;
using Xunit;

namespace SuperNewRoles.Tests;

public class PlusReleaseFeedTests
{
    private static Dictionary<string, object> Release(string tag, bool prerelease = false, bool draft = false, string repository = PlusReleaseFeed.Repository)
        => new()
        {
            ["id"] = tag,
            ["tag_name"] = tag,
            ["draft"] = draft,
            ["prerelease"] = prerelease,
            ["published_at"] = "2026-12-13T00:00:00Z",
            ["assets"] = new List<object>
            {
                new Dictionary<string, object>
                {
                    ["name"] = "SuperNewRoles.dll",
                    ["browser_download_url"] = $"https://github.com/{repository}/releases/download/{tag}/SuperNewRoles.dll",
                    ["digest"] = "sha256:abc"
                }
            }
        };

    [Theory]
    [InlineData("https://github.com/mitsuya-new/SuperNewRoles-Plus/releases/download/v1/SuperNewRoles.dll", true)]
    [InlineData("https://github.com/SuperNewRoles/SuperNewRoles/releases/download/v1/SuperNewRoles.dll", false)]
    [InlineData("https://github.com.evil.example/mitsuya-new/SuperNewRoles-Plus/releases/download/v1/a", false)]
    [InlineData("http://github.com/mitsuya-new/SuperNewRoles-Plus/releases/download/v1/a", false)]
    public void AssetsMustBelongToTheForkRepository(string url, bool expected)
        => Assert.Equal(expected, PlusReleaseFeed.IsOwnAsset(url));

    [Fact]
    public void DraftsAndUpstreamAssetsCannotBecomeUpdateCandidates()
    {
        var rows = new List<object> { Release("v3.3.0.7α"), Release("v3.3.0.8", draft: true), Release("v3.3.0.9", repository: "SuperNewRoles/SuperNewRoles") };
        Assert.Equal("v3.3.0.7α", Assert.Single(PlusReleaseFeed.Parse(JsonParser.Serialize(rows))).Tag);
    }

    [Fact]
    public void StableAndAllModesSelectTheirOwnReleaseChannels()
    {
        var list = PlusReleaseFeed.Parse(JsonParser.Serialize(new List<object> { Release("v3.3.0.7"), Release("v3.3.0.8α", prerelease: true) }));
        var current = new Version(3, 3, 0, 6);
        Assert.Equal("v3.3.0.8α", PlusReleaseFeed.Select(list, "all", null, current)!.Tag);
        Assert.Equal("v3.3.0.7", PlusReleaseFeed.Select(list, "stability", null, current)!.Tag);
        Assert.Null(PlusReleaseFeed.Select(list, "disable", null, current));
        Assert.Null(PlusReleaseFeed.Select(list, "all", null, new Version(5, 0, 0, 0)));
        Assert.Equal("v3.3.0.7", PlusReleaseFeed.Select(list, "static", "v3.3.0.7", new Version(5, 0, 0, 0))!.Tag);
    }

    [Fact]
    public void ThreePartVersionTagsAreNormalizedForAssemblyComparison()
    {
        var release = Assert.Single(PlusReleaseFeed.Parse(JsonParser.Serialize(new List<object> { Release("v3.3.1-alpha.2") })));
        Assert.Equal(new Version(3, 3, 1, 0), release.Version);
    }

    [Fact]
    public void RenamedDllTakesPriorityOverTheLegacyReleaseAsset()
    {
        var row = Release("v3.3.0.7");
        var assets = (List<object>)row["assets"];
        string url = $"https://github.com/{PlusReleaseFeed.Repository}/releases/download/v3.3.0.7/{PlusReleaseFeed.PluginFileName}";
        assets.Add(new Dictionary<string, object>
        {
            ["name"] = PlusReleaseFeed.PluginFileName,
            ["browser_download_url"] = url
        });

        Assert.Equal(url, Assert.Single(PlusReleaseFeed.Parse(JsonParser.Serialize(new List<object> { row }))).Url);
    }

    [Fact]
    public void OnlyThePlusPluginWithTheExpectedAssemblyVersionCanBeInstalled()
    {
        var assembly = typeof(PlusReleaseFeed).Assembly;
        var bytes = File.ReadAllBytes(assembly.Location);
        Assert.True(PlusReleaseFeed.IsPlusPlugin(bytes, assembly.GetName().Version));
        Assert.False(PlusReleaseFeed.IsPlusPlugin(bytes, new Version(99, 0, 0, 0)));
        Assert.False(PlusReleaseFeed.IsPlusPlugin(new byte[] { 1, 2, 3 }));
        Assert.False(PlusReleaseFeed.IsPlusPlugin(File.ReadAllBytes(typeof(PlusReleaseFeedTests).Assembly.Location)));
    }
}
