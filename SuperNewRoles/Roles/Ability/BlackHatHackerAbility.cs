using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using SuperNewRoles.Modules;
using SuperNewRoles.Mode;
using SuperNewRoles.CustomOptions.Categories;
using SuperNewRoles.Roles.Ability.CustomButton;
using SuperNewRoles.Events.PCEvents;
using SuperNewRoles.Roles.Neutral;
using SuperNewRoles.Events;
using SuperNewRoles.Patches;

namespace SuperNewRoles.Roles.Ability;

public class BlackHatHackerAbility : AbilityBase
{
    public BlackHatHackerData Data { get; private set; }

    // DevicesPatchからアクセスするための静的プロパティ
    public static BlackHatHackerAbility LocalInstance { get; private set; }
    public BlackHatHackerHackButton HackButton { get; private set; }
    public PortableAdminAbility AdminAbility { get; set; }
    private BlackHatHackerVitalsButton VitalsAbility { get; set; }

    public BlackHatHackerTaskPanel TaskPanel { get; private set; }

    // 感染タイマー管理
    public Dictionary<byte, float> InfectionTimer { get; private set; }
    private readonly Dictionary<byte, float> estimatedTimers = new();
    public IReadOnlyDictionary<byte, float> DisplayInfectionTimers =>
        AmongUsClient.Instance.AmHost ? InfectionTimer : estimatedTimers;
    public float NotInfectiousTimer { get; private set; }
    public float SharedTimer { get; private set; } = 1f;
    public List<byte> DeadPlayers { get; private set; }
    public List<byte> _SelfPropagationPlayerId { get; private set; }
    public List<byte> _InfectedPlayerId { get; private set; }
    private float shrHackReady;
    private bool shrInitialized;
    internal float SHRHackRemaining => Math.Max(0f, shrHackReady - Time.unscaledTime);


    public List<byte> SelfPropagationPlayerId
    {
        get
        {
            _SelfPropagationPlayerId.Clear();
            foreach (var x in DisplayInfectionTimers)
            {
                if (IsSelfPropagation(x.Value))
                    _SelfPropagationPlayerId.Add(x.Key);
            }
            return _SelfPropagationPlayerId;
        }
    }

    public List<byte> InfectedPlayerId
    {
        get
        {
            foreach (var x in InfectionTimer)
            {
                if (!_InfectedPlayerId.Contains(x.Key) && x.Value >= Data.HackInfectiousTime)
                    _InfectedPlayerId.Add(x.Key);
            }
            return _InfectedPlayerId;
        }
    }

    public BlackHatHackerAbility(BlackHatHackerData data)
    {
        Data = data;
        InitializeTimers();
    }

    private void InitializeTimers()
    {
        InfectionTimer = new Dictionary<byte, float>();
        NotInfectiousTimer = Data.NotInfectiousTime;
        SharedTimer = 1f;
        DeadPlayers = new List<byte>();
        _SelfPropagationPlayerId = new List<byte>();
        _InfectedPlayerId = new List<byte>();
    }

    public override void AttachToAlls()
    {
        HackButton = new BlackHatHackerHackButton(this);
        AdminAbility = new PortableAdminAbility(new PortableAdminData(
            CanUseAdmin: () => Data.CanInfectedAdmin,
            canMoveWhileUsingAdmin: () => Data.CanMoveWhenUsesAdmin
        ));
        VitalsAbility = new BlackHatHackerVitalsButton(this);
        TaskPanel = new BlackHatHackerTaskPanel(this);

        AbilityParentAbility parentAbility = new(this);
        Player.AttachAbility(HackButton, parentAbility);
        Player.AttachAbility(AdminAbility, parentAbility);
        Player.AttachAbility(VitalsAbility, parentAbility);
        Player.AttachAbility(TaskPanel, parentAbility);

        if (Player.AmOwner)
            LocalInstance = this;
        foreach (PlayerControl player in PlayerControl.AllPlayerControls)
            if (player.PlayerId != Player.PlayerId)
                InfectionTimer.TryAdd(player.PlayerId, 0f);
        foreach (var timer in InfectionTimer)
            estimatedTimers[timer.Key] = timer.Value;
        SubscribeWithAbility(FixedUpdateEvent.Instance, OnFixedUpdate);
        SubscribeWithAbility(VotingCompleteEvent.Instance, OnVotingComplete);
        SubscribeWithAbility(WrapUpEvent.Instance, OnWrapUp);
        SubscribeWithAbility(AdditionalMeetingExileEvent.Instance, UpdateAfterExile);
    }

