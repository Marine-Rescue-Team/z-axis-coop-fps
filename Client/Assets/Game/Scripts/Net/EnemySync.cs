using System;
using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.MatchFlow;
using Game.Pooling;
using Game.Runtime;
using Game.Waves;
using Mirror;
using UnityEngine;

namespace Game.Net
{
    /// <summary>
    /// 서버의 적을 모든 클라에 보인다(#191). MatchSync 프리팹에 함께 있어 방마다 하나다. 웨이브, 두뇌, 길찾기는 서버에서만 돈다.
    /// <para>
    /// 적마다 네트워크 오브젝트를 두지 않고 여기서 모두 보낸다. 나옴, 상태(체력, 쓰러짐), 사라짐은 바뀔 때 빠짐없이 순서대로 보내고(Reliable),
    /// 위치는 모든 적을 한 묶음으로 일정한 간격마다 보낸다(Unreliable). 적은 서버가 붙인 번호로 가리킨다.
    /// </para>
    /// 재시작하면 이전 판의 적이 서버에서 모두 빠지므로 클라에서도 사라진다. 번호를 다시 쓰지 않아 늦게 온 위치가 새 적에 섞이지 않는다.
    /// <para>
    /// 근접 타격, 사격, 투척은 일어난 순간 보낸다(#199). 투척물이 터진 자리도 터진 순간 따로 보낸다(#335). 날아가다 상자에 부딪힐 수 있고,
    /// 클라가 따로 정하면 같은 순간 부서진 상자 때문에 자리가 어긋날 수 있기 때문이다. 그래서 폭발이 보이는 때도 피해가 도착하는 때와 같다.
    /// 적의 모습은 부드럽게 잇느라 조금 늦게 보이지만, 피하는 데 중요한 것은 떨어지는 때라 그쪽에 맞춘다. 플레이어 넉백은 PlayerSkillSync가 보낸다.
    /// </para>
    /// </summary>
    public sealed class EnemySync : NetworkBehaviour
    {
        // 위치를 보내는 간격, 초. 임시 값.
        private const double SendInterval = 1.0 / 20.0;

        // 한 묶음에 넣는 적의 수. 묶음(18바이트씩)이 Unreliable 한 번에 보낼 수 있는 크기를 넘지 않게 한다. 넘으면 나눠 보낸다.
        private const int MovesPerBatch = 50;

        // 서버: 지금 있는 적.
        private readonly List<Tracked> tracked = new List<Tracked>();

        // 서버: 공격을 듣고 있는 오브젝트. 풀에서 다시 나와도 한 번만 듣는다.
        private readonly HashSet<EnemyAttackFeedback> watched = new HashSet<EnemyAttackFeedback>();
        private WaveSpawner waves;
        private uint lastId;

        // 서버: 모두를 별로 보는 상태(#355)와 마지막으로 보낸 때의 번호.
        private EnemyContext context;
        private int sentVisionVersion;
        private double nextSendAt;

        // 클라: 이 PC에 보이는 적.
        private EnemyReplicas replicas;
        private MatchSync match;

        /// <summary>클라: 이 PC에 보이는 적들. 아직 하나도 받지 않았으면 null.</summary>
        public EnemyReplicas Replicas => replicas;

        /// <summary>
        /// 이 오브젝트가 지금 나타내는 적의 번호. 서버와 클라 모두에서 쓴다(#193, #195). 적이 아니거나 이미 사라졌으면 false.
        /// 서버에서 방금 나온 적은 이번 프레임 끝에 클라에 알려지므로, 그 전에 보낸 번호는 클라가 모를 수 있다.
        /// </summary>
        public bool TryGetId(UnitLink link, out uint id)
        {
            id = 0;
            if (link == null)
            {
                return false;
            }

            if (!isServer)
            {
                return replicas != null && replicas.TryGetId(link, out id);
            }

            foreach (var enemy in tracked)
            {
                if (ReferenceEquals(enemy.Link, link) && enemy.IsPresent)
                {
                    id = enemy.Id;
                    return true;
                }
            }

            return false;
        }

