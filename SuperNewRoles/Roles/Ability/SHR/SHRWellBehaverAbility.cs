using System.Collections.Generic;
using System.Linq;
using SuperNewRoles.CustomObject;
using SuperNewRoles.Events;
using SuperNewRoles.Modules;
using SuperNewRoles.Roles;
using SuperNewRoles.Roles.Ability;
using SuperNewRoles.Roles.CrewMate;
using UnityEngine;

namespace SuperNewRoles.Mode;

public sealed class SHRWellBehaverAbility : AbilityBase
{
    private static int nextIndex;
    private readonly Dictionary<(Garbage Trash, byte Viewer), SHRBeaconDummy> markers = new();
    private float nextRefresh;
    private WellBehaverAbility Core => Player.GetAbility<WellBehaverAbility>();
    internal string Status => Core == null ? "" : $" [{Garbage.AllGarbage.Count}/{Core.LimitTrashCount}]";
    internal static int NextIndex() => nextIndex++;
    internal static void ResetIndices() => nextIndex = 0;
    internal static bool CanCarry(byte owner, byte candidate, bool alive) => alive && owner != candidate;
    internal static bool Visible(bool publicTrash, RoleId viewerRole) => publicTrash || viewerRole == RoleId.WellBehaver;
    internal const int GarbageBodyColor = 255;
    internal static (float X, float Y) PlacementOffset(int index)
    {
        if (index <= 0) return (0f, 0f);
        int ring = 1;
        while (index >= (2 * ring + 1) * (2 * ring + 1)) ring++;
        int side = 2 * ring;
        int offset = index - (2 * ring - 1) * (2 * ring - 1);
        if (offset < side) return (ring * 0.2f, (-ring + 1 + offset) * 0.2f);
        offset -= side;
        if (offset < side) return ((ring - 1 - offset) * 0.2f, ring * 0.2f);
        offset -= side;
        if (offset < side) return (-ring * 0.2f, (ring - 1 - offset) * 0.2f);
        offset -= side;
        return ((-ring + 1 + offset) * 0.2f, -ring * 0.2f);
    }

    internal static Vector2 FindDropPosition(Vector2 origin)
    {
        for (int index = 0; index < 4096; index++)
        {
            var offset = PlacementOffset(index);
            var position = new Vector2(origin.x + offset.X, origin.y + offset.Y);
            if (Garbage.AllGarbage.Any(trash => trash.GarbageObject != null
                && Vector2.Distance(position, trash.GarbageObject.transform.position) < 0.199f)) continue;
            if (index > 0 && PhysicsHelpers.AnythingBetween(origin, position, Constants.ShadowMask, false)) continue;
            return position;
        }
        return origin;
    }

    internal static void AttachIfSupported(ExPlayerControl player)
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || !SHRRoleTypes.IsSupported(RoleId.WellBehaver) || player?.Role != RoleId.WellBehaver || player.GetAbility<SHRWellBehaverAbility>() != null) return;
        player.AttachAbility(new SHRWellBehaverAbility(), new AbilityParentRole(player, player.roleBase));
    }

    public override void AttachToAlls()
    {
        if (SHRPlayerOptions.IsVanillaGuest(Player.Player))
            Player.AttachAbility(new SHRAbilityTriggerAbility(SHRAbilityTrigger.Phantom,
                _ => RpcRequestPickup(Player, -1, -1), () => FindPickup(Player, -1, -1) != null), new AbilityParentAbility(this));
        SubscribeWithAbility(FixedUpdateEvent.Instance, Tick);
        SubscribeWithAbility(WrapUpEvent.Instance, _ => Core?.ResetSHRCarrier());
        SubscribeWithAbility(PreCalledMeetingEvent.Instance, _ => ClearMarkers());
    }

    private static Garbage FindPickup(ExPlayerControl player, int madeBy, int index)
    {
        if (!SHRRoleTypes.IsSupported(RoleId.WellBehaver) || player?.Role != RoleId.WellBehaver || !SHRAbilityTriggerPatches.CanActivate(player.Player)) return null;
        var origin = player.GetTruePosition();
        return Garbage.AllGarbage.Where(trash => trash.GarbageObject != null
                && (index < 0 || trash.Index == index && trash.MadeBy.PlayerId == madeBy)
                && Vector2.Distance(origin, trash.GarbageObject.transform.position) <= Garbage.Distance
                && !PhysicsHelpers.AnythingBetween(origin, trash.GarbageObject.transform.position, Constants.ShadowMask, false))
            .OrderBy(trash => Vector2.Distance(origin, trash.GarbageObject.transform.position)).FirstOrDefault();
    }

    [CustomRPC]
    public static void RpcRequestPickup(ExPlayerControl getter, int madeBy, int index)
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)) return;
        var trash = FindPickup(getter, madeBy, index);
        if (trash == null) return;
        WellBehaverAbility.RpcDestroyGarbage(getter, trash.MadeBy, trash.Index);
        SHRRoleNameDisplay.Refresh();
    }

    private void Tick()
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles)
            || AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started || AmongUsClient.Instance.IsGameOver
            || !SHRGameLifecycle.IsReady || SHRAntiBlackout.Active || Core == null) return;
        if (MeetingHud.Instance != null || ExileController.Instance != null)
        {
            ClearMarkers();
            return;
        }
        if (Player.Data != null && !Player.Data.Disconnected) Core.TickSHR();
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + 0.5f;
        var coordinator = ExPlayerControl.ExPlayerControls.FirstOrDefault(x => x.GetAbility<SHRWellBehaverAbility>() != null);
        if (coordinator != Player)
        {
            ClearMarkers();
            return;
        }
        var wanted = new HashSet<(Garbage Trash, byte Viewer)>();
        foreach (var viewer in ExPlayerControl.ExPlayerControls)
        {
            if (viewer.Data == null || viewer.Data.Disconnected || !SHRPlayerOptions.IsVanillaGuest(viewer.Player)) continue;
            foreach (var trash in Garbage.AllGarbage)
            {
                if (trash.GarbageObject == null || !Visible(trash.AllPlayerCanSeeGarbage, viewer.Role)) continue;
                var key = (trash, viewer.PlayerId);
                float range = markers.ContainsKey(key) ? 15f : 12f;
                if (Vector2.Distance(viewer.transform.position, trash.GarbageObject.transform.position) > range) continue;
                wanted.Add(key);
                if (markers.TryGetValue(key, out var marker) && marker?.IsDisposed == false) continue;
                markers[key] = SHRBeaconDummy.Create(viewer.Player, trash.GarbageObject.transform.position,
                    ModTranslation.GetString("SHR.WellBehaver.Trash"), allowDead: true, bodyColor: GarbageBodyColor);
            }
        }
        foreach (var key in markers.Keys.Where(key => !wanted.Contains(key)).ToArray())
        {
            markers[key]?.Dispose();
            markers.Remove(key);
        }
    }

    private void ClearMarkers()
    {
        foreach (var marker in markers.Values) marker?.Dispose();
        markers.Clear();
    }

    public override void DetachToAlls() => ClearMarkers();
}