    private bool infectionCompletedByExile;
    private int exileInfectionMeeting = -1;
    private int meetingWithUninfectedPlayers = -1;

    private void OnVotingComplete(VotingCompleteEventData data)
    {
        meetingWithUninfectedPlayers = IsAllInfected() ? -1 : MeetingStartEvent.MeetingCount;
    }

    public override void DetachToLocalPlayer()
    {
        base.DetachToLocalPlayer();

        // 静的参照をクリア
        if (LocalInstance == this)
            LocalInstance = null;
    }

    private void OnFixedUpdate()
    {
        if (Player?.Data == null || Player.Data.Disconnected) return;
        if (ModeManager.IsMode(ModeId.SuperHostRoles))
        {
            if (AmongUsClient.Instance?.AmHost != true || AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started
                || AmongUsClient.Instance.IsGameOver || !SHRGameLifecycle.IsReady || SHRAntiBlackout.Active || Player.IsWaitingSpawn()) return;
            if (!shrInitialized)
            {
                shrInitialized = true;
                shrHackReady = Time.unscaledTime + SHRKillRequests.InitialCooldown(Data.HackCooldown, GameSettingOptions.InitialCooldown);
                RpcSyncHackState(this, HackButton.Count, SHRHackRemaining);
                SHRKillRequests.SetRemainingCooldown(Player.Player, SHRHackRemaining);
                SHRPlayerOptions.Send(Player.Player, resetAbility: Player.IsAlive());
            }
        }
        if (AmongUsClient.Instance == null ||
            AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started) return;
        bool host = AmongUsClient.Instance.AmHost;

        // 共有タイマーの更新
        if (host) SharedTimer -= Time.fixedDeltaTime;
        if (host && SharedTimer <= 0)
        {
            RpcSetInfectionTimer(InfectionTimer);
            if (ModeManager.IsMode(ModeId.SuperHostRoles)) RpcSyncHackState(this, HackButton.Count, SHRHackRemaining);
            SharedTimer = 10f;
        }

        if (Player.IsDead() && !Data.CanDeadWin) return;

        // 非感染タイマーの更新
        NotInfectiousTimer -= Time.fixedDeltaTime;
        if (NotInfectiousTimer > 0) return;

        // 会議中は感染進行停止
        if (DestroyableSingleton<HudManager>.Instance.IsIntroDisplayed) return;
        if (MeetingHud.Instance || ExileController.Instance || !CheckGameEndPatch.CouldCheckEndGame ||
            Minigame.Instance?.TryCast<SpawnInMinigame>() != null) return;

        if (host && !IsAllInfected())
            infectionCompletedByExile = false;

        bool infectionCompleted = false;
        // 自己増殖処理
        foreach (byte id in SelfPropagationPlayerId)
        {
            AdvanceInfection(id, Time.fixedDeltaTime / 5);
        }

        // 感染拡散処理
        float scope = BlackHatHackerInfectionScope.GetDistance(Data.InfectionScope);
        var allPlayers = PlayerControl.AllPlayerControls;
        foreach (byte id in InfectedPlayerId)
        {
            PlayerControl player = GameData.Instance.GetPlayerById(id)?.Object;
            if (!player || player.Data.IsDead) continue;

            Vector3 sourcePosition = player.transform.position;
            for (int i = 0; i < allPlayers.Count; i++)
            {
                PlayerControl target = allPlayers[i];
                if (target == null || target.Data == null || target.Data.Disconnected || target == Player.Player || Vector3.Distance(sourcePosition, target.transform.position) > scope)
                    continue;

                AdvanceInfection(target.PlayerId, Time.fixedDeltaTime);
            }
        }
        if (host && infectionCompleted)
        {
            RpcSetInfectionTimer(InfectionTimer);
            SharedTimer = 10f;
        }

        void AdvanceInfection(byte playerId, float elapsed)
        {
            var timers = host ? InfectionTimer : estimatedTimers;
            if (!timers.TryGetValue(playerId, out float previous)) return;
            float current = previous + elapsed;
            timers[playerId] = !host && !IsInfected(playerId)
                ? Mathf.Min(current, Data.HackInfectiousTime * 0.999f)
                : current;
            if (previous < Data.HackInfectiousTime && current >= Data.HackInfectiousTime)
                infectionCompleted = true;
        }
    }

