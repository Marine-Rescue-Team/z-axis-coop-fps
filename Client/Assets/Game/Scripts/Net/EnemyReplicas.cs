using System;
using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.Enemies;
using Game.Pooling;
using Game.Runtime;
using Mirror;
using UnityEngine;

namespace Game.Net
{
    /// <summary>
    /// 클라에 보이는 적들(#191). 서버가 알린 적을 혼자 하는 판과 같은 풀에서 꺼내 복제 유닛(Unit.CreateReplica)에 잇고, 받은 위치로 옮긴다.
    /// 두뇌는 초기화하지 않아 생기지 않고, 이동 계산(UnitMotorDriver)은 끈다. 모르는 번호로 온 상태와 위치는 버린다(이미 사라졌거나 아직 나오지 않은 적).
    /// </summary>
    public sealed class EnemyReplicas
    {
        private const int BufferLimit = 32;

        private readonly IObjectSpawner spawner;
        private readonly Func<string, EnemyTypeAsset> findType;
        private readonly Dictionary<uint, Replica> replicas = new Dictionary<uint, Replica>();

        // 날아가는 투척물. 풀에서 다시 쓰일 수 있어 VisualThrowId로 아직 그 투척인지 본다.
        private readonly Dictionary<uint, EnemyProjectile> thrown = new Dictionary<uint, EnemyProjectile>();
        private readonly List<uint> finished = new List<uint>();

        public EnemyReplicas(IObjectSpawner spawner, Func<string, EnemyTypeAsset> findType)
        {
            this.spawner = spawner ?? throw new ArgumentNullException(nameof(spawner));
            this.findType = findType ?? throw new ArgumentNullException(nameof(findType));
        }

        public int Count => replicas.Count;

        /// <summary>적 번호로 이 PC의 오브젝트를 찾는다.</summary>
        public bool TryGet(uint id, out UnitLink link)
        {
            link = replicas.TryGetValue(id, out var replica) ? replica.Link : null;
            return link != null;
        }

        /// <summary>이 PC의 오브젝트가 지금 나타내는 적의 번호를 찾는다.</summary>
        public bool TryGetId(UnitLink link, out uint id)
        {
            if (link != null)
            {
                foreach (var pair in replicas)
                {
                    if (ReferenceEquals(pair.Value.Link, link))
                    {
                        id = pair.Key;
                        return true;
                    }
                }
            }

            id = 0;
            return false;
        }

        /// <summary>적을 꺼낸다. 이미 있는 번호면 아무 일도 하지 않는다.</summary>
        public void Spawn(EnemySpawnData data)
        {
            if (replicas.ContainsKey(data.Id))
            {
                return;
            }

            var type = findType(data.Type);
            if (type == null || type.Prefab == null || type.Unit == null)
            {
                Debug.LogError($"[Room] 적 종류 '{data.Type}'를 찾을 수 없어 표시하지 못한다. 서버와 빌드가 다를 수 있다.");
                return;
            }

            var instance = spawner.Spawn(type.Prefab, data.Position, Quaternion.Euler(0f, data.Yaw, 0f));
            if (instance == null)
            {
                return;
            }

            if (!instance.TryGetComponent<UnitLink>(out var link))
            {
                Debug.LogError($"[Room] 적 '{data.Type}' 프리팹 최상위에 UnitLink가 없다.");
                spawner.Despawn(instance);
                return;
            }

            SetMotor(instance, false);
            var unit = Unit.CreateReplica(type.Unit.ToDefinition(), Team.Enemy, data.Position.ToNumerics(), data.Unit);
            link.Bind(unit);
            replicas.Add(data.Id, new Replica(link, unit));
            ShowBoost(data.Id, data.Boost);
        }

        /// <summary>적에 걸린 강화의 표시를 바꾼다(#354).</summary>
        public void ShowBoost(uint id, EnemyBoostFlags flags)
        {
            if (replicas.TryGetValue(id, out var replica) && replica.Link != null
                && replica.Link.TryGetComponent<EnemyBoostBody>(out var body))
            {
                body.Show(flags);
            }
        }

        public void ApplyState(uint id, UnitSnapshot state)
        {
            if (replicas.TryGetValue(id, out var replica) && replica.Link != null)
            {
                replica.Link.ApplySnapshot(state);
            }
        }

        /// <summary>적의 근접 타격이나 사격을 보인다(#199).</summary>
        public void ShowAttack(uint id, EnemyAttackView attack)
        {
            if (replicas.TryGetValue(id, out var replica) && replica.Link != null
                && replica.Link.TryGetComponent<EnemyAttackFeedback>(out var feedback))
            {
                feedback.Show(attack);
            }
        }

