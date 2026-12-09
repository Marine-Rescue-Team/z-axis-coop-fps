using System;
using System.Collections.Generic;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 던진 지점에서 정해 둔 목표까지 날아가 한 번 폭발한다. 판이 바뀌거나 끝나면 폭발 없이 반환된다.
    /// 폭발은 벽에 막힌다. 폭발 반경 안이어도 폭발 지점에서 벽(LineOfSight) 너머에 있는 대상은 피해와 넉백을 받지 않는다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyProjectile : MonoBehaviour, IPoolable
    {
        // 폭발 시야 검사의 끝점을 폭발 쪽으로 당기는 거리, m.
        private const float SightEndSlack = 0.05f;

        [Tooltip("비행 거리 1m당 포물선의 꼭대기에 더할 높이(m).")]
        [SerializeField, Min(0f)] private float arcHeightPerMeter = 0.2f;

        private Collider[] overlaps = new Collider[16];
        private readonly List<IDamageable> targets = new List<IDamageable>(8);
        private readonly List<IDamageable> snapshot = new List<IDamageable>(8);
        private readonly List<Unit> hitUnits = new List<Unit>(4);
        private bool usingBlastBuffers;

        private Attack attack;
        private RangedHarasserSettings settings;
        private IObjectSpawner spawner;
        private EnemyContext context;
        private int matchGeneration;
        private Vector3 origin;
        private Vector3 destination;
        private float flightTime;
        private float elapsed;
        private float arcHeight;
        private uint flightVersion;

        /// <summary>
        /// 풀에서 꺼낸 뒤 부른다. 유한한 좌표만 받으며, 비행 시간이 0이면 즉시 명중을 판정한다.
        /// 판 정보(context)가 주어지면 던진 판이 진행 중일 때만 폭발한다.
        /// </summary>
        public void Launch(Attack attack, Vector3 from, Vector3 to, float flightTime, RangedHarasserSettings settings,
            IObjectSpawner spawner, EnemyContext context = null)
        {
            if (!(flightTime >= 0f) || float.IsInfinity(flightTime))
            {
                throw new ArgumentOutOfRangeException(nameof(flightTime));
            }

            if (attack == null)
            {
                throw new ArgumentNullException(nameof(attack));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (spawner == null)
            {
                throw new ArgumentNullException(nameof(spawner));
            }

            flightVersion++;
            this.spawner = spawner;
            if (!IsFinite(from) || !IsFinite(to))
            {
                ReturnToPool();
                return;
            }

            this.attack = attack;
            this.settings = settings;
            this.context = context;
            matchGeneration = context != null ? context.MatchGeneration : 0;
            origin = from;
            destination = to;
            this.flightTime = flightTime;
            elapsed = 0f;
            arcHeight = Vector3.Distance(from, to) * arcHeightPerMeter;
            transform.position = from;

            if (flightTime == 0f)
            {
                FinishFlight();
            }
        }

        public void OnSpawned()
        {
            ClearFlight();
        }

        public void OnDespawned()
        {
            ClearFlight();
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        internal void Step(float deltaTime)
        {
            if (attack == null)
            {
                return;
            }

            if (!IsCurrentMatch)
            {
                ReturnToPool();
                return;
            }

            if (!(deltaTime > 0f) || float.IsInfinity(deltaTime))
            {
                return;
            }

            elapsed += deltaTime;
            if (elapsed >= flightTime)
            {
                FinishFlight();
                return;
            }

            var progress = elapsed / flightTime;
            var position = Vector3.Lerp(origin, destination, progress);
            position.y += 4f * arcHeight * progress * (1f - progress);
            transform.position = position;
        }

        /// <summary>모아 둔 대상에 폭발을 적용하고 투척물을 반환한다.</summary>
        internal void Explode(IReadOnlyList<IDamageable> targets)
        {
            if (attack == null)
            {
                return;
            }

            if (!IsCurrentMatch)
            {
                ReturnToPool();
                return;
            }

            var version = flightVersion;
            var thrownAttack = attack;
            var blastSettings = settings;
            var blastPoint = destination;
            var throwOffset = blastPoint - origin;
            throwOffset.y = 0f;
            // 두뇌의 사거리 판정과 같이 좌표를 빼기 전부터 double로 계산한다.
            var x = (double)blastPoint.x - origin.x;
            var z = (double)blastPoint.z - origin.z;
            var distance = (float)Math.Sqrt(x * x + z * z);
            attack = null;
            transform.position = blastPoint;

            // 피해를 듣는 쪽이 같은 인스턴스로 즉시 다시 폭발시켜도 이 폭발의 목록은 건드리지 않는다.
            var useCachedBuffers = !usingBlastBuffers;
            var blastSnapshot = useCachedBuffers ? snapshot : new List<IDamageable>(8);
            var blastHits = useCachedBuffers ? hitUnits : new List<Unit>(4);
            usingBlastBuffers = true;
            try
            {
                try
                {
                    AreaBlast.Apply(thrownAttack, distance, targets, blastHits, blastSnapshot);
                }
                finally
                {
                    // 피해 알림이 예외를 던져도 유효한 비행에서 정상 명중한 유닛은 밀어낸다.
                    if (version == flightVersion && IsCurrentMatch)
                    {
                        var throwDirection = throwOffset.normalized;
                        foreach (var unit in blastHits)
                        {
                            var direction = EnemyNavigator.HorizontalDirection(blastPoint, unit.Position.ToUnity());
                            var pushDirection = direction == Vector3.zero ? throwDirection : direction;
                            Knockback.Apply(unit, pushDirection * blastSettings.KnockbackDistance,
                                blastSettings.KnockbackDuration);
                        }
                    }
                }
            }
            finally
            {
                blastHits.Clear();
                if (useCachedBuffers)
                {
                    usingBlastBuffers = false;
                }

                if (version == flightVersion)
                {
                    ReturnToPool();
                }
            }
        }

        private bool IsCurrentMatch => ReferenceEquals(context, null)
            || (context != null && context.MatchGeneration == matchGeneration && context.IsMatchInProgress);

        private void FinishFlight()
        {
            var count = Physics.OverlapSphereNonAlloc(destination, settings.BlastRadius, overlaps,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            // 버퍼가 꽉 차면 빠진 콜라이더가 있을 수 있어 넓힌 뒤 다시 모은다.
            while (count == overlaps.Length)
            {
                Array.Resize(ref overlaps, overlaps.Length * 2);
                count = Physics.OverlapSphereNonAlloc(destination, settings.BlastRadius, overlaps,
                    Physics.AllLayers, QueryTriggerInteraction.Ignore);
            }

            // 폭발 지점은 바닥 위라 그대로 쏘면 바닥 면에 막힐 수 있어 조금 띄운 곳에서 본다.
            var sightOrigin = destination + Vector3.up * LineOfSight.GroundLift;
            targets.Clear();
            for (var i = 0; i < count; i++)
            {
                var collider = overlaps[i];
                overlaps[i] = null;
                // 콜라이더가 여럿인 대상은 하나라도 보이면 맞는다. 벽에 가려진 대상은 피해도 넉백도 받지 않는다.
                if (UnitLink.TryGetDamageable(collider, out var target) && !targets.Contains(target)
                    && IsInSight(sightOrigin, target, collider))
                {
                    targets.Add(target);
                }
            }

            Explode(targets);
        }

        /// <summary>
        /// 폭발 지점에서 대상이 벽에 가리지 않는지. 유닛은 몸 중심을, 거점·상자처럼 큰 것은 그 콜라이더에서 폭발 지점에 가장 가까운 점을 본다.
        /// 끝점은 대상 표면이나 바닥에 닿아 있을 수 있어(몸 중심이 없는 유닛은 발) 폭발 쪽으로 조금 당겨, 맞닿은 벽·바닥 면에 걸리지 않게 한다.
        /// </summary>
        private static bool IsInSight(Vector3 sightOrigin, IDamageable target, Collider collider)
        {
            var end = target is Unit unit ? LineOfSight.BodyCenter(unit) : ClosestPoint(collider, sightOrigin);
            end = Vector3.MoveTowards(end, sightOrigin, SightEndSlack);
            return LineOfSight.IsClear(sightOrigin, end, Physics.AllLayers);
        }

        // ClosestPoint는 Box·Sphere·Capsule·볼록 Mesh만 받으므로 그 밖의 콜라이더는 경계 상자에서 고른다.
        private static Vector3 ClosestPoint(Collider collider, Vector3 point)
        {
            return collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider
                || (collider is MeshCollider mesh && mesh.convex)
                ? collider.ClosestPoint(point)
                : collider.bounds.ClosestPoint(point);
        }

        private void ReturnToPool()
        {
            var projectileSpawner = spawner;
            ClearFlight();
            projectileSpawner.Despawn(gameObject);
        }

        private void ClearFlight()
        {
            flightVersion++;
            attack = null;
            settings = null;
            spawner = null;
            context = null;
            matchGeneration = 0;
            origin = default;
            destination = default;
            flightTime = 0f;
            elapsed = 0f;
            arcHeight = 0f;
            targets.Clear();
        }

        private static bool IsFinite(Vector3 position) => IsFinite(position.x) && IsFinite(position.y)
            && IsFinite(position.z);

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