    private void OnWrapUp(WrapUpEventData data)
    {
        NotInfectiousTimer = this.Data.NotInfectiousTime;
        UpdateAfterExile(data);
    }

    private void UpdateAfterExile(WrapUpEventData data)
    {
        TrackInfectionCompletedByExile(data);
        DeadPlayers = ExPlayerControl.ExPlayerControls
            .Where(x => x.IsDead() || data?.exiled?.PlayerId == x.PlayerId)
            .Select(x => x.PlayerId).ToList();

        // 感染者がいない場合、かつ設定が有効な場合にハック回数を補充
        if (AmongUsClient.Instance.AmHost && HackButton != null &&
            Data.IsNotInfectionIncrease &&
            // 感染者がいるかを判定
            InfectionTimer.Any(kvp => kvp.Value >= Data.HackInfectiousTime) &&
            // 感染者全員が死亡しているかを判定
            !InfectionTimer.Any(kvp => kvp.Value >= Data.HackInfectiousTime && !DeadPlayers.Contains(kvp.Key)) &&
            HackButton.Count <= 0)
        {
            RpcCompleteHack(1, accepted: false);
        }
        if (ModeManager.IsMode(ModeId.SuperHostRoles) && AmongUsClient.Instance?.AmHost == true)
        {
            shrHackReady = Time.unscaledTime + Data.HackCooldown;
            RpcSyncHackState(this, HackButton.Count, SHRHackRemaining);
            SHRKillRequests.SetRemainingCooldown(Player.Player, SHRHackRemaining);
            SHRPlayerOptions.Send(Player.Player, resetAbility: Player.IsAlive());
        }
    }

    private void TrackInfectionCompletedByExile(WrapUpEventData data)
    {
        if (data.exiled is not { IsDead: true } exiled || !IsAllInfected()) return;

        // 投票確定から追放処理完了までの後追い・切断による成立も追放扱いにする。
        bool uninfectedExiled = exiled.PlayerId != Player.PlayerId && !IsInfected(exiled.PlayerId);
        if (!uninfectedExiled && meetingWithUninfectedPlayers != MeetingStartEvent.MeetingCount) return;
        infectionCompletedByExile = true;
        exileInfectionMeeting = MeetingStartEvent.MeetingCount;
    }

    private bool IsInfected(byte id) => InfectionTimer.TryGetValue(id, out float timer) && timer >= Data.HackInfectiousTime;

    public bool IsSelfPropagation(float timer)
    {
        if (timer <= 0f) return false;
        return timer >= Data.HackInfectiousTime * ((int)Data.StartSelfPropagation / 100f);
    }

    public bool IsAllInfected()
    {
        return ExPlayerControl.ExPlayerControls.All(player => player == null || player == Player ||
            player.Data == null || player.Data.Disconnected || player.IsDead() ||
            IsInfected(player.PlayerId));
    }

    internal bool CanWin(bool gameContinues)
        => Player.Data != null && !Player.Data.Disconnected && (Data.CanDeadWin || Player.IsAlive()) &&
           (!infectionCompletedByExile || (gameContinues && PostMeetingSpawnTracker.HasCompletedSpawnSince(exileInfectionMeeting))) &&
           IsAllInfected();

    [CustomRPC]
    public void RpcHackPlayer(byte targetId)
    {
        if (!AmongUsClient.Instance.AmHost || HackButton == null) return;
        var target = ExPlayerControl.ById(targetId);
        bool accepted = MeetingHud.Instance == null && ExileController.Instance == null && CheckGameEndPatch.CouldCheckEndGame &&
            HackButton.Count > 0 && Player.IsAlive() && target != null && target != Player &&
            target.Data != null && !target.IsDead() && !target.Data.Disconnected &&
            (!InfectionTimer.TryGetValue(targetId, out float timer) || timer < Data.HackInfectiousTime);
        if (accepted)
        {
            InfectionTimer[targetId] = Data.HackInfectiousTime;
            RpcSetInfectionTimer(InfectionTimer);
            SharedTimer = 10f;
        }
        RpcCompleteHack(HackButton.Count - (accepted ? 1 : 0), accepted);
    }

