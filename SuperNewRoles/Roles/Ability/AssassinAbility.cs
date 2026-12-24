using SuperNewRoles.Events.PCEvents;
using SuperNewRoles.Mode;
using SuperNewRoles.Modules;

namespace SuperNewRoles.Roles.Ability;

internal sealed class AssassinAbility : AbilityBase
{
    public override void AttachToAlls()
        => SubscribeWithAbility(FinalizeTryKillEvent.Instance, OnKill);

    private void OnKill(TryKillEventData data)
    {
        if (!data.RefSuccess || data.RefTarget != Player || data.Killer == Player ||
            data.DeathType is not (CustomDeathType.Kill or CustomDeathType.KillWithoutKillAnimation) ||
            MeetingHud.Instance != null || ExileController.Instance != null)
            return;

        if (AssassinMeeting.InterceptKill(Player)) data.RefSuccess = false;
    }
}
