using System.Collections.Generic;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles.Ability;
using UnityEngine;

namespace SuperNewRoles.Mode;

internal static class SHRHideAndSeekCooldownDisplay
{
    internal static string GetText(ExPlayerControl player)
    {
        if (player?.Player == null || !player.IsAlive() || !SHRGameLifecycle.IsReady) return "";

        var timers = new List<string>(4);
        void Add(string label, float remaining, bool showReady = false)
        {
            if (!float.IsFinite(remaining) || (remaining <= 0f && !showReady)) return;
            timers.Add(ModTranslation.GetString("SHR.HnS.Cooldown." + label)
                + " " + Mathf.CeilToInt(Mathf.Max(0f, remaining)) + "s");
        }

        var wave = player.GetAbility<WaveCannonAbility>()?.SHRController;
        var kill = player.GetAbility<CustomKillButtonAbility>();
        bool hasKill = kill != null ? kill.CanKill() : SHRRoleAssignment.IsHideAndSeekSeeker(player.Player);
        if (hasKill && wave?.Busy != true && !SHRRoleAssignment.HoldingHideAndSeekControls(player.Player))
            Add("Kill", SHRKillRequests.RemainingCooldown(player.Player), showReady: true);

        float pet = 0f, phantom = 0f, shapeshift = 0f;
        float now = Time.unscaledTime;
        foreach (var trigger in player.GetAbilities<SHRAbilityTriggerAbility>())
        {
            float seconds = trigger.RemainingCooldown(now);
            if (trigger.Triggers.HasFlag(SHRAbilityTrigger.Pet)) pet = Mathf.Max(pet, seconds);
            if (trigger.Triggers.HasFlag(SHRAbilityTrigger.Phantom)) phantom = Mathf.Max(phantom, seconds);
            if ((trigger.Triggers & (SHRAbilityTrigger.Shapeshift | SHRAbilityTrigger.ShapeshiftSelf)) != 0)
                shapeshift = Mathf.Max(shapeshift, seconds);
        }

        if (player.GetAbility<SHRWaveCannonJackalAbility>() is { } cannonJackal
            && player.GetAbility<JackalAbility>() is { CreatedSidekick: false, JackData.CanCreateSidekick: true })
            pet = Mathf.Max(pet, cannonJackal.SidekickRemaining);
        Add("Pet", pet);
        Add("Phantom", phantom);
        Add("Shapeshift", shapeshift);
        if (wave is { Busy: false }) Add("Cannon", wave.Remaining);
        if (player.GetAbility<SHRNeutralActionAbility>() is { } neutral && SHRNeutralActionAbility.UsesKillInput(player.Role))
            Add("Ability", neutral.AbilityRemaining);

        return timers.Count == 0 ? "" : "\n<size=80%>" + string.Join(" / ", timers) + "</size>";
    }
}