    [CustomRPC(HostOnly = true)]
    public void RpcCompleteHack(int remainingCount, bool accepted)
    {
        HackButton?.CompleteHack(remainingCount, accepted);
    }

    [CustomRPC(HostOnly = true)]
    public void RpcSetInfectionTimer(Dictionary<byte, float> infectionData)
    {
        this.InfectionTimer = infectionData;
        if (!AmongUsClient.Instance.AmHost)
        {
            estimatedTimers.Clear();
            foreach (var timer in infectionData)
                estimatedTimers[timer.Key] = timer.Value;
        }
    }

    internal bool CanHackSHR(ExPlayerControl target) => shrInitialized && Player.IsAlive() && HackButton?.Count > 0 && SHRHackRemaining <= 0f
        && target?.Data != null && target != Player && target.IsAlive() && InfectionTimer.GetValueOrDefault(target.PlayerId) < Data.HackInfectiousTime;

    internal bool TryHackSHR(ExPlayerControl target)
    {
        if (AmongUsClient.Instance?.AmHost != true || !ModeManager.IsMode(ModeId.SuperHostRoles) || !SHRAbilityTriggerPatches.CanActivate(Player.Player)
            || Player.GetAbility<SHRBlackHatHackerAbility>()?.FreezesMovement == true || !CanHackSHR(target)) return false;
        if (TargetCustomButtonBase.SetTarget(targetingPlayer: Player.Player, isTargetable: candidate => candidate == target) != target.Player) return false;
        InfectionTimer[target.PlayerId] = Data.HackInfectiousTime;
        HackButton.UseAbilityCount();
        shrHackReady = Time.unscaledTime + Data.HackCooldown;
        RpcSetInfectionTimer(InfectionTimer);
        RpcSyncHackState(this, HackButton.Count, SHRHackRemaining);
        SHRRoleNameDisplay.Refresh();
        return true;
    }

    [CustomRPC]
    public void RpcRequestSHRHack(ExPlayerControl target) => TryHackSHR(target);

    [CustomRPC]
    public static void RpcSyncHackState(BlackHatHackerAbility ability, int count, float remaining)
    {
        if (ability?.HackButton == null) return;
        ability.HackButton.Count = count;
        if (!ability.Player.AmOwner || AmongUsClient.Instance?.AmHost == true) return;
        ability.HackButton.Timer = remaining;
    }
}

public class BlackHatHackerData
{
    public float HackCooldown { get; }
    public int HackCount { get; }
    public bool IsNotInfectionIncrease { get; }
    public float HackInfectiousTime { get; }
    public float NotInfectiousTime { get; }
    public BlackHatHackerSelfPropagationType StartSelfPropagation { get; }
    public BlackHatHackerInfectionScopeType InfectionScope { get; }
    public bool CanInfectedAdmin { get; }
    public bool CanMoveWhenUsesAdmin { get; }
    public bool IsAdminColor { get; }
    public bool CanInfectedVitals { get; }
    public bool CanDeadWin { get; }

    public BlackHatHackerData(
        float hackCooldown,
        int hackCount,
        bool isNotInfectionIncrease,
        float hackInfectiousTime,
        float notInfectiousTime,
        BlackHatHackerSelfPropagationType startSelfPropagation,
        BlackHatHackerInfectionScopeType infectionScope,
        bool canInfectedAdmin,
        bool canMoveWhenUsesAdmin,
        bool isAdminColor,
        bool canInfectedVitals,
        bool canDeadWin)
    {
        HackCooldown = hackCooldown;
        HackCount = hackCount;
        IsNotInfectionIncrease = isNotInfectionIncrease;
        HackInfectiousTime = hackInfectiousTime;
        NotInfectiousTime = notInfectiousTime;
        StartSelfPropagation = startSelfPropagation;
        InfectionScope = infectionScope;
        CanInfectedAdmin = canInfectedAdmin;
        CanMoveWhenUsesAdmin = canMoveWhenUsesAdmin;
        IsAdminColor = isAdminColor;
        CanInfectedVitals = canInfectedVitals;
        CanDeadWin = canDeadWin;
    }
}
