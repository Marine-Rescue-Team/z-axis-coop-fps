using System;
using System.Collections.Generic;
using Game.Core;
using Game.Pooling;
using Game.Runtime;
using Game.Runtime.Feedback;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 던진 지점에서 정해 둔 목표까지 날아가 한 번 폭발한다. 판이 바뀌거나 끝나면 폭발 없이 반환된다.
    /// 폭발은 벽에 막힌다. 폭발 반경 안이어도 폭발 지점에서 벽(LineOfSight) 너머에 있는 대상은 피해와 넉백을 받지 않는다.
    /// 하나만 맞히는 설정(RangedHarasserSettings.SingleTarget, 트리 맨의 전구)이면 폭발 반경을 맞는 판정의 여유로만 쓴다.
    /// 반경 안에서 벽에 가리지 않고 SingleHitRule이 멈추는 것(플레이어, 상자) 가운데 떨어진 곳에 가장 가까운 하나만 맞힌다.
    /// 클라에서는 LaunchVisual로 같은 길을 날고 같은 폭발을 보이기만 한다. 피해와 넉백은 서버의 투척물만 준다(#199).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyProjectile : MonoBehaviour, IPoolable
    {
        [Tooltip("비행 거리 1m당 포물선의 꼭대기에 더할 높이(m).")]
        [SerializeField, Min(0f)] private float arcHeightPerMeter = 0.2f;

        [Tooltip("1회. 떨어진 자리에 띄우는 폭발 표시. 폭발 반경을 IFeedbackRadius로 넘긴다.")]
        [SerializeField] private GameObject blastPrefab;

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

        // 보이기만 하는 비행. 계속 날아도 되는지 묻는 함수가 있으면 보이기만 하는 것이다.
        private Func<bool> keepsFlying;
        private float visualRadius;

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
            SetPath(from, to, flightTime);

            if (flightTime == 0f)
            {
                FinishFlight();
            }
        }

        /// <summary>
        /// 피해 없이 보이기만 한다. 서버가 보낸 값으로 클라에서 부른다. keepsFlying이 false를 돌려주면(판이 끝남) 폭발 없이 돌아간다.
        /// </summary>
        public void LaunchVisual(Vector3 from, Vector3 to, float flightTime, float blastRadius, IObjectSpawner spawner,
            Func<bool> keepsFlying)
        {
            flightVersion++;
            this.spawner = spawner ?? throw new ArgumentNullException(nameof(spawner));
            this.keepsFlying = keepsFlying ?? throw new ArgumentNullException(nameof(keepsFlying));
            visualRadius = blastRadius;
            if (!IsFinite(from) || !IsFinite(to) || !keepsFlying())
            {
                ReturnToPool();
                return;
            }

            SetPath(from, to, flightTime);
            if (!(flightTime > 0f))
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
            if (attack == null && keepsFlying == null)
            {
                return;
            }

            if (keepsFlying != null ? !keepsFlying() : !IsCurrentMatch)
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
                    // 쓰러지는 방향 표시(#267)용 피해 방향은 넉백과 같다: 폭발 지점에서 바깥쪽, 바로 위에서 터졌으면 던진 방향.
                    AreaBlast.Apply(thrownAttack, distance, targets, blastHits, blastSnapshot, blastPoint.ToNumerics(),
                        throwOffset.ToNumerics());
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

        private void SetPath(Vector3 from, Vector3 to, float duration)
        {
            origin = from;
            destination = to;
            flightTime = duration;
            elapsed = 0f;
            arcHeight = Vector3.Distance(from, to) * arcHeightPerMeter;
            transform.position = from;
        }

        private void ShowBlast(float radius)
        {
            if (blastPrefab == null)
            {
                return;
            }

            foreach (var target in Instantiate(blastPrefab, destination, Quaternion.identity)
                         .GetComponentsInChildren<IFeedbackRadius>(true))
            {
                target.SetRadius(radius);
            }
        }

        private void FinishFlight()
        {
            if (keepsFlying != null)
            {
                ShowBlast(visualRadius);
                ReturnToPool();
                return;
            }

            if (IsCurrentMatch)
            {
                ShowBlast(settings.BlastRadius);
            }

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
            // 띄우는 길에 층판이나 벽이 있으면 그 앞까지만 띄운다(벽 안에서 쏜 레이는 그 벽을 못 본다).
            var sightOrigin = LineOfSight.ClearPointToward(destination, destination + Vector3.up * LineOfSight.GroundLift,
                LineOfSight.Layers);
            targets.Clear();
            if (settings.SingleTarget)
            {
                var single = NearestSingleTarget(count, sightOrigin);
                if (single != null)
                {
                    targets.Add(single);
                }

                Explode(targets);
                return;
            }

            for (var i = 0; i < count; i++)
            {
                var collider = overlaps[i];
                overlaps[i] = null;
                // 콜라이더가 여럿인 대상은 하나라도 보이면 맞는다. 벽에 가려진 대상은 피해도 넉백도 받지 않는다.
                if (UnitLink.TryGetDamageable(collider, out var target) && !targets.Contains(target)
                    && IsInSight(sightOrigin, target, collider, destination, settings.BlastRadius))
                {
                    targets.Add(target);
                }
            }

            Explode(targets);
        }

        /// <summary>
        /// 하나만 맞히는 설정의 대상. 모아 둔 콜라이더 가운데 SingleHitRule이 멈추고 벽에 가리지 않는 것에서,
        /// 콜라이더가 떨어진 곳에 가장 가까운 하나의 피해 대상이다. 없으면 null. 모아 둔 콜라이더 버퍼는 비운다.
        /// </summary>
        private IDamageable NearestSingleTarget(int count, Vector3 sightOrigin)
        {
            IDamageable nearest = null;
            var nearestDistance = float.PositiveInfinity;
            var ownerTeam = attack.Owner.Team;
            for (var i = 0; i < count; i++)
            {
                var collider = overlaps[i];
                overlaps[i] = null;
                if (!UnitLink.TryGetDamageable(collider, out var target) || !SingleHitRule.Stops(ownerTeam, target))
                {
                    continue;
                }

                var distance = (ClosestPointOn(collider, destination) - destination).sqrMagnitude;
                if (distance < nearestDistance
                    && IsInSight(sightOrigin, target, collider, destination, settings.BlastRadius))
                {
                    nearest = target;
                    nearestDistance = distance;
                }
            }

            return nearest;
        }

        // ClosestPoint를 받지 않는 콜라이더(CharacterController, 비볼록 Mesh 등)는 경계 상자에서 가장 가까운 점을 쓴다.
        private static Vector3 ClosestPointOn(Collider collider, Vector3 point)
        {
            var exact = collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider
                        || (collider is MeshCollider mesh && mesh.convex);
            return exact ? collider.ClosestPoint(point) : collider.bounds.ClosestPoint(point);
        }

        /// <summary>
        /// 폭발 지점에서 대상이 벽에 가리지 않는지. 유닛은 몸 중심(LineOfSight.BodyCenter)을 본다.
        /// 거점·상자처럼 큰 것은 그 콜라이더에서 폭발 지점에 가장 가까운 점을 표면까지 그대로 본다(대상 자신의 콜라이더는 벽이 아니다).
        /// 그래서 대상 표면에 붙은 얇은 벽도 놓치지 않는다. 가장 가까운 점이 가려지면 보조 표본점을 한 번 더 보고, 둘 중 하나라도 보이면 맞는다.
        /// 보조 표본점은 가장 가까운 점에서 콜라이더 경계 상자의 중심 쪽으로 옮기되 폭발 반경 안(폭발 지점에서 radius 이내)에 머무는 가장 먼 점이다.
        /// 거점이 벽의 개구부 안으로 들어가 있을 때 비스듬한 폭발이 문틀 모서리에만 걸려 빠지지 않게 하면서, 반경 밖의 먼 부분을 보고 맞히지는 않는다.
        /// ClosestPoint를 받지 않는 콜라이더(비볼록 Mesh 등)는 폭발 지점에서 중심 쪽으로 반경 안에 머무는 점 하나만 본다.
        /// </summary>
        private static bool IsInSight(Vector3 sightOrigin, IDamageable target, Collider collider, Vector3 blastPoint,
            float radius)
        {
            if (target is Unit unit)
            {
                return LineOfSight.IsClear(sightOrigin, LineOfSight.BodyCenter(unit), LineOfSight.Layers);
            }

            var center = collider.bounds.center;
            var exact = collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider
                        || (collider is MeshCollider mesh && mesh.convex);
            if (!exact)
            {
                return LineOfSight.IsClear(sightOrigin, PointWithinRadius(blastPoint, center, blastPoint, radius),
                    LineOfSight.Layers);
            }

            var nearest = collider.ClosestPoint(sightOrigin);
            return LineOfSight.IsClear(sightOrigin, nearest, LineOfSight.Layers)
                   || LineOfSight.IsClear(sightOrigin, PointWithinRadius(nearest, center, blastPoint, radius),
                       LineOfSight.Layers);
        }

        /// <summary>
        /// from에서 to로 가는 선분 위에서 sphereCenter로부터 radius 안에 머무는 가장 먼 점. to가 안이면 to,
        /// from이 이미 밖이면 from이다.
        /// </summary>
        private static Vector3 PointWithinRadius(Vector3 from, Vector3 to, Vector3 sphereCenter, float radius)
        {
            var radiusSquared = radius * radius;
            var offset = from - sphereCenter;
            var c = offset.sqrMagnitude - radiusSquared;
            if ((to - sphereCenter).sqrMagnitude <= radiusSquared || c > 0f)
            {
                return c > 0f ? from : to;
            }

            // |offset + t·d|² = r² 의 큰 근. c ≤ 0이라 판별식은 0 이상이다.
            var d = to - from;
            var a = d.sqrMagnitude;
            if (!(a > 0f))
            {
                return from;
            }

            var b = Vector3.Dot(offset, d);
            var t = (-b + Mathf.Sqrt(Mathf.Max(0f, b * b - a * c))) / a;
            return from + d * Mathf.Clamp01(t);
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
            keepsFlying = null;
            visualRadius = 0f;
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
