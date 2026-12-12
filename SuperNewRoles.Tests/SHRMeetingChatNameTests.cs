using System.Collections.Generic;
using SuperNewRoles.Mode;
using Xunit;

namespace SuperNewRoles.Tests;

public class SHRMeetingChatNameTests
{
    [Fact]
    public void GhostTaskNamesKeepRoleProgressAndColorsWithoutEnteringTheChatBody()
    {
        string name = "<size=75%><color=#ff0000>Sheriff</color> (2/8)</size>\nAlice";
        string display = SHRRoleNameDisplay.FormatGhostChatName(name, true, false);
        Assert.Equal("<nobr><size=75%><color=#ff0000>Sheriff</color> (2/8)</size> Alice</nobr>", display);
        Assert.Equal(display, SHRRoleNameDisplay.FormatGhostChatName(display, true, false));
    }

    [Theory]
    [InlineData("Role\r\nAlice")]
    [InlineData("Role\rAlice")]
    [InlineData("Role<br>Alice")]
    [InlineData("Role<BR/>Alice")]
    [InlineData("Role<br />Alice")]
    public void GhostNamesHandleBothTextAndRichTextLineBreaks(string name)
        => Assert.Equal("<nobr>Role Alice</nobr>", SHRRoleNameDisplay.FormatGhostChatName(name, true, false));

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void LivingAndMeetingNamesRetainTheirExistingLayout(bool dead, bool meeting)
    {
        string name = "<size=75%>Crewmate</size>\nAlice";
        Assert.Equal(name, SHRRoleNameDisplay.FormatGhostChatName(name, dead, meeting));
    }

    [Fact]
    public void RelayedChatUsesThePlainNameOnlyWhileTheMessageIsCreated()
    {
        var steps = new List<string>();
        string name = "Player\nEvil Guesser";
        bool hidden = true;
        SHRMeetingChat.WriteRelay(() => { hidden = false; steps.Add("reveal"); },
            () => { name = "Player"; steps.Add("name"); }, () =>
            {
                Assert.False(hidden);
                Assert.Equal("Player", name);
                steps.Add("chat");
            }, () => { hidden = true; steps.Add("hide"); });
        Assert.True(hidden);
        Assert.Equal(new[] { "reveal", "name", "chat", "hide" }, steps);
    }
}