        /// <summary>번호로 적을 찾는다. 서버와 클라 모두에서 쓴다. 없는 번호거나 이미 사라졌으면 false. 쓰러져 남아 있는 적은 찾는다.</summary>
        public bool TryGetEnemy(uint id, out UnitLink link)
        {
            link = null;
            if (!isServer)
            {
                return replicas != null && replicas.TryGet(id, out link);
            }

            foreach (var enemy in tracked)
            {
                if (enemy.Id == id && enemy.IsPresent)
                {
                    link = enemy.Link;
                    return true;
                }
            }

            return false;
        }

        private void Awake()
        {
            match = GetComponent<MatchSync>();
        }

        public override void OnStartServer()
        {
            waves = FindAnyObjectByType<WaveSpawner>();
            if (waves == null)
            {
                Debug.LogError("[RoomServer] 게임 씬에 WaveSpawner가 없어 적을 보낼 수 없다.");
                return;
            }

            waves.EnemySpawned += OnEnemySpawned;
            context = FindAnyObjectByType<EnemyContext>();
            sentVisionVersion = context != null ? StarVision.Of(context).Version : 0;
        }

        public override void OnStopServer()
        {
            if (waves != null)
            {
                waves.EnemySpawned -= OnEnemySpawned;
            }

            foreach (var feedback in watched)
            {
                feedback.Reported -= OnAttacked;
                feedback.ThrowLanded -= OnThrowLanded;
            }

            watched.Clear();
            tracked.Clear();
        }

        public override void OnStopClient()
        {
            replicas?.Clear();
            ShowStarVision(null, 0f);
        }

        // 접속한 순간 이미 나와 있는 적. 아직 알리지 않은 적은 곧 RpcSpawn으로 간다.
        public override void OnSerialize(NetworkWriter writer, bool initialState)
        {
            base.OnSerialize(writer, initialState);
            if (!initialState)
            {
                return;
            }

            var count = 0;
            foreach (var enemy in tracked)
            {
                count += enemy.Announced ? 1 : 0;
            }

            writer.WriteInt(count);
            foreach (var enemy in tracked)
            {
                if (enemy.Announced)
                {
                    writer.Write(Describe(enemy));
                }
            }

            var vision = context != null ? StarVision.Of(context) : null;
            writer.WriteString(vision != null ? vision.TypeId : null);
            writer.WriteFloat(vision != null ? vision.Remaining : 0f);
        }

        public override void OnDeserialize(NetworkReader reader, bool initialState)
        {
            base.OnDeserialize(reader, initialState);
            if (!initialState)
            {
                return;
            }

            for (var left = reader.ReadInt(); left > 0; left--)
            {
                SpawnReplica(reader.Read<EnemySpawnData>());
            }

            var starType = reader.ReadString();
            ShowStarVision(starType, reader.ReadFloat());
        }

        private void Update()
        {
            // Mirror의 시간선은 서버 전송 간격만큼만 늦다. 위치는 더 뜸하게 오므로 한 간격 더 늦춘다(PlayerMoveSync와 같다).
            if (!isServer)
            {
                replicas?.Follow(NetworkTime.unscaledTime - SendInterval);
            }
        }

        // 이번 프레임의 웨이브, 이동, 피해가 끝난 뒤에 본다. Mirror는 그 뒤에 보낸다.
        private void LateUpdate()
        {
            if (!isServer)
            {
                return;
            }

            SendChanges();
            var now = NetworkTime.localTime;
            if (now >= nextSendAt)
            {
                nextSendAt = Math.Max(nextSendAt + SendInterval, now);
                SendMoves();
            }
        }

        // ---- 서버 ----

        private void OnEnemySpawned(WaveSpawner source, UnitLink link, EnemyTypeAsset type)
        {
            tracked.Add(new Tracked { Id = ++lastId, Type = type.Id, Link = link, Unit = link.Unit,
                BoostBody = link.GetComponent<EnemyBoostBody>() });
            watched.RemoveWhere(body => body == null);
            if (link.TryGetComponent<EnemyAttackFeedback>(out var feedback) && watched.Add(feedback))
            {
                feedback.Reported += OnAttacked;
                feedback.ThrowLanded += OnThrowLanded;
            }
        }

