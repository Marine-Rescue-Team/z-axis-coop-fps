using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Enemies.Tests
{
    public class EnemyNavigatorTests
    {
        // 열려 있는 씬에 NavMesh가 있어도 닿지 않을 만큼 먼 곳.
        private static readonly Vector3 FarAway = new Vector3(100000f, 0f, 100000f);

        private readonly List<GameObject> created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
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

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 3, Vector3.zero, 0.3f, out var corner), Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(0f, 0f, 5f)));
        }

        [Test]
        public void TryPickNextCorner_SkipsCornersWithinReach()
        {
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 0.2f), new Vector3(4f, 0f, 0.2f) };

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 3, Vector3.zero, 0.3f, out var corner), Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(4f, 0f, 0.2f)));
        }

        [Test]
        public void TryPickNextCorner_IgnoresHeightWhenMeasuringReach()
        {
            // 모퉁이는 NavMesh 표면, 위치는 몸 중심이라 높이가 다르다. 수평으로 가까우면 지난 것이다.
            var position = new Vector3(0f, 1f, 5f);
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 5.1f), new Vector3(3f, 0f, 5f) };

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 3, position, 0.3f, out var corner), Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(3f, 0f, 5f)));
        }

        [Test]
        public void TryPickNextCorner_AllCornersReached_ReturnsFalse()
        {
            var corners = new[] { Vector3.zero, new Vector3(0.1f, 0f, 0f) };

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 2, Vector3.zero, 0.3f, out _), Is.False);
        }

        [Test]
        public void TryPickNextCorner_UsesOnlyCountCorners()
        {
            // 버퍼 뒤쪽에 남은 이전 길의 모퉁이는 보지 않는다.
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 0.1f), new Vector3(9f, 0f, 9f) };

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 2, Vector3.zero, 0.3f, out _), Is.False);
        }

        [Test]
        public void TryPickNextCorner_CountLargerThanBuffer_DoesNotThrow()
        {
            var corners = new[] { Vector3.zero, new Vector3(0f, 0f, 2f) };

            Assert.That(EnemyNavigator.TryPickNextCorner(corners, 10, Vector3.zero, 0.3f, out var corner), Is.True);
            Assert.That(corner, Is.EqualTo(new Vector3(0f, 0f, 2f)));
        }

        [Test]
        public void TryPickNextCorner_EmptyOrNull_ReturnsFalse()
        {
            Assert.That(EnemyNavigator.TryPickNextCorner(new Vector3[0], 0, Vector3.zero, 0.3f, out _), Is.False);
            Assert.That(EnemyNavigator.TryPickNextCorner(null, 3, Vector3.zero, 0.3f, out _), Is.False);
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

        private EnemyNavigator CreateNavigator()
        {
            var gameObject = new GameObject("Navigator");
            created.Add(gameObject);
            return gameObject.AddComponent<EnemyNavigator>();
        }
    }
}
