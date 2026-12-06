using SuperNewRoles.Modules.Compatibility;
using SuperNewRoles.Patches;
using Xunit;

namespace SuperNewRoles.Tests;

public class SNRVersionCompatibilityTests
{
    [Theory]
    [InlineData("5.0.0.0α", "5.0.0.0", true)]
    [InlineData("5.0.0.0", "5.0.0.0α", true)]
    [InlineData("5.0.0.0α", "5.0.0.0α", true)]
    [InlineData("5.0.0.0", "5.0.0.0", true)]
    [InlineData("5.0.0.0α", "4.0.0.0", false)]
    [InlineData("5.0.0.0α", "5.1.0.0", false)]
    [InlineData("5.0.0.0α", "5.0.1.0", false)]
    [InlineData("5.0.0.0α", "5.0.0.1", false)]
    [InlineData("3.3.0.0α", "3.3.0.3", false)]
    [InlineData("3.3.0.5α", "3.3.0.5", true)]
    [InlineData("3.3.0.5", "3.3.0.5α", true)]
    [InlineData("3.3.0.5α", "3.3.0.0", false)]
    [InlineData("3.3.0.5α", "3.3.0.4", false)]
    [InlineData("3.3.0.5α", "3.3.0.6", false)]
    [InlineData("5.0.0.0α", "5.0.0.1α", false)]
    [InlineData("5.0.0.0α", "5.0.0", false)]
    [InlineData("5.0.0.0α", "5.0.0.0β", false)]
    [InlineData("5.0.0.0α", "5.0.0.0αα", false)]
    [InlineData("5.0.0.0α", " 5.0.0.0", false)]
    [InlineData("5.0.0.0α", "5.0.0.0.1", false)]
    [InlineData("invalid", "invalid", false)]
    [InlineData("", "", false)]
    [InlineData(null, "5.0.0.0", false)]
    [InlineData("5.0.0.0", null, false)]
    public void OnlyTheSameFourVersionNumbersAllowTheOptionalAlphaSuffix(string? local, string? remote, bool expected)
        => Assert.Equal(expected, SNRVersionCompatibility.AreCompatible(local!, remote!));

    [Theory]
    [InlineData("5.0.0.0", "map", "hash", true, SyncErrorType.NotMismatch)]
    [InlineData("5.0.0.0", "map", "different", true, SyncErrorType.HashMismatch)]
    [InlineData("5.0.0.0", "different", "different", true, SyncErrorType.RpcMapMismatch)]
    [InlineData("5.0.0.0", "map", "different", false, SyncErrorType.AmongUsVersionMismatch)]
    [InlineData("5.0.0.1", "map", "hash", true, SyncErrorType.VersionMismatch)]
    [InlineData("5.0.0.1α", "map", "different", true, SyncErrorType.VersionMismatch)]
    public void DifferentDllsCannotMaskProtocolOrBaseVersionErrors(string remoteVersion, string remoteRpc,
        string remoteHash, bool amongUsCompatible, SyncErrorType expected)
        => Assert.Equal(expected, SyncVersion.ValidateCompatibility("5.0.0.0α", remoteVersion,
            "hash", remoteHash, "map", remoteRpc, amongUsCompatible));
}
