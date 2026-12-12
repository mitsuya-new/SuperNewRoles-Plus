using System.Linq;
using AmongUs.GameOptions;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles;
using SuperNewRoles.Roles.Ability;

namespace SuperNewRoles.Mode;

internal static class SHRCatSupport
{
    internal static RoleTypes ControlRole(SchrodingersCatTeam team, bool vent, bool canKill = false)
        => team == SchrodingersCatTeam.SchrodingersCat || team == SchrodingersCatTeam.Crewmate && !canKill ? RoleTypes.Crewmate
            : canKill || team is SchrodingersCatTeam.Impostor or SchrodingersCatTeam.Jackal or SchrodingersCatTeam.Pavlovs
            ? RoleTypes.Impostor : vent ? RoleTypes.Engineer : RoleTypes.Crewmate;

    internal static bool UsesImpostorControls(ExPlayerControl player)
        => player.GetAbility<SchrodingersCatAbility>() is { } cat && ControlRole(cat.CurrentTeam, player.CanUseVent(), player.GetAbility<CustomKillButtonAbility>()?.CanKill() == true) == RoleTypes.Impostor;

    internal static bool IsImpostorTeam(ExPlayerControl player)
        => player.GetAbility<SchrodingersCatAbility>()?.CurrentTeam == SchrodingersCatTeam.Impostor;

    internal static RoleTypes ViewOther(SchrodingersCatTeam team, bool impostor, bool jackal, bool pavlov, RoleTypes fallback)
    {
        if (team is not SchrodingersCatTeam.Jackal and not SchrodingersCatTeam.Pavlovs) return fallback;
        if (impostor) return RoleTypes.Scientist;
        if (team == SchrodingersCatTeam.Jackal && jackal || team == SchrodingersCatTeam.Pavlovs && pavlov) return RoleTypes.Impostor;
        return fallback;
    }

    internal static RoleTypes ViewRole(ExPlayerControl viewer, ExPlayerControl subject, RoleTypes fallback)
    {
        var cat = subject.GetAbility<SchrodingersCatAbility>();
        if (viewer == subject && cat != null) return ControlRole(cat.CurrentTeam, subject.CanUseVent(), subject.GetAbility<CustomKillButtonAbility>()?.CanKill() == true);
        if (viewer.GetAbility<SchrodingersCatAbility>() is { CurrentTeam: SchrodingersCatTeam.Jackal or SchrodingersCatTeam.Pavlovs } observer)
            return ViewOther(observer.CurrentTeam, subject.IsImpostor(), subject.IsJackal(), subject.IsPavlovsTeam(), fallback);
        if (cat != null && subject.IsAlive())
            return cat.CurrentTeam == SchrodingersCatTeam.Impostor && viewer.IsImpostor() ? RoleTypes.Impostor : RoleTypes.Crewmate;
        return fallback;
    }

    internal static string RoleText(ExPlayerControl player)
        => player.GetAbility<SchrodingersCatAbility>() is { } cat && cat.CurrentTeam != SchrodingersCatTeam.SchrodingersCat
            ? ModHelpers.Cs(cat.SHRTeamColor, ModTranslation.GetString(RoleId.SchrodingersCat.ToString())) : null;

    internal static string KnownName(ExPlayerControl viewer, ExPlayerControl subject)
    {
        if (viewer.GetAbility<SchrodingersCatAbility>()?.CurrentTeam == SchrodingersCatTeam.Madmate && subject.IsImpostor()
            && viewer.GetAbility<MadmateAbility>() is { } madmate)
        {
            var (complete, all) = ModHelpers.TaskCompletedData(viewer.Data);
            if (madmate.MadData.CouldKnowImpostors(complete, all))
                return ModHelpers.Cs(Palette.ImpostorRed, SHRCamouflagerController.OriginalName(subject.Player));
        }
        var cat = subject.GetAbility<SchrodingersCatAbility>();
        if (cat == null || cat.CurrentTeam is SchrodingersCatTeam.SchrodingersCat or SchrodingersCatTeam.Crewmate || !cat.IsSHRTeammate(viewer)) return null;
        return SHRRoleNameDisplay.FormatName(RoleText(subject), ModHelpers.Cs(cat.SHRTeamColor,
            SHRCamouflagerController.OriginalName(subject.Player)), MeetingHud.Instance != null);
    }

    internal static string SuicideWarning(ExPlayerControl player)
        => player.IsAlive() && player.GetAbility<CatObservationSuicideAbility>()?.Pending == true
            ? "\n" + ModTranslation.GetString("SchrodingersCatSuicideText") : "";
}
