using Game.Core;
using Mirror;
using UnityEngine;
using UnityEngine.AI;

namespace Proto
{
    /// <summary>
    /// 일반 적. 서버에서만 NavMesh로 움직이고, 클라이언트는 NetworkTransform(서버→클라, 15Hz)을 보간해 그린다.
    /// - 이동: 가까운 플레이어가 있으면 쫓고, 없으면 거점으로 간다. 거점에 닿으면 입구로 돌아간다.
    /// - 공격 (서버 정본): 사거리 안 → 예비 동작 방송(RpcWindup) → 0.4초 뒤 서버가 거리를 다시 재서 명중/회피 판정
    ///   → 명중이면 서버가 피해(Game.Core)를 주고, 맞은 사람 PC에 넉백(TargetKnockback)을 보낸다 → 결과는 RpcAttackResult로 전원에게
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class ProtoEnemy : NetworkBehaviour
    {
        public const float BodyRadius = 0.5f;

        [SyncVar(hook = nameof(OnHealthChanged))] public int health = 100;

        // 피격 표시: 체력이 줄면 모든 클라이언트에서 적 위에 흰 점이 반짝인다
        void OnHealthChanged(int before, int after)
        {
            if (after < before) ProtoFx.Flash(transform.position + Vector3.up * 2.2f, 0.3f, Color.white, 0.2f);
        }

        Unit unit;
        NavMeshAgent agent;

        // 서버 전용: 추적·공격 상태
        ProtoPlayer chaseTarget;
        float nextRepath;
        float nextAttack;
        ProtoPlayer windupTarget;
        float windupHitAt;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.enabled = false; // 서버에서만 켠다
        }

        public override void OnStartServer()
        {
            var game = ProtoServerGame.Instance;
            unit = game.Registry.Create(game.EnemyDef, Team.Enemy, ProtoServerGame.ToNum(transform.position));
            health = unit.CurrentHealth;
            unit.Damaged += (_, __) => health = unit.CurrentHealth;
            unit.Removed += _ =>
            {
                game.EnemiesKilled++;
                if (isServer) NetworkServer.Destroy(gameObject);
            };
            game.RegisterTarget(netId, unit);

            agent.enabled = true;
            agent.Warp(transform.position);
            agent.speed = 3.5f;
            agent.SetDestination(ProtoWorld.GatePosition);
            nextAttack = Time.time + Random.Range(0f, 1f);
        }

        public override void OnStopServer()
        {
            ProtoServerGame.Instance?.UnregisterTarget(netId);
        }

