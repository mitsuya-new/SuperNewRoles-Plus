using System.Linq;
using InnerNet;
using SuperNewRoles.Mode;
using Xunit;

namespace SuperNewRoles.Tests;

public class SHRInitialRoleOverrideTests
{
    [Theory]
    [InlineData(InnerNetClient.GameStates.Joined, true)]
    [InlineData(InnerNetClient.GameStates.Started, true)]
    [InlineData(InnerNetClient.GameStates.NotJoined, false)]
    public void InitialSyncSurvivesTheTransitionIntoStarted(InnerNetClient.GameStates state, bool expected)
        => Assert.Equal(expected, SHRRoleAssignment.CanKeepPendingIntro(state));

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, true, true)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    public void MixedIntroDeduplicatesRoleViewsOnlyUntilGameplay(bool initializing, bool mixed, bool intro, bool expected)
        => Assert.Equal(expected, SHRRoleAssignment.TrackInitialView(initializing, mixed, intro));

    [Fact]
    public void MixedLobbyNeverBroadcastsIntroPreparation()
    {
        var phase = SHRRoleAssignment.InitialRolePhase.NativeAssignment;
        Assert.False(SHRRoleAssignment.UseSharedIntro(phase, new[] { true, true, false, true }));
        Assert.True(SHRRoleAssignment.UseSharedIntro(phase, new[] { true, true, true, true }));
        Assert.False(SHRRoleAssignment.UseSharedIntro(SHRRoleAssignment.InitialRolePhase.ModdedPreparation, new[] { true, true }));
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(3, 0)]
    public void PrivateIntroRestoresViewerFirstAfterTheHostRoleSignal(byte host, byte viewer)
    {
        byte[] players = { 0, 1, 2, 3, 4 };
        var prepared = SHRRoleAssignment.IntroPreparationSubjects(players, host).ToArray();
        Assert.Contains(viewer, prepared);
        Assert.DoesNotContain(host, prepared);
        Assert.Equal(4, prepared.Length);
        var restore = SHRRoleAssignment.InitialRestorationOrder(players, viewer, host);
        Assert.Equal(new[] { viewer, host }, restore.Take(2));
        Assert.Equal(players, restore.OrderBy(id => id));
    }

    [Theory]
    [InlineData(false, true, true, true, true)]
    [InlineData(true, true, true, true, false)]
    [InlineData(false, false, true, true, false)]
    [InlineData(false, true, false, true, false)]
    [InlineData(false, true, true, false, false)]
    public void OnlyReadyMixedRecipientsStartBeforeTasks(bool shared, bool ready, bool inScene, bool sameCharacter, bool expected)
        => Assert.Equal(expected, SHRRoleAssignment.StartIntroBeforeTasks(shared, ready, inScene, sameCharacter));

    [Fact]
    public void OfficialProxyDoesNotReceiveALockedCrewmateRoleBeforeItsCustomRoleIsKnown()
    {
        Assert.False(SHRRoleAssignment.ShouldSendInitialTable(SHRRoleAssignment.InitialRolePhase.ModdedPreparation,
            nativeControls: false, officialPeer: true));
        Assert.False(SHRRoleAssignment.ShouldSendInitialTable(SHRRoleAssignment.InitialRolePhase.OfficialAssignment,
            nativeControls: true, officialPeer: true));
        Assert.True(SHRRoleAssignment.ShouldSendInitialTable(SHRRoleAssignment.InitialRolePhase.NativeAssignment,
            nativeControls: true, officialPeer: true));
        Assert.True(SHRRoleAssignment.InitialOverride(true));
    }

    [Theory]
    [InlineData(false, false, (int)SHRRoleAssignment.InitialRolePhase.ModdedPreparation)]
    [InlineData(false, true, (int)SHRRoleAssignment.InitialRolePhase.OfficialAssignment)]
    [InlineData(true, false, (int)SHRRoleAssignment.InitialRolePhase.NativeAssignment)]
    [InlineData(true, true, (int)SHRRoleAssignment.InitialRolePhase.NativeAssignment)]
    public void EveryRecipientUsesExactlyOneInitialRoleTable(bool nativeControls, bool officialPeer,
        int expected)
    {
        var selected = System.Enum.GetValues<SHRRoleAssignment.InitialRolePhase>()
            .Where(phase => SHRRoleAssignment.ShouldSendInitialTable(phase, nativeControls, officialPeer));
        Assert.Equal((SHRRoleAssignment.InitialRolePhase)expected, Assert.Single(selected));
    }

    [Fact]
    public void VanillaInitialAssignmentKeepsLaterLivingRoleChangesAvailable()
        => Assert.True(SHRRoleAssignment.InitialOverride(true));

    [Fact]
    public void ModdedInitialAssignmentKeepsTheExistingAssignmentLifecycle()
        => Assert.False(SHRRoleAssignment.InitialOverride(false));

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(8)]
    public void IntroRestoresViewerAndHostBeforeTheDeferredPlayers(byte viewer)
    {
        byte[] players = { 0, 1, 2, 3, 4, 5, 6, 7, 8 };
        byte[] ordered = SHRRoleAssignment.InitialRestorationOrder(players, viewer, 0);
        Assert.Equal(viewer, ordered[0]);
        Assert.Equal((byte)0, ordered[1]);
        Assert.Equal(players.Length, ordered.Length);
        Assert.Equal(players.OrderBy(id => id), ordered.OrderBy(id => id));
        Assert.DoesNotContain(viewer, ordered.Skip(4));
        Assert.DoesNotContain((byte)0, ordered.Skip(4));
    }
}
