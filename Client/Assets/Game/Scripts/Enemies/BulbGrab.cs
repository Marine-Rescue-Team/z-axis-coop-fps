using System;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 트리 맨의 전구 장식 그랩(#355). 겨누는 동안 대상을 따라가며 선으로 알리고, 던지는 순간의 자리로 곧게 날린다.
    /// 처음 닿은 플레이어가 피해를 받고 보스 앞까지 끌려온다(겨눈 사람이 아니어도 된다). 벽, 거점, 상자에 막히고, 상자는 피해를 받는다.
    /// 다른 적은 지나간다. 끌기는 넉백과 같은 길(Knockback)이라, 자기 캐릭터를 옮기는 PC가 옮기고 서버는 그만큼만 더 허락한다.
    /// 서버에서만 돈다. 보이는 것은 EnemyAttackFeedback으로 알리고 BulbGrabView가 그린다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink))]
    public sealed class BulbGrab : MonoBehaviour, IPoolable
    {
        // 전구를 던지는 손 높이, m.
        internal const float HandHeight = 2.2f;

        // 플레이어에게 닿는 판정의 반지름, m. 벽과 상자는 가운데 선으로만 본다. 그래야 모서리를 스쳐도 막히지 않는다.
        internal const float CatchRadius = 0.4f;

        // 겨누는 선을 다시 보내는 간격, 초.
        private const float AimReportInterval = 0.1f;

        private static RaycastHit[] hits = new RaycastHit[32];

        private enum Phase
        {
            None,
            Aim,
            Fly,
        }

        private EnemyContext context;
        private int matchGeneration;
        private BulbGrabSettings settings;
        private Unit owner;
        private Unit target;
        private Phase phase;
        private float elapsed;
        private float untilReport;
        private Vector3 aimPoint;
        private Vector3 position;
        private Vector3 direction;
        private float travelled;

        /// <summary>겨누거나 날아가는 중인지.</summary>
        public bool IsBusy => phase != Phase.None;

        private Vector3 Hand => transform.position + Vector3.up * HandHeight;

        public void Initialize(EnemyContext enemyContext, BulbGrabSettings grabSettings)
        {
            context = enemyContext;
            settings = grabSettings;
            owner = GetComponent<UnitLink>().Unit;
            phase = Phase.None;
        }

        /// <summary>이 플레이어에게 쓸 수 있는지. 살아 있고, 사거리 안이고, 벽에 가리지 않아야 한다. 상자 뒤는 막지 않는다.</summary>
        public bool CanReach(Unit unit)
        {
            if (settings == null || !IsAlive(unit))
            {
                return false;
            }

            var center = LineOfSight.BodyCenter(unit);
            return (center - Hand).sqrMagnitude <= settings.Range * settings.Range
                   && LineOfSight.IsClear(Hand, center, LineOfSight.Layers);
        }

        /// <summary>겨누기 시작한다. 이미 쓰는 중이면 아무 일도 하지 않는다.</summary>
        public void Begin(Unit unit)
        {
            if (IsBusy || settings == null || !IsAlive(unit))
            {
                return;
            }

            target = unit;
            phase = Phase.Aim;
            elapsed = 0f;
            untilReport = 0f;
            matchGeneration = context.MatchGeneration;
            aimPoint = LineOfSight.BodyCenter(unit);
        }

        public void OnSpawned()
        {
        }

        public void OnDespawned()
        {
            phase = Phase.None;
            context = null;
            settings = null;
            owner = null;
            target = null;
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

            if (context == null || !context.IsMatchInProgress || context.MatchGeneration != matchGeneration || !IsAlive(owner))
            {
                Finish(phase == Phase.Fly ? position : Hand, 0f);
                return;
            }

            if (phase == Phase.Aim)
            {
                // 겨누다가 기절하거나 붙잡히면 던지지 못한다. 이미 던진 전구는 그대로 날아간다.
                if (owner.IsStunned || owner.IsHeld)
                {
                    Finish(Hand, 0f);
                    return;
                }

                Aim(deltaTime);
            }
            else
            {
                Fly(settings.Speed * deltaTime);
            }
        }

        private void Aim(float deltaTime)
        {
            if (IsAlive(target))
            {
                aimPoint = LineOfSight.BodyCenter(target);
            }

            elapsed += deltaTime;
            if (elapsed < settings.AimTime)
            {
                untilReport -= deltaTime;
                if (untilReport <= 0f)
                {
                    untilReport = AimReportInterval;
                    Report(EnemyAttackKind.GrabAim, Hand, aimPoint, 0f);
                }

                return;
            }

            position = Hand;
            var path = aimPoint - position;
            direction = path.sqrMagnitude > 1e-6f ? path.normalized : transform.forward;
            travelled = 0f;
            phase = Phase.Fly;
            Report(EnemyAttackKind.GrabThrow, position, position + direction * settings.Range, settings.Range / settings.Speed);
        }

        private void Fly(float distance)
        {
            distance = Mathf.Min(distance, settings.Range - travelled);
            var blocked = FindBlock(distance, out var blockDistance, out var crate);
            var caught = FindPlayer(blocked ? blockDistance : distance, out var playerDistance);
            if (caught != null)
            {
                Catch(caught, position + direction * playerDistance);
                return;
            }

            if (blocked)
            {
                var point = position + direction * blockDistance;
                Finish(point, 0f);
                crate?.TakeDamage(Damage());
                return;
            }

            position += direction * distance;
            travelled += distance;
            if (travelled >= settings.Range - 1e-3f)
            {
                Finish(position, 0f);
            }
        }

        private void Catch(Unit unit, Vector3 point)
        {
            var toPlayer = unit.Position.ToUnity() - transform.position;
            toPlayer.y = 0f;
            var pull = Mathf.Max(0f, toPlayer.magnitude - settings.PullStopDistance);
            var duration = pull / settings.Speed;
            var displacement = -toPlayer.normalized * pull;
            Finish(point, duration);
            unit.TakeDamage(Damage());
            if (pull > 0f && IsAlive(unit))
            {
                Knockback.Apply(unit, displacement, duration);
            }
        }

        private DamageInfo Damage()
        {
            return new DamageInfo(settings.Damage, DamageKind.Skill, owner, direction.ToNumerics());
        }

        // 피해를 주면 판이 끝나는 등 이 보스가 바뀔 수 있으므로 피해보다 먼저 부른다. settings와 owner는 남긴다.
        private void Finish(Vector3 point, float pullTime)
        {
            phase = Phase.None;
            target = null;
            Report(EnemyAttackKind.GrabEnd, Hand, point, pullTime);
        }

        // 벽, 거점, 부서지지 않은 상자 가운데 가장 가까운 것.
        private bool FindBlock(float distance, out float blockDistance, out Destructible crate)
        {
            blockDistance = float.PositiveInfinity;
            crate = null;
            var count = Cast(distance, 0f);
            for (var index = 0; index < count; index++)
            {
                var hit = hits[index];
                Destructible found = null;
                if (UnitLink.TryGetDamageable(hit.collider, out var damageable))
                {
                    found = damageable as Destructible;
                    if (damageable is Unit || (found != null && found.IsBroken))
                    {
                        continue;
                    }
                }
                else if (!LineOfSight.IsWall(hit.collider))
                {
                    continue;
                }

                if (hit.distance < blockDistance)
                {
                    blockDistance = hit.distance;
                    crate = found;
                }
            }

            Array.Clear(hits, 0, count);
            return !float.IsPositiveInfinity(blockDistance);
        }

        private Unit FindPlayer(float distance, out float playerDistance)
        {
            playerDistance = float.PositiveInfinity;
            Unit player = null;
            var count = Cast(distance, CatchRadius);
            for (var index = 0; index < count; index++)
            {
                var hit = hits[index];

                // 판정이 굵어 벽이나 상자 너머에 닿을 수 있으므로 가리지 않는지 한 번 더 본다.
                if (hit.distance < playerDistance && UnitLink.TryGetDamageable(hit.collider, out var damageable)
                    && damageable is Unit unit && unit.Team != owner.Team && IsAlive(unit)
                    && LineOfSight.IsClear(position + direction * hit.distance, LineOfSight.BodyCenter(unit), LineOfSight.Layers)
                    && !LineOfSight.IsCovered(position + direction * hit.distance, LineOfSight.BodyCenter(unit)))
                {
                    playerDistance = hit.distance;
                    player = unit;
                }
            }

            Array.Clear(hits, 0, count);
            return player;
        }

        private int Cast(float distance, float radius)
        {
            while (true)
            {
                var count = radius > 0f
                    ? Physics.SphereCastNonAlloc(position, radius, direction, hits, distance, Physics.AllLayers,
                        QueryTriggerInteraction.Ignore)
                    : Physics.RaycastNonAlloc(position, direction, hits, distance, Physics.AllLayers,
                        QueryTriggerInteraction.Ignore);
                if (count < hits.Length)
                {
                    return count;
                }

                Array.Resize(ref hits, hits.Length * 2);
            }
        }

        private void Report(EnemyAttackKind kind, Vector3 from, Vector3 to, float time)
        {
            if (TryGetComponent<EnemyAttackFeedback>(out var feedback))
            {
                feedback.Report(new EnemyAttackView { Kind = kind, From = from, To = to, FlightTime = time });
            }
        }

        private static bool IsAlive(Unit unit)
        {
            return unit != null && !unit.IsRemoved && unit.State == UnitLifeState.Alive;
        }
    }
}
