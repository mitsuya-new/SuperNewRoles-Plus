using SuperNewRoles.Mode;
using Xunit;

namespace SuperNewRoles.Tests;

public class SHRCarriedPositionSyncTests
{
    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    [InlineData(240)]
    public void ContinuousMovementDoesNotSendOncePerRenderedFrame(int fps)
    {
        var sync = new SHRPositionSyncWindow();
        int sends = 0;
        for (int frame = 0; frame < fps * 10; frame++)
        {
            float time = frame / (float)fps;
            if (sync.TrySend(time, time * 3f, 4f)) sends++;
        }
        Assert.InRange(sends, 80, 100);
    }

    [Fact]
    public void StationaryCaptivesOnlySendAnOccasionalHeartbeat()
    {
        var sync = new SHRPositionSyncWindow();
        int sends = 0;
        for (int frame = 0; frame < 600; frame++)
            if (sync.TrySend(frame / 60f, 1f, 2f)) sends++;
        Assert.InRange(sends, 9, 10);
    }

    [Fact]
    public void TakingAnotherCaptiveOrMovingToAnotherMapCanResetTheWindow()
    {
        var sync = new SHRPositionSyncWindow();
        Assert.True(sync.TrySend(20f, 1f, 2f));
        Assert.False(sync.TrySend(20.01f, 10f, 2f));
        sync.Reset();
        Assert.True(sync.TrySend(20.01f, 10f, 2f));
        Assert.True(sync.TrySend(1f, 20f, 30f));
    }

    [Theory]
    [InlineData(true, true, true, false)]
    [InlineData(false, true, true, true)]
    [InlineData(false, false, true, false)]
    [InlineData(false, true, false, false)]
    public void SourceCorrectionNeverTeleportsThePlayerControllingTheRocket(bool sourceOwner, bool connected, bool real, bool expected)
        => Assert.Equal(expected, SHRCarriedPositionSync.CorrectSourceForViewer(sourceOwner, connected, real));
}
