using Game.Core;
using Mirror;
using UnityEngine;

namespace Proto
{
    public enum IcicleState : byte { Forming, Breakable, Falling, Cooldown }

    /// <summary>지형 장치의 규칙 부분. 어느 편도 아닌 피해 대상(Team.Environment).</summary>
    public sealed class IcicleCore : IDamageable
    {
        public const int MaxHp = 200;
        public int Hp;
        public bool Breakable;
        public System.Action Broken;

        public Team Team => Team.Environment;
        public bool CanBeDamaged => Breakable && Hp > 0;

        public void TakeDamage(DamageInfo damage)
        {
            if (!CanBeDamaged || damage.Amount <= 0) return;
            Hp = System.Math.Max(0, Hp - damage.Amount);
            if (Hp == 0) Broken?.Invoke();
        }
    }

    /// <summary>
    /// 고드름 천장. 서버가 상태를 정하고 (상태, 시작 시각)만 동기화한다.
    /// 클라이언트는 시작 시각부터 지난 시간으로 연출을 직접 계산한다.
    /// 낙하: 서버가 RpcFall(충돌 시각)을 보내고 0.7초 경고 → 적 피해는 서버, 내 캐릭터 피해는 각 PC가 판정해 자기 보고.
    /// 수치는 검증용 (형성 5초, 재생성 10초).
    /// </summary>
    public class ProtoIcicle : NetworkBehaviour
    {
        public const float FormSeconds = 5f;
        public const float CooldownSeconds = 10f;
        public const float WarningSeconds = 0.7f;
        public const float Radius = 5f;
        public const int FallDamage = 120;

        public static ProtoIcicle Instance { get; private set; }

        [SyncVar(hook = nameof(OnStateChanged))] public IcicleState state;
        [SyncVar] public double stateStartTime;
        [SyncVar] public int hp;

        public Transform visual;
        public Transform warningDisk;

        // 측정: 각 PC가 상태 변화를 받은 순서와 시각을 로그로 남긴다
        public int StateChangesSeen;
        public int FallsSeen;

        IcicleCore core;
        double impactTime = -1;
        bool selfChecked = true;

        void Awake() => Instance = this;

        public override void OnStartServer()
        {
            core = new IcicleCore { Broken = OnBroken };
            ProtoServerGame.Instance.RegisterTarget(netId, core);
            SetState(IcicleState.Forming);
        }

        public override void OnStopServer() => ProtoServerGame.Instance?.UnregisterTarget(netId);

        [Server]
        void SetState(IcicleState next)
        {
            state = next;
            stateStartTime = NetworkTime.time;
            core.Breakable = next == IcicleState.Breakable;
            if (next == IcicleState.Breakable) core.Hp = IcicleCore.MaxHp;
            hp = core.Hp;
        }

        [Server]
        void OnBroken()
        {
            hp = 0;
            SetState(IcicleState.Falling);
            impactTime = NetworkTime.time + WarningSeconds;
            RpcFall(impactTime);
        }

        void Update()
        {
            if (isServer) ServerUpdate();
            if (isClient) ClientUpdate();
        }

        [Server]
        void ServerUpdate()
        {
            hp = core.Hp;
            var elapsed = NetworkTime.time - stateStartTime;
            switch (state)
            {
                case IcicleState.Forming when elapsed >= FormSeconds:
                    SetState(IcicleState.Breakable);
                    break;
                case IcicleState.Falling when NetworkTime.time >= impactTime:
                    DamageEnemiesInRadius();
                    SetState(IcicleState.Cooldown);
                    break;
                case IcicleState.Cooldown when elapsed >= CooldownSeconds:
                    SetState(IcicleState.Forming);
                    break;
            }
        }

        [Server]
        void DamageEnemiesInRadius()
        {
            // 피해로 적이 제거되면 spawned가 바뀌므로 대상을 먼저 모은다
            var hits = new System.Collections.Generic.List<uint>();
            foreach (var identity in NetworkServer.spawned.Values)
            {
                if (identity == null || !identity.TryGetComponent<ProtoEnemy>(out _)) continue;
                if (Flat(identity.transform.position - transform.position) <= Radius) hits.Add(identity.netId);
            }

            foreach (var id in hits)
                if (ProtoServerGame.Instance.TryGetTarget(id, out var target))
                    target.TakeDamage(new DamageInfo(FallDamage));
            ProtoLog.Write($"ICICLE impact enemies_hit={hits.Count}");
        }

        [ClientRpc]
        void RpcFall(double impact)
        {
            FallsSeen++;
            impactTime = impact;
            selfChecked = false;
            ProtoLog.Write($"ICICLE fall_rpc lead={(impact - NetworkTime.time) * 1000:0}ms");
        }

        [Client]
        void ClientUpdate()
        {
            // 형성 연출: 시작 시각부터 지난 시간으로 직접 계산 (매 프레임 받지 않는다)
            if (visual != null)
            {
                var t = state == IcicleState.Forming
                    ? Mathf.Clamp01((float)((NetworkTime.time - stateStartTime) / FormSeconds))
                    : state == IcicleState.Breakable ? 1f : 0f;
                visual.localScale = new Vector3(1f, Mathf.Max(0.05f, t) * 3f, 1f);
            }

            if (warningDisk != null)
                warningDisk.gameObject.SetActive(state == IcicleState.Falling);

            // 내 캐릭터 낙하 판정: 충돌 시각에 범위 안이면 자기 보고
            if (!selfChecked && NetworkTime.time >= impactTime)
            {
                selfChecked = true;
                var me = ProtoPlayer.Local;
                if (me != null && !me.downed && Flat(me.transform.position - transform.position) <= Radius)
                {
                    me.CmdReportSelfHit(FallDamage);
                    ProtoLog.Write("ICICLE self_hit");
                }
            }
        }

        void OnStateChanged(IcicleState _, IcicleState next)
        {
            StateChangesSeen++;
            ProtoLog.Write($"ICICLE state={next}");
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
    }
}