        // 던진 적이 이미 사라졌어도 보낸다.
        private void OnThrowLanded(uint throwId, Vector3 point)
        {
            RpcThrowLanded(throwId, point);
        }

        private void OnAttacked(EnemyAttackFeedback feedback, EnemyAttackView attack)
        {
            foreach (var enemy in tracked)
            {
                if (!enemy.IsPresent || enemy.Link.gameObject != feedback.gameObject)
                {
                    continue;
                }

                if (attack.Kind == EnemyAttackKind.Throw)
                {
                    RpcThrow(enemy.Type, attack);
                }
                else
                {
                    // 나온 프레임에 바로 공격해도 클라가 누구의 공격인지 알게 먼저 알린다.
                    if (!enemy.Announced)
                    {
                        Announce(enemy, enemy.Unit.CaptureSnapshot());
                    }

                    RpcAttack(enemy.Id, attack);
                }

                return;
            }
        }

        // 사라진 적을 먼저 보내, 재시작처럼 한 프레임에 바뀌어도 클라의 풀이 이전 적의 오브젝트를 다시 쓰게 한다.
        private void SendChanges()
        {
            for (var i = tracked.Count - 1; i >= 0; i--)
            {
                var enemy = tracked[i];
                if (!enemy.IsPresent)
                {
                    tracked.RemoveAt(i);
                    if (enemy.Announced)
                    {
                        SendRemoval(enemy);
                    }
                }
            }

            foreach (var enemy in tracked)
            {
                var state = enemy.Unit.CaptureSnapshot();
                if (!enemy.Announced)
                {
                    Announce(enemy, state);
                }
                else if (!state.EqualsExceptTime(enemy.Sent))
                {
                    enemy.Sent = state;
                    RpcState(enemy.Id, state);
                }

                var boost = enemy.Boost;
                if (boost != enemy.SentBoost)
                {
                    enemy.SentBoost = boost;
                    RpcBoost(enemy.Id, boost);
                }
            }

            if (context != null)
            {
                var vision = StarVision.Of(context);
                if (vision.Version != sentVisionVersion)
                {
                    sentVisionVersion = vision.Version;
                    RpcStarVision(vision.TypeId, vision.Remaining);
                }
            }
        }

        private void Announce(Tracked enemy, UnitSnapshot state)
        {
            enemy.Announced = true;
            enemy.Sent = state;
            enemy.SentBoost = enemy.Boost;
            RpcSpawn(Describe(enemy));
        }

        // 쓰러지자마자 빠졌으면 쓰러진 것부터 보인다.
        private void SendRemoval(Tracked enemy)
        {
            var state = enemy.Unit.CaptureSnapshot();
            if (state.State != enemy.Sent.State)
            {
                RpcState(enemy.Id, new UnitSnapshot(state.Health, state.MaxHealth, state.State, state.InvincibleRemaining,
                    state.DownedDirection));
            }

            RpcRemove(enemy.Id);
        }

        private void SendMoves()
        {
            for (var start = 0; start < tracked.Count; start += MovesPerBatch)
            {
                using (var writer = NetworkWriterPool.Get())
                {
                    var end = Math.Min(start + MovesPerBatch, tracked.Count);
                    for (var i = start; i < end; i++)
                    {
                        var body = tracked[i].Link.transform;
                        new EnemyMove { Id = tracked[i].Id, Position = body.position, Yaw = body.eulerAngles.y }.Write(writer);
                    }

                    RpcMoves(writer.ToArraySegment());
                }
            }
        }

        private static EnemySpawnData Describe(Tracked enemy)
        {
            var body = enemy.Link.transform;
            return new EnemySpawnData
            {
                Id = enemy.Id,
                Type = enemy.Type,
                Position = body.position,
                Yaw = body.eulerAngles.y,
                Unit = enemy.Unit.CaptureSnapshot(),
                Boost = enemy.Boost,
            };
        }