        /// <summary>
        /// 투척물을 날린다(#199). 피해는 서버가 따로 보낸다. 던진 적이 이미 사라졌어도 보이게 적 번호가 아니라 종류로 찾는다.
        /// 터지는 자리와 때는 LandThrow로 온다(#335). keepsFlying이 false를 돌려주면(판이 끝남) 터지지 않고 사라진다.
        /// </summary>
        public void Throw(string typeId, EnemyAttackView attack, Func<bool> keepsFlying)
        {
            var type = findType(typeId);
            if (type == null || type.ProjectilePrefab == null)
            {
                return;
            }

            var instance = spawner.Spawn(type.ProjectilePrefab, attack.From, Quaternion.identity);
            if (instance == null)
            {
                return;
            }

            if (instance.TryGetComponent<EnemyProjectile>(out var projectile))
            {
                ForgetFinishedThrows();
                projectile.LaunchVisual(attack.ThrowId, attack.From, attack.To, attack.FlightTime,
                    type.ToRangedHarasserSettings().BlastRadius, spawner, keepsFlying);
                thrown[attack.ThrowId] = projectile;
            }
            else
            {
                spawner.Despawn(instance);
            }
        }

        /// <summary>투척물이 서버에서 point에 터졌다(#335). 모르는 투척이거나 이미 사라졌으면 아무 일도 하지 않는다.</summary>
        public void LandThrow(uint throwId, Vector3 point)
        {
            if (thrown.Remove(throwId, out var projectile) && IsFlying(throwId, projectile))
            {
                projectile.LandVisual(point);
            }
        }

        // 판이 끝나 알림 없이 사라진 투척물이 쌓이지 않게 한다.
        private void ForgetFinishedThrows()
        {
            finished.Clear();
            foreach (var pair in thrown)
            {
                if (!IsFlying(pair.Key, pair.Value))
                {
                    finished.Add(pair.Key);
                }
            }

            foreach (var id in finished)
            {
                thrown.Remove(id);
            }
        }

        private static bool IsFlying(uint throwId, EnemyProjectile projectile)
        {
            return projectile != null && projectile.VisualThrowId == throwId;
        }

        /// <summary>받은 위치를 쌓아 둔다. 옮기는 것은 Follow가 한다.</summary>
        /// <param name="remoteTime">서버가 보낸 시각, 초.</param>
        /// <param name="localTime">받은 시각, 초.</param>
        public void AddMove(EnemyMove move, double remoteTime, double localTime)
        {
            if (replicas.TryGetValue(move.Id, out var replica))
            {
                SnapshotInterpolation.InsertIfNotExists(replica.Moves, BufferLimit, new Received
                {
                    remoteTime = remoteTime,
                    localTime = localTime,
                    Move = move,
                });
            }
        }

        /// <summary>모든 적을 서버 시각 time의 자리로 옮긴다. 받은 두 위치 사이를 잇는다.</summary>
        public void Follow(double time)
        {
            foreach (var replica in replicas.Values)
            {
                if (replica.Moves.Count == 0 || replica.Link == null)
                {
                    continue;
                }

                SnapshotInterpolation.StepInterpolation(replica.Moves, time, out var from, out var to, out var t);
                var ratio = (float)t;
                replica.Link.transform.SetPositionAndRotation(
                    Vector3.Lerp(from.Move.Position, to.Move.Position, ratio),
                    Quaternion.Euler(0f, Mathf.LerpAngle(from.Move.Yaw, to.Move.Yaw, ratio), 0f));
            }
        }

        /// <summary>적을 치우고 풀에 돌려준다.</summary>
        public void Remove(uint id)
        {
            if (replicas.Remove(id, out var replica))
            {
                Release(replica);
            }
        }

        public void Clear()
        {
            foreach (var replica in replicas.Values)
            {
                Release(replica);
            }

            replicas.Clear();
        }

        // 서버의 WaveSpawner와 같은 순서로 놓는다: 연결을 풀고, 유닛을 빼고, 풀에 넣는다.
        private void Release(Replica replica)
        {
            var link = replica.Link;
            if (link != null)
            {
                link.Unbind();
            }

            replica.Unit.Remove();

            // 씬이 닫히는 중이면 오브젝트나 풀이 먼저 파괴됐을 수 있다.
            if (link == null || (spawner is UnityEngine.Object pool && pool == null))
            {
                return;
            }

            SetMotor(link.gameObject, true);
            spawner.Despawn(link.gameObject);
        }

        private static void SetMotor(GameObject instance, bool enabled)
        {
            if (instance.TryGetComponent<UnitMotorDriver>(out var motor))
            {
                motor.enabled = enabled;
            }
        }

        private sealed class Replica
        {
            public readonly UnitLink Link;
            public readonly Unit Unit;
            public readonly SortedList<double, Received> Moves = new SortedList<double, Received>();

            public Replica(UnitLink link, Unit unit)
            {
                Link = link;
                Unit = unit;
            }
        }

        private struct Received : Snapshot
        {
            public EnemyMove Move;

            public double remoteTime { get; set; }

            public double localTime { get; set; }
        }
    }
}
