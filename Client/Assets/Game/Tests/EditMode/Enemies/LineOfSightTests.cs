using System.Collections.Generic;
using Game.Core;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace Game.Enemies.Tests
{
    public class LineOfSightTests
    {
        // 열린 씬의 지형에 닿지 않는 곳에서 검사한다.
        private static readonly Vector3 Origin = new Vector3(100000f, 0f, 100000f);
        private static readonly Vector3 Target = Origin + Vector3.forward * 10f;
        private readonly List<GameObject> created = new List<GameObject>();
        private UnitRegistry registry;

        [SetUp]
        public void SetUp()
        {
            registry = new UnitRegistry();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var gameObject in created)
            {
                if (gameObject == null)
                {
                    continue;
                }

                if (gameObject.TryGetComponent<UnitLink>(out var link))
                {
                    link.Unbind();
                }

                Object.DestroyImmediate(gameObject);
            }

            created.Clear();
        }

        [Test]
        public void IsClear_WallBetween_ReturnsFalse()
        {
            CreateWall(Origin + Vector3.forward * 5f);
            Physics.SyncTransforms();

            Assert.That(LineOfSight.IsClear(Origin, Target, Physics.AllLayers), Is.False);
            Assert.That(LineOfSight.IsClear(Target, Origin, Physics.AllLayers), Is.False);
        }

        [Test]
        public void IsClear_WallOutsideSegment_ReturnsTrue()
        {
            CreateWall(Origin + Vector3.forward * 12f);
            CreateWall(Origin + Vector3.right * 3f);
            Physics.SyncTransforms();

            Assert.That(LineOfSight.IsClear(Origin, Target, Physics.AllLayers), Is.True);
        }

        [Test]
        public void IsClear_OnlyUnitGateAndCrateColliders_ReturnsTrue()
        {
            var unit = CreateObject("Unit", Origin + Vector3.forward * 2f);
            unit.AddComponent<CapsuleCollider>();
            unit.AddComponent<UnitLink>().Bind(registry.Create(Definition(), Team.Enemy,
                unit.transform.position.ToNumerics()));

            // 거점은 콜라이더가 자식에 있어도 부모 쪽의 GateLink로 피해 대상이다.
            var gate = CreateObject("Gate", Origin + Vector3.forward * 4f);
            gate.AddComponent<GateLink>().Bind(new Gate(Team.Player, 100));
            var gateBody = CreateObject("Gate Body", gate.transform.position);
            gateBody.transform.SetParent(gate.transform, true);
            gateBody.AddComponent<BoxCollider>();

            var crate = CreateObject("Crate", Origin + Vector3.forward * 6f);
            crate.AddComponent<BoxCollider>();
            crate.AddComponent<DestructibleLink>().ResetNew();
            Physics.SyncTransforms();

            Assert.That(LineOfSight.IsClear(Origin, Target, Physics.AllLayers), Is.True);
        }

        [Test]
        public void IsClear_IgnoresTriggerWall()
        {
            CreateWall(Origin + Vector3.forward * 5f).GetComponent<BoxCollider>().isTrigger = true;
            Physics.SyncTransforms();

            var queriesHitTriggers = Physics.queriesHitTriggers;
            try
            {
                Physics.queriesHitTriggers = true;
                Assert.That(LineOfSight.IsClear(Origin, Target, Physics.AllLayers), Is.True);
            }
            finally
            {
                Physics.queriesHitTriggers = queriesHitTriggers;
            }
        }

        [Test]
        public void IsClear_SamePoint_ReturnsTrueEvenInsideWall()
        {
            var wall = CreateWall(Origin + Vector3.forward * 5f);
            Physics.SyncTransforms();

            Assert.That(LineOfSight.IsClear(Origin, Origin, Physics.AllLayers), Is.True);
            Assert.That(LineOfSight.IsClear(wall.transform.position, wall.transform.position, Physics.AllLayers),
                Is.True);
        }

        [TestCase(true, 0, float.NaN)]
        [TestCase(true, 1, float.PositiveInfinity)]
        [TestCase(true, 2, float.NegativeInfinity)]
        [TestCase(false, 0, float.NegativeInfinity)]
        [TestCase(false, 1, float.NaN)]
        [TestCase(false, 2, float.PositiveInfinity)]
        public void IsClear_NonFinitePoint_ReturnsFalse(bool invalidFrom, int axis, float value)
        {
            var from = Origin;
            var to = Target;
            if (invalidFrom)
            {
                from[axis] = value;
            }
            else
            {
                to[axis] = value;
            }

            Assert.That(LineOfSight.IsClear(from, to, Physics.AllLayers), Is.False);
        }

        [Test]
        public void IsClear_DistanceOverflows_ReturnsFalse()
        {
            var from = new Vector3(-float.MaxValue, 0f, 0f);
            var to = new Vector3(float.MaxValue, 0f, 0f);

            Assert.That(LineOfSight.IsClear(from, to, Physics.AllLayers), Is.False);
        }

        // 처음 버퍼(16)보다 많은 비벽 콜라이더가 선분 위에 있어도 버퍼를 넓혀 끝까지 보고, 벽이 있을 때만 가린다.
        [TestCase(false)]
        [TestCase(true)]
        public void IsClear_MoreCollidersThanBuffer_FindsWallOnlyWhenPresent(bool withWall)
        {
            var far = Origin + Vector3.forward * 100f;
            for (var i = 1; i <= 40; i++)
            {
                var gate = CreateObject("Gate " + i, Origin + Vector3.forward * (i * 2f));
                gate.AddComponent<BoxCollider>();
                gate.AddComponent<GateLink>();
            }

            if (withWall)
            {
                CreateWall(Origin + Vector3.forward * 90f);
            }

            Physics.SyncTransforms();

            Assert.That(LineOfSight.IsClear(Origin, far, Physics.AllLayers), Is.EqualTo(!withWall));
            Assert.That(LineOfSight.IsClear(far, Origin, Physics.AllLayers), Is.EqualTo(!withWall));
        }

        [Test]
        public void BodyCenter_UsesLinkedControllerCenterOrUnitPosition()
        {
            var unit = registry.Create(Definition(), Team.Player, Origin.ToNumerics());
            Assert.That(LineOfSight.BodyCenter(unit), Is.EqualTo(Origin));

            var body = CreateObject("Player", Origin);
            var controller = body.AddComponent<CharacterController>();
            controller.center = new Vector3(0f, 0.9f, 0f);
            body.AddComponent<UnitLink>().Bind(unit);

            Assert.That(Vector3.Distance(LineOfSight.BodyCenter(unit), Origin + Vector3.up * 0.9f), Is.LessThan(0.02f));
        }

        private GameObject CreateWall(Vector3 position)
        {
            var wall = CreateObject("Wall", position);
            wall.transform.localScale = new Vector3(4f, 4f, 0.5f);
            wall.AddComponent<BoxCollider>();
            return wall;
        }

        private GameObject CreateObject(string name, Vector3 position)
        {
            var gameObject = new GameObject(name);
            gameObject.transform.position = position;
            created.Add(gameObject);
            return gameObject;
        }

        private static UnitDefinition Definition()
        {
            return new UnitDefinition(100, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
        }
    }
}