        // ---- 클라 ----

        [ClientRpc]
        private void RpcSpawn(EnemySpawnData data)
        {
            SpawnReplica(data);
        }

        [ClientRpc]
        private void RpcState(uint id, UnitSnapshot state)
        {
            replicas?.ApplyState(id, state);
        }

        [ClientRpc]
        private void RpcBoost(uint id, EnemyBoostFlags flags)
        {
            replicas?.ShowBoost(id, flags);
        }

        [ClientRpc]
        private void RpcStarVision(string starType, float remaining)
        {
            ShowStarVision(starType, remaining);
        }

        [ClientRpc]
        private void RpcRemove(uint id)
        {
            replicas?.Remove(id);
        }

        [ClientRpc]
        private void RpcAttack(uint id, EnemyAttackView attack)
        {
            replicas?.ShowAttack(id, attack);
        }

        [ClientRpc]
        private void RpcThrow(string type, EnemyAttackView attack)
        {
            // 서버의 투척물은 판이 끝나면 터지지 않고 사라진다.
            replicas?.Throw(type, attack, () => match != null && match.State == MatchState.InProgress);
        }

        [ClientRpc]
        private void RpcThrowLanded(uint throwId, Vector3 point)
        {
            replicas?.LandThrow(throwId, point);
        }

        [ClientRpc(channel = Channels.Unreliable)]
        private void RpcMoves(ArraySegment<byte> batch)
        {
            if (replicas == null)
            {
                return;
            }

            using (var reader = NetworkReaderPool.Get(batch))
            {
                while (reader.Remaining >= EnemyMove.Size)
                {
                    replicas.AddMove(EnemyMove.Read(reader), NetworkClient.connection.remoteTimeStamp, NetworkTime.localTime);
                }
            }
        }

        // 모두를 별로 보인다(#355). 남은 시간이 없으면 끈다.
        private static void ShowStarVision(string starType, float remaining)
        {
            var scene = FindAnyObjectByType<EnemyContext>();
            if (scene == null)
            {
                return;
            }

            var vision = StarVision.Of(scene);
            if (!(remaining > 0f))
            {
                vision.End();
                return;
            }

            var runner = FindAnyObjectByType<MatchRunner>();
            if (runner != null && runner.Plan != null && runner.Plan.TryFindEnemy(starType, out var type) && type.Prefab != null
                && type.Prefab.TryGetComponent<StarOrnament>(out var star))
            {
                vision.Begin(starType, star.DisguisePrefab, remaining);
            }
        }

        private void SpawnReplica(EnemySpawnData data)
        {
            if (replicas == null)
            {
                var pool = FindAnyObjectByType<PoolService>();
                var runner = FindAnyObjectByType<MatchRunner>();
                if (pool == null || runner == null || runner.Plan == null)
                {
                    Debug.LogError("[Room] 게임 씬에 PoolService나 판 계획이 없어 적을 표시할 수 없다.");
                    return;
                }

                var plan = runner.Plan;
                replicas = new EnemyReplicas(pool, id => plan.TryFindEnemy(id, out var type) ? type : null);
            }

            replicas.Spawn(data);
        }

        private sealed class Tracked
        {
            public uint Id;
            public string Type;
            public UnitLink Link;
            public Unit Unit;
            public bool Announced;
            public UnitSnapshot Sent;
            public EnemyBoostFlags SentBoost;

            // 강화를 받지 않는 적(보스, 북)은 언제나 None.
            public EnemyBoostFlags Boost => BoostBody != null ? BoostBody.Flags : EnemyBoostFlags.None;

            public EnemyBoostBody BoostBody;

            // 풀에 돌아간 오브젝트는 이미 다른 적으로 나와 있을 수 있어 유닛으로 견준다.
            public bool IsPresent => !Unit.IsRemoved && Link != null && ReferenceEquals(Link.Unit, Unit);
        }
    }
}
