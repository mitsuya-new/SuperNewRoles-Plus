using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using SuperNewRoles.Modules;
using SuperNewRoles.Modules.Compatibility;
using SuperNewRoles.Patches;
using SuperNewRoles.Roles;
using SuperNewRoles.Roles.Neutral;
using Xunit;

namespace SuperNewRoles.Tests;

public class SNROfficialProtocolTests
{
    private static OfficialSNRProtocol Profile => SNRProtocolCompatibility.LoadProfile("3.3.0.8");

    [Fact]
    public void CurrentAlphaBuildUsesTheOfficial3308Protocol()
    {
        Assert.Equal("3.3.1.8α", VersionInfo.VersionString);
        Assert.Equal("3.3.0.8", VersionInfo.CompatibilityVersion);
        Assert.True(SNRVersionCompatibility.AreCompatible(VersionInfo.CompatibilityVersion, Profile.Version));
    }

    [Fact]
    public void CurrentOfficialReleaseProfileRetainsItsOriginalIdentity()
    {
        Assert.Equal("3.3.0.8", Profile.Version);
        Assert.Equal("49bfc2f954460c90cac03001fd9f85db", Profile.Hash);
    }

    [Theory]
    [InlineData("3.3.0.0")]
    [InlineData("3.3.0.4")]
    [InlineData("3.3.0.5")]
    [InlineData("3.3.0.6")]
    [InlineData("3.3.0.7")]
    public void IdenticalRpcNumbersDoNotAllowAnotherRelease(string version)
    {
        Assert.False(Profile.Recognizes(version, Profile.Hash, Profile.RpcMap));
        Assert.False(SNRVersionCompatibility.AreCompatible(VersionInfo.CompatibilityVersion, version));
        Assert.Equal(("actual-hash", "actual-map"),
            SNRProtocolCompatibility.Advertisement(Profile, version, "actual-hash", "actual-map"));
    }

    [Fact]
    public void ProtocolLoadingDoesNotAddAnExternalJsonRuntimeDependency()
        => Assert.DoesNotContain(typeof(SNRProtocolCompatibility).Assembly.GetReferencedAssemblies(),
            reference => reference.Name == "System.Text.Json");

    [Fact]
    public void InvalidProfileCannotProduceAPartiallyInitializedProtocol()
        => Assert.Throws<FormatException>(() => SNRProtocolCompatibility.ParseProfile("[]"));

