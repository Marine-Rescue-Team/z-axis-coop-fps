using System.Collections.Generic;
using Game.Core;
using Mirror;
using UnityEngine;
using Num = System.Numerics;

namespace Proto
{
    /// <summary>
    /// 서버에서만 존재하는 게임 규칙의 정본. Game.Core의 UnitRegistry를 여기서만 돌린다.
    /// 클라이언트는 SyncVar로 결과만 받는다.
    /// </summary>
    public sealed class ProtoServerGame
    {
        public static ProtoServerGame Instance { get; private set; }

        public readonly UnitRegistry Registry = new UnitRegistry();
        public readonly UnitDefinition PlayerDef = new UnitDefinition(250, false, true, 10f, RevivePointRule.TeamRevivePoint, 1f);
        public readonly UnitDefinition EnemyDef = new UnitDefinition(100, true, false, 0f, RevivePointRule.DownedPosition, 1f);

        // 명중 요청의 대상이 될 수 있는 것: netId -> 피해 대상
        readonly Dictionary<uint, IDamageable> targets = new Dictionary<uint, IDamageable>();

        // 측정값
        public readonly int[] HitResults = new int[8];
        public int MoveViolations;
        public int SelfHitReports;
        public int EnemiesKilled;

        // 액션·물리 테스트 측정값
        public readonly int[] ActionAccepted = new int[ActionRules.Count];
        public readonly int[] ActionRejected = new int[ActionRules.Count];
        public int ProjectileHitsEnemy;
        public int CollisionEvents;
        public int TriggerEvents;
        public int ExplosionTargets;

        // 적 공격·몸 충돌 측정값
        public int EnemyAttacks, EnemyAttackHits, EnemyAttackDodged;
        public int BodyChecks, BodyOverlaps, BodyCorrections;

        public static void Start()
        {
            Instance = new ProtoServerGame();
            Instance.Registry.SetRevivePoint(Team.Player, ToNum(ProtoWorld.RevivePoint));
        }

        public static void Stop() => Instance = null;

        public void RegisterTarget(uint netId, IDamageable target) => targets[netId] = target;
        public void UnregisterTarget(uint netId) => targets.Remove(netId);
        public bool TryGetTarget(uint netId, out IDamageable target) => targets.TryGetValue(netId, out target);

        public void Tick(float dt) => Registry.Tick(dt);

        public static Num.Vector3 ToNum(Vector3 v) => new Num.Vector3(v.x, v.y, v.z);
        public static Vector3 ToUnity(Num.Vector3 v) => new Vector3(v.X, v.Y, v.Z);

        /// <summary>netId로 NetworkIdentity의 위치를 얻는다 (사거리 확인용).</summary>
        public static bool TryGetPosition(uint netId, out Vector3 position)
        {
            if (NetworkServer.spawned.TryGetValue(netId, out var identity) && identity != null)
            {
                position = identity.transform.position;
                return true;
            }

            position = default;
            return false;
        }
    }
}
