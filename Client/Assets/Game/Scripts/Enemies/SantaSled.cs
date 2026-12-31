using System;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 가짜 산타의 썰매 소환(#356). 시작할 때 방향을 정해 바닥에 경로를 알리고, 잠시 뒤 그 길로 썰매가 달린다(SledPath).
    /// 처음 부딪힌 플레이어가 피해를 받고 끌려간다. 끌려가는 동안은 기절과 같아 움직이거나 쏘지 못한다.
    /// 벽, 상자, 얼음 기둥, 거점에 닿으면 사라지고, 썰매 곁까지 끌려온 플레이어는 추가 피해를 받고 기절한다. 닿은 상자는 부서지고 거점은 피해를 받지 않는다.
    /// 끝까지 갔거나 바닥이 끊긴 자리에서는 추가 피해 없이 놓는다. 다른 적은 지나간다.
    /// 끌기는 넉백과 같은 길(Knockback)로 조금씩 나눠 보낸다. 그래야 상자에 막혀 일찍 끝나도 더 밀려가지 않는다.
    /// 서버에서만 돈다. 보이는 것은 EnemyAttackFeedback으로 알리고 SantaSledView가 그린다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink))]
    public sealed class SantaSled : MonoBehaviour, IPoolable
    {
        // 플레이어에게 닿는 판정의 반지름, m. 바닥에 알리는 너비와 같다.
        internal const float CatchRadius = 0.8f;

        // 끌기를 나눠 보내는 간격, 초.
        private const float DragInterval = 0.1f;

        // 부딪힌 썰매에서 이 안에 있어야 추가 피해를 받는다(몸 가운데 사이), m. 붙잡힌 플레이어는 썰매보다 1.2m쯤 앞에 있다.
        internal const float CrashReach = 2.5f;

        // 다른 PC가 옮기는 플레이어는 서버에서 늦게 따라온다. 부딪힌 뒤 곁에 올 때까지 이만큼 기다린다, 초.
        internal const float CrashGrace = 0.5f;

        private static RaycastHit[] hits = new RaycastHit[32];

        private enum Phase
        {
            None,
            Warn,
            Run,

            // 부딪혀 사라졌고, 끌려오던 플레이어가 곁에 오는지 기다린다.
            Crash,
        }

        private readonly SledPath path = new SledPath();
        private EnemyContext context;
        private int matchGeneration;
        private SantaSledSettings settings;
        private Unit owner;
        private Phase phase;
        private float remaining;
        private float travelled;
        private Unit caught;
        private float dragged;

        /// <summary>경로를 알리거나, 달리거나, 부딪힌 결과를 기다리는 중인지.</summary>
        public bool IsBusy => phase != Phase.None;

        private bool IsSameMatch => context != null && context.IsMatchInProgress && context.MatchGeneration == matchGeneration;

        public void Initialize(EnemyContext enemyContext, SantaSledSettings sledSettings)
        {
            context = enemyContext;
            settings = sledSettings;
            owner = GetComponent<UnitLink>().Unit;
            Clear();
        }

        /// <summary>이 플레이어 쪽으로 쓸 수 있는지. 살아 있고, 거리 안이고, 벽에 가리지 않아야 한다. 상자 뒤는 막지 않는다.</summary>
        public bool CanReach(Unit unit)
        {
            if (settings == null || !IsAlive(unit))
            {
                return false;
            }

            var away = unit.Position.ToUnity() - transform.position;
            away.y = 0f;
            return away.sqrMagnitude <= settings.Distance * settings.Distance && away.sqrMagnitude > 1e-4f
                   && LineOfSight.IsClear(transform.position + Vector3.up * SledPath.BodyHeight, LineOfSight.BodyCenter(unit),
                       LineOfSight.Layers);
        }

        /// <summary>지금 이 플레이어가 있는 쪽으로 경로를 알리기 시작한다. 이미 쓰는 중이면 아무 일도 하지 않는다.</summary>
        public void Begin(Unit unit)
        {
            if (IsBusy || settings == null || !IsAlive(unit))
            {
                return;
            }

            path.Build(transform.position, unit.Position.ToUnity() - transform.position, settings.Distance);
            phase = Phase.Warn;
            remaining = settings.WarningTime;
            travelled = 0f;
            matchGeneration = context.MatchGeneration;
            Report(EnemyAttackKind.SledWarn, path.Points[0] + path.Direction * settings.Distance, settings.WarningTime);
        }

        public void OnSpawned()
        {
        }

        public void OnDespawned()
        {
            Clear();
            context = null;
            settings = null;
            owner = null;
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        internal void Step(float deltaTime)
        {
            if (phase == Phase.None || !(deltaTime > 0f))
            {
                return;
            }

            if (phase == Phase.Crash)
            {
                // 이미 부딪혔으므로 기다리는 동안 보스가 쓰러져도 결과는 준다. 끝난 것은 부딪힐 때 알렸다.
                if (IsSameMatch)
                {
                    WaitCrash(deltaTime);
                }
                else
                {
                    Clear();
                }

                return;
            }

            if (!IsSameMatch || !IsAlive(owner))
            {
                Finish();
                return;
            }

            if (phase == Phase.Warn)
            {
                // 알리는 동안 기절하거나 붙잡히면 썰매가 나오지 않는다. 이미 달리는 썰매는 그대로 간다.
                if (owner.IsStunned || owner.IsHeld)
                {
                    Finish();
                    return;
                }

                remaining -= deltaTime;
                if (remaining > 0f)
                {
                    return;
                }

                phase = Phase.Run;
                Report(EnemyAttackKind.SledRun, path.Points[0] + path.Direction * settings.Distance,
                    settings.Distance / settings.Speed);
                deltaTime = -remaining;
            }

            Run(settings.Speed * deltaTime);
        }

        // 한 번에 많이 가면 굽은 바닥을 가로지르므로 짧게 나눠 간다.
        private void Run(float distance)
        {
            const float stride = 0.5f;
            while (phase == Phase.Run && distance > 0f)
            {
                var step = Mathf.Min(stride, distance, path.Length - travelled);
                distance -= stride;
                if (step > 0f && !Advance(step))
                {
                    return;
                }

                if (travelled >= path.Length - 1e-3f)
                {
                    End(path.EndsAtWall, null);
                }
            }
        }

        // 앞으로 step만큼 간다. 무언가에 막혀 끝났으면 false.
        private bool Advance(float step)
        {
            var from = path.PointAt(travelled) + Vector3.up * SledPath.BodyHeight;
            var move = path.PointAt(travelled + step) + Vector3.up * SledPath.BodyHeight - from;
            var length = move.magnitude;
            var direction = length > 1e-5f ? move / length : path.Direction;
            var blocked = FindBlock(from, direction, length, out var blockDistance, out var crate);
            if (caught == null && FindPlayer(from, direction, blocked ? blockDistance : length, out var player))
            {
                var current = phase;
                Catch(player);

                // 피해를 주는 동안 판이 다시 시작됐거나 이 보스가 사라졌을 수 있다.
                if (phase != current || settings == null)
                {
                    return false;
                }
            }

            if (blocked)
            {
                travelled += step * Mathf.Clamp01(length > 0f ? blockDistance / length : 0f);
                End(true, crate);
                return false;
            }

            travelled += step;
            Drag();
            return true;
        }

        private void Catch(Unit player)
        {
            caught = player;
            dragged = travelled;
            player.TakeDamage(new DamageInfo(settings.Damage, DamageKind.Skill, owner, path.Direction.ToNumerics()));
            if (settings != null && IsAlive(player))
            {
                player.Stun(Mathf.Max(DragInterval, (path.Length - travelled) / settings.Speed));
                Drag();
            }
        }

        // 다음 DragInterval 동안 썰매가 갈 만큼 민다. 상자나 거점에 막힐 자리를 넘겨 밀지 않는다.
        private void Drag()
        {
            if (!IsAlive(caught) || travelled < dragged - 1e-3f)
            {
                return;
            }

            var length = Mathf.Min(settings.Speed * DragInterval, path.Length - dragged);
            var from = path.PointAt(dragged) + Vector3.up * SledPath.BodyHeight;
            var ahead = path.PointAt(dragged + length) + Vector3.up * SledPath.BodyHeight - from;
            if (length > 0.01f && FindBlock(from, ahead.normalized, ahead.magnitude, out var blockDistance, out _))
            {
                length = Mathf.Min(length, blockDistance);
            }

            if (length > 0.01f)
            {
                dragged += length;
                Knockback.Apply(caught, path.Direction * length, length / settings.Speed);
            }
        }

        private void End(bool crashed, Destructible crate)
        {
            var player = caught;
            Finish();
            crate?.Break();

            // 알리거나 상자를 부수는 동안 판이 끝나거나 이 보스가 사라졌을 수 있다.
            if (!crashed || phase != Phase.None || settings == null || !IsSameMatch || !IsAlive(player))
            {
                return;
            }

            caught = player;
            phase = Phase.Crash;
            remaining = UnitLink.TryFind(player, out var link) && link.TryGetComponent<UnitMotorDriver>(out var motor)
                                                              && motor.MovedRemotely
                ? CrashGrace
                : 0f;
            WaitCrash(0f);
            if (phase == Phase.Crash)
            {
                // 기다리는 동안 스스로 걸어 들어오거나 벗어나지 못하게 한다.
                player.Stun(remaining);
            }
        }

        // 끌려가다 뒤에 걸려 남은 플레이어는 썰매가 부딪혀도 맞지 않는다. 그래서 실제로 곁에 왔을 때만 추가 피해와 기절을 준다.
        private void WaitCrash(float deltaTime)
        {
            remaining -= deltaTime;
            var player = caught;
            var point = path.PointAt(travelled) + Vector3.up * SledPath.BodyHeight;
            if (remaining >= 0f && IsAlive(player) && (LineOfSight.BodyCenter(player) - point).sqrMagnitude <= CrashReach * CrashReach)
            {
                var stun = settings.CrashStun;
                var damage = new DamageInfo(settings.CrashDamage, DamageKind.Skill, owner, path.Direction.ToNumerics());

                // 피해를 주면 판이 끝나는 등 이 보스가 바뀔 수 있으므로 먼저 비운다.
                Clear();
                player.TakeDamage(damage);
                if (IsAlive(player))
                {
                    player.Stun(stun);
                }

                return;
            }

            if (remaining <= 0f || !IsAlive(player))
            {
                Clear();
            }
        }

        // 피해를 주면 판이 끝나는 등 이 보스가 바뀔 수 있으므로 피해보다 먼저 부른다.
        private void Finish()
        {
            var point = path.PointAt(travelled);
            Clear();
            Report(EnemyAttackKind.SledEnd, point, 0f);
        }

        private void Clear()
        {
            phase = Phase.None;
            caught = null;
        }

        // 거점과 부서지지 않은 상자 가운데 가장 가까운 것. 벽은 길(SledPath)이 이미 봤다.
        private bool FindBlock(Vector3 from, Vector3 direction, float distance, out float blockDistance, out Destructible crate)
        {
            blockDistance = float.PositiveInfinity;
            crate = null;
            var count = Cast(from, SledPath.BodyRadius, direction, distance);
            for (var index = 0; index < count; index++)
            {
                var hit = hits[index];
                if (hit.distance >= blockDistance || !UnitLink.TryGetDamageable(hit.collider, out var damageable)
                    || damageable is Unit)
                {
                    continue;
                }

                var found = damageable as Destructible;
                if (found == null || !found.IsBroken)
                {
                    blockDistance = hit.distance;
                    crate = found;
                }
            }

            Array.Clear(hits, 0, count);
            return !float.IsPositiveInfinity(blockDistance);
        }

        private bool FindPlayer(Vector3 from, Vector3 direction, float distance, out Unit player)
        {
            var nearest = float.PositiveInfinity;
            player = null;
            var count = Cast(from, CatchRadius, direction, distance);
            for (var index = 0; index < count; index++)
            {
                var hit = hits[index];

                // 판정이 굵어 벽이나 상자 너머에 닿을 수 있으므로 가리지 않는지 한 번 더 본다.
                if (hit.distance < nearest && UnitLink.TryGetDamageable(hit.collider, out var damageable)
                    && damageable is Unit unit && unit.Team != owner.Team && IsAlive(unit)
                    && LineOfSight.IsClear(from + direction * hit.distance, LineOfSight.BodyCenter(unit), LineOfSight.Layers)
                    && !LineOfSight.IsCovered(from + direction * hit.distance, LineOfSight.BodyCenter(unit)))
                {
                    nearest = hit.distance;
                    player = unit;
                }
            }

            Array.Clear(hits, 0, count);
            return player != null;
        }

        private static int Cast(Vector3 from, float radius, Vector3 direction, float distance)
        {
            while (true)
            {
                var count = Physics.SphereCastNonAlloc(from, radius, direction, hits, distance, Physics.AllLayers,
                    QueryTriggerInteraction.Ignore);
                if (count < hits.Length)
                {
                    return count;
                }

                Array.Resize(ref hits, hits.Length * 2);
            }
        }

        private void Report(EnemyAttackKind kind, Vector3 to, float time)
        {
            if (TryGetComponent<EnemyAttackFeedback>(out var feedback))
            {
                feedback.Report(new EnemyAttackView { Kind = kind, From = path.Points[0], To = to, FlightTime = time });
            }
        }

        private static bool IsAlive(Unit unit)
        {
            return unit != null && !unit.IsRemoved && unit.State == UnitLifeState.Alive;
        }
    }
}