        /// <summary>서버 전용 넉백. NavMesh 위에서만 밀린다 (벽을 뚫지 않음).</summary>
        [Server]
        public void Knockback(Vector3 offset)
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh) agent.Move(offset);
        }

        [ServerCallback]
        void Update()
        {
            if (unit == null || !agent.enabled) return;
            unit.Position = ProtoServerGame.ToNum(transform.position);

            // 예비 동작이 끝나는 순간 명중 판정
            if (windupTarget != null && Time.time >= windupHitAt) ResolveAttack();

            // 0.25초마다 추적 대상을 고르고 경로를 갱신한다
            if (Time.time >= nextRepath)
            {
                nextRepath = Time.time + 0.25f;
                chaseTarget = NearestPlayer(EnemyRules.AggroRange);
                if (chaseTarget != null)
                {
                    agent.stoppingDistance = EnemyRules.StopDistance;
                    agent.SetDestination(chaseTarget.transform.position);
                }
                else if (agent.stoppingDistance > 0f)
                {
                    agent.stoppingDistance = 0f;
                    agent.SetDestination(ProtoWorld.GatePosition);
                }
            }

            // 사거리 안이면 예비 동작 시작
            if (chaseTarget != null && windupTarget == null && Time.time >= nextAttack &&
                FlatDistance(chaseTarget.transform.position) <= EnemyRules.AttackRange)
            {
                windupTarget = chaseTarget;
                windupHitAt = Time.time + EnemyRules.Windup;
                nextAttack = Time.time + EnemyRules.Cooldown;
                ProtoServerGame.Instance.EnemyAttacks++;
                RpcWindup(windupTarget.netId);
            }

            // 거점 도착: 입구로 돌아간다 (부하를 일정하게 유지)
            if (chaseTarget == null && !agent.pathPending && agent.remainingDistance < 4f)
            {
                var entrance = ProtoWorld.Entrances[Random.Range(0, ProtoWorld.Entrances.Length)];
                agent.Warp(entrance);
                agent.SetDestination(ProtoWorld.GatePosition);
            }
        }

        [Server]
        void ResolveAttack()
        {
            var target = windupTarget;
            windupTarget = null;
            var game = ProtoServerGame.Instance;

            // 예비 동작 동안 사거리 밖으로 나갔거나 쓰러졌으면 회피
            var hit = target != null && !target.downed && FlatDistance(target.transform.position) <= EnemyRules.HitRange;
            if (hit)
            {
                game.EnemyAttackHits++;
                var push = target.transform.position - transform.position;
                push.y = 0f;
                target.ServerTakeEnemyHit(EnemyRules.Damage, push.normalized * EnemyRules.KnockbackDistance);
            }
            else game.EnemyAttackDodged++;

            if (target != null) RpcAttackResult(target.netId, hit);
        }

        ProtoPlayer NearestPlayer(float range)
        {
            ProtoPlayer best = null;
            var bestDist = range;
            foreach (var p in ProtoPlayer.ServerAll)
            {
                if (p == null || p.downed) continue;
                var d = FlatDistance(p.transform.position);
                if (d < bestDist) { bestDist = d; best = p; }
            }
            return best;
        }

        float FlatDistance(Vector3 other)
        {
            var a = transform.position;
            return Vector2.Distance(new Vector2(a.x, a.z), new Vector2(other.x, other.z));
        }

        // ---------- 전원에게 ----------

        [ClientRpc]
        void RpcWindup(uint targetNetId)
        {
            // 예비 동작: 적 머리 위 주황 표시 (이걸 보고 피한다)
            ProtoFx.Flash(transform.position + Vector3.up * 2.4f, 0.45f, new Color(1f, 0.55f, 0.1f), EnemyRules.Windup);
            if (ProtoPlayer.Local != null && ProtoPlayer.Local.netId == targetNetId) ProtoPlayer.Local.EnemyWindupsSeen++;
        }

        [ClientRpc]
        void RpcAttackResult(uint targetNetId, bool hit)
        {
            if (!NetworkClient.spawned.TryGetValue(targetNetId, out var identity) || identity == null) return;
            var pos = identity.transform.position + Vector3.up * 1f;
            ProtoFx.Tracer(transform.position + Vector3.up * 1f, pos, hit ? Color.red : Color.gray, 0.15f);
            if (hit) ProtoFx.Flash(pos, 0.6f, Color.red, 0.25f);

            var local = ProtoPlayer.Local;
            if (local == null || local.netId != targetNetId) return;
            if (hit) local.EnemyHitsTaken++;
            else local.EnemyDodges++;
            ProtoDemoUI.AddEvent(hit ? $"적 공격 명중 -{EnemyRules.Damage}" : "적 공격 회피");
        }
    }

    /// <summary>적 공격·몸 충돌 수치. 한곳에 모아 둔다.</summary>
    public static class EnemyRules
    {
        public const float AggroRange = 10f;       // 이 안의 플레이어를 쫓는다
        public const float StopDistance = 1.2f;    // 이만큼 떨어져 멈춘다 (몸이 겹치지 않게)
        public const float AttackRange = 1.8f;     // 예비 동작 시작 거리
        public const float HitRange = 2.3f;        // 판정 순간 이 안에 있으면 명중 (빠져나가면 회피)
        public const float Windup = 0.4f;          // 예비 동작 시간
        public const float Cooldown = 1.5f;
        public const int Damage = 15;
        public const float KnockbackDistance = 2f;

        // 몸 충돌: 클라가 먼저 밀어내고(예측), 서버는 자기 위치 기준으로 겹침이 이보다 깊으면 보정한다
        public const float BodyMinDistance = ProtoEnemy.BodyRadius + 0.5f; // 적 반지름 + 플레이어 반지름
        public const float ServerOverlapTolerance = 0.45f;                  // 적 보간 지연(15Hz) 만큼 여유
    }
}