    [Fact]
    public void ReferenceProfileMatchesItsRpcFingerprint()
    {
        var profile = Profile;
        Assert.NotNull(profile);
        Assert.Equal(203, profile.RpcMethods.Count);
        Assert.Equal(865, profile.Options.Length);
        Assert.Equal(profile.Options.OrderBy(id => id, StringComparer.Ordinal), profile.Options);
        Assert.Contains("NiceRedRidingHoodHideGhostChat", profile.Options);
        Assert.Contains("EnableOutOfBoundsReturn", profile.Options);
        Assert.Contains("UseNewAssignmentLogic", profile.Options);
        string signature = string.Concat(profile.RpcMethods.OrderBy(entry => entry.Key)
            .Select(entry => entry.Key.ToString(CultureInfo.InvariantCulture) + ":" + entry.Value + ";"));
        Assert.Equal(profile.RpcMap, Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(signature))).ToLowerInvariant());
        Assert.Equal(profile.Options.Length, SNRProtocolCompatibility.OptionKeys(profile.Options
            .Select((id, index) => ((ushort)index, id))).Values.Distinct().Count());
        Assert.DoesNotContain((int)RoleId.RemoteSheriff, profile.RoleIds);
    }

    [Fact]
    public void EveryOfficialRpcIsAvailableWithTheSameNumberAndArguments()
    {
        var methods = CustomRPCManager.DiscoverRpcMethods(typeof(VersionInfo).Assembly)
            .ToDictionary(CustomRPCManager.GetDeterministicRpcId, CustomRPCManager.GetStableMethodSignature);
        Assert.True(Profile.Matches(methods));
        Assert.True(methods.Count > Profile.RpcMethods.Count);
        var mission = typeof(HitmanAbility).GetMethod(nameof(HitmanAbility.RpcSyncMission));
        Assert.Contains(CustomRPCManager.GetDeterministicRpcId(mission!), Profile.RpcMethods.Keys);
    }

    [Fact]
    public void MissingOrModifiedOfficialRpcCannotActivateCompatibility()
    {
        var methods = new Dictionary<int, string>(Profile.RpcMethods);
        int first = methods.Keys.First();
        methods[first] += ":changed";
        Assert.False(Profile.Matches(methods));
        methods.Remove(first);
        Assert.False(Profile.Matches(methods));
    }

    [Fact]
    public void AdvertisementPassesTheOfficialVersionHashAndRpcChecks()
    {
        var profile = Profile;
        var message = SNRProtocolCompatibility.Advertisement(profile, VersionInfo.CompatibilityVersion, "fork-hash", "fork-map");
        Assert.Equal(SyncErrorType.NotMismatch, SyncVersion.ValidateCompatibility(profile.Version, VersionInfo.CompatibilityVersion,
            profile.Hash, message.Hash, profile.RpcMap, message.RpcMap, true));
        Assert.Equal(SyncErrorType.NotMismatch, SNRProtocolCompatibility.Validate(profile, "3.3.0.8",
            profile.Hash, profile.RpcMap, "", "fork-map", true));
    }

    [Theory]
    [InlineData("3.3.0.1")]
    [InlineData("3.3.0.3")]
    [InlineData("5.0.0.0α")]
    public void ProfileCannotAdvertiseCompatibilityForAnotherBaseVersion(string version)
    {
        Assert.Null(SNRProtocolCompatibility.LoadProfile(version));
        var message = SNRProtocolCompatibility.Advertisement(Profile, version, "fork-hash", "fork-map");
        Assert.Equal("fork-hash", message.Hash);
        Assert.Equal("fork-map", message.RpcMap);
        Assert.Null(SNRProtocolCompatibility.Validate(Profile, version, Profile.Hash, Profile.RpcMap, "", "fork-map", true));
    }

    [Fact]
    public void DifferentForkProtocolOrAmongUsVersionStillBlocksStarting()
    {
        var profile = Profile;
        Assert.Equal(SyncErrorType.RpcMapMismatch, SNRProtocolCompatibility.Validate(profile, profile.Version,
            profile.Hash, profile.RpcMap, "different-fork-map", "fork-map", true));
        Assert.Equal(SyncErrorType.AmongUsVersionMismatch, SNRProtocolCompatibility.Validate(profile, profile.Version,
            profile.Hash, profile.RpcMap, "", "fork-map", false));
        Assert.Equal(SyncErrorType.NotMismatch, SNRProtocolCompatibility.Validate(profile, profile.Version,
            profile.Hash, profile.RpcMap, "fork-map", "fork-map", true));
        Assert.Null(SNRProtocolCompatibility.Validate(profile, profile.Version, "unrecognized-hash", profile.RpcMap, "", "fork-map", true));
    }

    [Fact]
    public void OptionsFollowNamesWhenAddedOptionsShiftTheIndexes()
    {
        var fork = new Dictionary<ushort, string> { [0] = "BaseA", [1] = "Extra", [2] = "BaseB" };
        var official = new Dictionary<string, ushort> { ["BaseA"] = 0, ["BaseB"] = 1, ["Removed"] = 2 };
        var values = new Dictionary<ushort, byte> { [0] = 3, [1] = 99, [2] = 7 };
        var wire = SNRProtocolCompatibility.RemapOptions(values, fork, official);
        Assert.Equal(2, wire.Count);
        Assert.Equal((byte)3, wire[0]);
        Assert.Equal((byte)7, wire[1]);
        wire[2] = 4;
        var restored = SNRProtocolCompatibility.RemapOptions(wire, official.ToDictionary(entry => entry.Value, entry => entry.Key),
            fork.ToDictionary(entry => entry.Value, entry => entry.Key));
        Assert.Equal(2, restored.Count);
        Assert.Equal((byte)3, restored[0]);
        Assert.Equal((byte)7, restored[2]);
        Assert.DoesNotContain((ushort)1, restored.Keys);
    }

    [Fact]
    public void RepeatedOfficialOptionNamesRetainTheirIndividualPositions()
    {
        var source = SNRProtocolCompatibility.OptionKeys(new[] { ((ushort)0, "Repeated"), ((ushort)1, "Added"), ((ushort)2, "Repeated") });
        var destination = SNRProtocolCompatibility.OptionKeys(new[] { ((ushort)0, "Repeated"), ((ushort)1, "Repeated") })
            .ToDictionary(entry => entry.Value, entry => entry.Key);
        var result = SNRProtocolCompatibility.RemapOptions(new Dictionary<ushort, byte> { [0] = 2, [1] = 9, [2] = 5 }, source, destination);
        Assert.Equal(2, result.Count);
        Assert.Equal((byte)2, result[0]);
        Assert.Equal((byte)5, result[1]);
    }

    [Fact]
    public void ForkOnlyRolesUseAnExistingClientRoleWithoutLosingTheHostRole()
    {
        Assert.Equal(RoleId.Crewmate, SNRProtocolCompatibility.RoleForOfficial(Profile, RoleId.RemoteSheriff));
        Assert.Equal(RoleId.Sheriff, SNRProtocolCompatibility.RoleForOfficial(Profile, RoleId.Sheriff));
        foreach (int role in Profile.RoleIds)
            Assert.Equal((RoleId)role, SNRProtocolCompatibility.RoleForOfficial(Profile, (RoleId)role));
    }

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, false)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    public void OnlyUnknownOfficialRolesUseNativeControls(bool hostMode, bool officialPeer, bool knownRole, bool expected)
        => Assert.Equal(expected, SNRProtocolCompatibility.NeedsNativeProxy(hostMode, officialPeer, knownRole));

    [Theory]
    [InlineData(true, true, true, false)]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    public void OfficialHitmanKeepsItsExistingOwnerSimulation(bool hostMode, bool isHost, bool officialOwner, bool expected)
        => Assert.Equal(expected, HitmanAbility.SimulateAtHost(hostMode, isHost, officialOwner));
}
