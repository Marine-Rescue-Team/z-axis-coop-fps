using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace Game.Enemies.Tests
{
    public class EnemyNavigatorTests
    {
        // 열려 있는 씬에 NavMesh가 있어도 닿지 않을 만큼 먼 곳.
        private static readonly Vector3 FarAway = new Vector3(100000f, 0f, 100000f);

        private readonly List<GameObject> created = new List<GameObject>();
        private NavMeshData navMeshData;
        private NavMeshDataInstance navMesh;

        [TearDown]
        public void TearDown()
        {
            if (navMesh.valid)
            {
                NavMesh.RemoveNavMeshData(navMesh);
            }

            navMesh = default;
            if (navMeshData != null)
            {
                Object.DestroyImmediate(navMeshData);
                navMeshData = null;
            }

            foreach (var gameObject in created)
            {
                if (gameObject != null)
                {
                    Object.DestroyImmediate(gameObject);
                }
            }

            created.Clear();
        }

        // ---- 다음 모퉁이 고르기 ----

        [Test]
        public void TryPickNextCorner_SkipsStartCorner()
        {
            var corners = new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 5f), new Vector3(5f, 0f, 5f) };
            var next = 1;

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 3, Vector3.zero, 0.3f, ref next, out var corner),
                Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(0f, 0f, 5f)));
            Assert.That(next, Is.EqualTo(1));
        }

        [Test]
        public void TryPickNextCorner_SkipsCornersWithinReach()
        {
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 0.2f), new Vector3(4f, 0f, 0.2f) };
            var next = 1;

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 3, Vector3.zero, 0.3f, ref next, out var corner),
                Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(4f, 0f, 0.2f)));
            Assert.That(next, Is.EqualTo(2));
        }

        [Test]
        public void TryPickNextCorner_IgnoresHeightWhenMeasuringReach()
        {
            // 모퉁이는 NavMesh 표면, 위치는 몸 중심이라 높이가 다르다. 수평으로 가까우면 지난 것이다.
            var position = new Vector3(0f, 1f, 5f);
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 5.1f), new Vector3(3f, 0f, 5f) };
            var next = 1;

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 3, position, 0.3f, ref next, out var corner),
                Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(3f, 0f, 5f)));
        }

        [Test]
        public void TryPickNextCorner_AllCornersReached_ReturnsFalse()
        {
            var corners = new[] { Vector3.zero, new Vector3(0.1f, 0f, 0f) };
            var next = 1;

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 2, Vector3.zero, 0.3f, ref next, out _), Is.False);
            Assert.That(next, Is.EqualTo(2));
        }

        [Test]
        public void TryPickNextCorner_UsesOnlyCountCorners()
        {
            // 버퍼 뒤쪽에 남은 이전 길의 모퉁이는 보지 않는다.
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 0.1f), new Vector3(9f, 0f, 9f) };
            var next = 1;

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 2, Vector3.zero, 0.3f, ref next, out _), Is.False);
        }

        [Test]
        public void TryPickNextCorner_CountLargerThanBuffer_DoesNotThrow()
        {
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 2f) };
            var next = 1;

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 10, Vector3.zero, 0.3f, ref next, out var corner),
                Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(0f, 0f, 2f)));
        }

        [Test]
        public void TryPickNextCorner_EmptyOrNull_ReturnsFalse()
        {
            var next = 1;

            Assert.That(EnemyNavigator.TryPickNextCorner(new Vector3[0], 0, Vector3.zero, 0.3f, ref next, out _),
                Is.False);
            Assert.That(EnemyNavigator.TryPickNextCorner(null, 3, Vector3.zero, 0.3f, ref next, out _), Is.False);
        }

        [Test]
        public void TryPickNextCorner_StartsFromGivenIndex()
        {
            // 1번 모퉁이는 멀지만 이미 지난 것으로 기록돼 있으면 다시 고르지 않는다.
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 5f), new Vector3(5f, 0f, 5f) };
            var next = 2;

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 3, Vector3.zero, 0.3f, ref next, out var corner),
                Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(5f, 0f, 5f)));
            Assert.That(next, Is.EqualTo(2));
        }

        [Test]
        public void TryPickNextCorner_MovingAlongPath_IndexNeverGoesBack()
        {
            // ㄱ자 길. 1번 모퉁이에 닿은 뒤 지나쳐서(반경 밖으로) 2번 쪽으로 가도 1번으로 되돌아가지 않는다.
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 5f), new Vector3(5f, 0f, 5f), new Vector3(5f, 0f, 10f) };
            var positions = new[]
            {
                new Vector3(0f, 0f, 1f),   // 1번으로 가는 중
                new Vector3(0f, 0f, 4.9f), // 1번에 닿음
                new Vector3(0.5f, 0f, 5.5f), // 1번을 지나쳐 반경 밖
                new Vector3(4.9f, 0f, 5f), // 2번에 닿음
                new Vector3(5.5f, 0f, 6f), // 2번을 지나쳐 반경 밖
                new Vector3(5f, 0f, 9f),   // 3번으로 가는 중
            };
            var expected = new[] { corners[1], corners[2], corners[2], corners[3], corners[3], corners[3] };
            var next = 1;
            var previous = next;

            for (var i = 0; i < positions.Length; i++)
            {
                Assert.That(EnemyNavigator.TryPickNextCorner(corners, corners.Length, positions[i], 0.3f, ref next,
                    out var corner), Is.True);
                Assert.That(corner, Is.EqualTo(expected[i]), $"{i}번째 위치");
                Assert.That(next, Is.GreaterThanOrEqualTo(previous), $"{i}번째 위치");
                previous = next;
            }
        }

        [Test]
        public void TryPickNextCorner_OvershotCorner_SkipsToNext()
        {
            // ㄱ자 길. 옆으로 비켜 가다 1번 모퉁이의 도달 반경을 밟지 못하고 지나쳤다(들어오는 +Z, 나가는 +X 모두 앞쪽).
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 5f), new Vector3(5f, 0f, 5f) };
            var next = 1;

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 3, new Vector3(0.4f, 0f, 5.5f), 0.3f, ref next,
                out var corner), Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(5f, 0f, 5f)));
            Assert.That(next, Is.EqualTo(2));
        }

        [TestCase(0.8f, 5f)]
        [TestCase(0.8f, 4.9999f)]
        [TestCase(2f, 4.8f)]
        public void TryPickNextCorner_AlreadyOnOutgoingSegment_SkipsToNext(float x, float z)
        {
            // ㄱ자 길. 비켜 가다 1번 모퉁이를 돌아 이미 나가는 선분(z = 5) 위로 나아갔다. 들어오는 +Z로는 앞쪽이
            // 아니지만(내적이 0이거나 아주 작은 음수) 지난 모퉁이로 되돌아가지 않는다.
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 5f), new Vector3(5f, 0f, 5f) };
            var next = 1;

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 3, new Vector3(x, 0f, z), 0.3f, ref next,
                out var corner), Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(5f, 0f, 5f)));
            Assert.That(next, Is.EqualTo(2));
        }

        [Test]
        public void TryPickNextCorner_NearOutgoingLineButBeforeCorner_IsNotSkipped()
        {
            // ㄱ자 길에서 나가는 방향으로는 앞쪽이지만 모퉁이보다 0.5 앞(모퉁이 전)이고 나가는 직선에서도 0.5 떨어졌다.
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 5f), new Vector3(5f, 0f, 5f) };
            var next = 1;

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 3, new Vector3(0.8f, 0f, 4.5f), 0.3f, ref next,
                out var corner), Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(0f, 0f, 5f)));
            Assert.That(next, Is.EqualTo(1));

            // 되돌아 꺾는 길. 들어오는 선분 위(모퉁이 3m 전)는 나가는 직선에 가깝고 나가는 방향으로도 앞쪽이지만
            // 모퉁이를 건너뛰어 벽을 가로지르지 않는다.
            var hairpin = new[] { Vector3.zero, new Vector3(0f, 0f, 5f), new Vector3(0.6f, 0f, 0f) };
            next = 1;

            Assert.That(EnemyNavigator.TryPickNextCorner(hairpin, 3, new Vector3(0.3f, 0f, 2f), 0.3f, ref next,
                out corner), Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(0f, 0f, 5f)));
            Assert.That(next, Is.EqualTo(1));
        }

        [Test]
        public void TryPickNextCorner_NotYetReachedCorner_IsNotSkipped()
        {
            // 나가는 방향(+X)으로는 앞쪽이지만 아직 모퉁이에 닿기 전(들어오는 +Z로는 뒤쪽)이면 그 모퉁이로 간다.
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 5f), new Vector3(5f, 0f, 5f) };
            var next = 1;

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 3, new Vector3(0.4f, 0f, 4f), 0.3f, ref next,
                out var corner), Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(0f, 0f, 5f)));
            Assert.That(next, Is.EqualTo(1));

            // 들어오는 방향으로는 지나쳤어도 나가는 방향으로 뒤쪽(바깥으로 밀려남)이면 그 모퉁이로 돌아간다.
            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 3, new Vector3(-0.6f, 0f, 5.4f), 0.3f, ref next,
                out corner), Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(0f, 0f, 5f)));
            Assert.That(next, Is.EqualTo(1));
        }

        [Test]
        public void TryPickNextCorner_LastCornerOvershot_StillTargeted()
        {
            // 마지막 모퉁이(목적지)는 지나쳤어도 건너뛰지 않는다.
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 5f) };
            var next = 1;

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 2, new Vector3(0.4f, 0f, 5.5f), 0.3f, ref next,
                out var corner), Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(0f, 0f, 5f)));
            Assert.That(next, Is.EqualTo(1));
        }

        // ---- 방향 ----

        [Test]
        public void HorizontalDirection_IsFlatUnitVector()
        {
            var direction = EnemyNavigator.HorizontalDirection(new Vector3(0f, 5f, 0f), new Vector3(3f, 0f, 4f));

            Assert.That(direction.y, Is.Zero);
            Assert.That(direction.x, Is.EqualTo(0.6f).Within(1e-5f));
            Assert.That(direction.z, Is.EqualTo(0.8f).Within(1e-5f));
        }

        [Test]
        public void HorizontalDirection_SamePointHorizontally_IsZero()
        {
            Assert.That(EnemyNavigator.HorizontalDirection(Vector3.zero, new Vector3(0f, 3f, 0f)),
                Is.EqualTo(Vector3.zero));
        }

        // ---- NavMesh가 없을 때 ----

        [Test]
        public void Steer_WithoutNavMesh_GoesStraightToDestination()
        {
            var navigator = CreateNavigator();

            var direction = navigator.Steer(FarAway, FarAway + new Vector3(0f, 2f, 10f), 0.1f);

            Assert.That(navigator.HasPath, Is.False);
            Assert.That(direction.x, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(direction.y, Is.Zero);
            Assert.That(direction.z, Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void CalculatePath_WithoutNavMesh_ReturnsZero()
        {
            var results = new Vector3[8];

            var count = EnemyNavigator.CalculatePath(FarAway, FarAway + new Vector3(10f, 0f, 0f), 1f,
                new UnityEngine.AI.NavMeshPath(), results);

            Assert.That(count, Is.Zero);
        }

        // NavMesh가 아예 없으면 길이 없다고 단정하지 않는다(곧장 간다).
        [Test]
        public void Steer_WithoutNavMesh_IsNotUnreachableAndGoesStraight()
        {
            var navigator = CreateNavigator();
            Assert.That(navigator.IsDestinationUnreachable, Is.False);

            var direction = navigator.Steer(FarAway, FarAway + Vector3.forward * 10f, 0.1f);

            Assert.That(direction, Is.EqualTo(Vector3.forward));
            Assert.That(navigator.IsDestinationUnreachable, Is.False);
        }

        [Test]
        public void Steer_OnNavMeshTowardOffMeshDestination_IsUnreachable_UntilResetPath()
        {
            BuildNavMeshIsland(FarAway + Vector3.down * 0.5f, new Vector3(6f, 1f, 6f));
            var navigator = CreateNavigator();

            navigator.Steer(FarAway, FarAway + Vector3.forward * 20f, 0.1f);
            Assert.That(navigator.IsDestinationUnreachable, Is.True);

            navigator.ResetPath();
            Assert.That(navigator.IsDestinationUnreachable, Is.False);
        }

        // 키다리 자신이 NavMesh 밖이면 목적지 쪽 사정을 모르므로 예전처럼 곧장 가게 둔다.
        [Test]
        public void Steer_FromOffNavMesh_IsNotUnreachable()
        {
            BuildNavMeshIsland(FarAway + Vector3.down * 0.5f, new Vector3(6f, 1f, 6f));
            var navigator = CreateNavigator();
            var start = FarAway + Vector3.back * 20f;

            var direction = navigator.Steer(start, FarAway, 0.1f);

            Assert.That(direction, Is.EqualTo(Vector3.forward));
            Assert.That(navigator.IsDestinationUnreachable, Is.False);
        }

        private void BuildNavMeshIsland(Vector3 center, Vector3 size)
        {
            var sources = new List<NavMeshBuildSource>
            {
                new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    size = size,
                    transform = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one),
                    area = 0,
                },
            };
            navMeshData = NavMeshBuilder.BuildNavMeshData(NavMesh.GetSettingsByID(0), sources,
                new Bounds(center, size + new Vector3(2f, 4f, 2f)), Vector3.zero, Quaternion.identity);
            Assert.That(navMeshData, Is.Not.Null);
            navMesh = NavMesh.AddNavMeshData(navMeshData);
        }

        private EnemyNavigator CreateNavigator()
        {
            var gameObject = new GameObject("Navigator");
            created.Add(gameObject);
            return gameObject.AddComponent<EnemyNavigator>();
        }
    }
}
