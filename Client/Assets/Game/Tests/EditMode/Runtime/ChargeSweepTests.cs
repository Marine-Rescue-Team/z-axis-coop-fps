using System.Collections.Generic;
using Game.Core;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    public class ChargeSweepTests
    {
        private sealed class TestCharge : ICharge
        {
            public bool Charging = true;

            // EmberKit처럼 이번 프레임에 돌진 이동이 있었으면 멈춘 뒤에도 같은 살핌 동안은 부술 수 있다.
            public bool Moved;
            public readonly List<float> Stops = new List<float>();
            public int WallStops;

            public bool IsCharging => Charging;
            public System.Numerics.Vector3 ChargeDirection => System.Numerics.Vector3.UnitZ;
            public System.Numerics.Vector3 ChargeStep { get; set; }
            public ChargeBreaker Breaker { get; }

            public TestCharge()
            {
                // 이동은 가장 가까운 거리로 줄어든다.
                Breaker = new ChargeBreaker(() => Charging || Moved, distance =>
                {
                    Charging = false;
                    Stops.Add(distance);
                    if (distance < ChargeStep.Length())
                    {
                        ChargeStep = System.Numerics.Vector3.Normalize(ChargeStep) * distance;
                    }
                });
            }

            public bool TryStopAtWall(System.Numerics.Vector3 surfaceNormal)
            {
                if (!Charging || !ChargeWallRule.IsBlockedHeadOn(ChargeDirection, surfaceNormal, 45f))
                {
                    return false;
                }

                Charging = false;
                WallStops++;
                return true;
            }
        }

        private FeedbackTestObjects objects;

        [SetUp]
        public void SetUp()
        {
            objects = new FeedbackTestObjects();
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void NearestCrateBroken_StepShortened_CratesBehindStopPointOrFartherAreNot()
        {
            var controller = CreateController();
            var near = CreateCrate(new Vector3(0f, 1f, 1.2f));
            var touching = CreateCrate(new Vector3(0.6f, 1f, 1.0f));
            var far = CreateCrate(new Vector3(0f, 1f, 3f));
            CreateBox("Wall", new Vector3(-0.6f, 1f, 1.1f), Vector3.one);
            Physics.SyncTransforms();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.25f), Moved = true };

            var broken = new ChargeSweep().BeforeMove(charge, controller);

            // touching(약 0.11m)에 닿아 멈춘다. near(0.3m)는 멈춘 자리에서 접촉 여유보다 멀어 닿지 않는다.
            Assert.That(broken, Is.EqualTo(1));
            Assert.That(touching.Destructible.IsBroken, Is.True);
            Assert.That(touching.GetComponent<Collider>().enabled, Is.False);
            Assert.That(near.Destructible.IsBroken, Is.False);
            Assert.That(far.Destructible.IsBroken, Is.False);
            Assert.That(charge.IsCharging, Is.False);
            Assert.That(charge.ChargeStep.Length(), Is.LessThan(0.15f));
        }

        [Test]
        public void CratesSideBySideAtSameDistance_AllBroken()
        {
            var controller = CreateController();
            var left = CreateCrate(new Vector3(-0.5f, 1f, 1.1f));
            var right = CreateCrate(new Vector3(0.5f, 1f, 1.1f));
            Physics.SyncTransforms();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.4f), Moved = true };

            Assert.That(new ChargeSweep().BeforeMove(charge, controller), Is.EqualTo(2));

            Assert.That(left.Destructible.IsBroken, Is.True);
            Assert.That(right.Destructible.IsBroken, Is.True);
            Assert.That(charge.ChargeStep.Z, Is.EqualTo(0.2f).Within(0.02f));
        }

        // ---- 벽 ----

        [Test]
        public void HeadOnWall_EndsCharge_StepKept()
        {
            var controller = CreateController();
            CreateBox("Wall", new Vector3(0f, 1f, 1.1f), new Vector3(4f, 2f, 1f));
            Physics.SyncTransforms();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.4f) };

            Assert.That(new ChargeSweep().BeforeMove(charge, controller), Is.Zero);

            Assert.That(charge.IsCharging, Is.False);
            Assert.That(charge.WallStops, Is.EqualTo(1));
            Assert.That(charge.ChargeStep.Z, Is.EqualTo(0.4f).Within(1e-5f));
        }

        [Test]
        public void WallBeyondThisStep_DoesNotEndChargeYet()
        {
            var controller = CreateController();

            // 면 z=1.0, 닿기까지 0.6m. 이번 이동 0.2m + 접촉 여유보다 멀다.
            CreateBox("Wall", new Vector3(0f, 1f, 1.5f), new Vector3(4f, 2f, 1f));
            Physics.SyncTransforms();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.2f) };

            new ChargeSweep().BeforeMove(charge, controller);

            Assert.That(charge.IsCharging, Is.True);
        }

        [TestCase(60f, 1.2f, false, TestName = "AngledWall_60Degrees_Glancing_ChargeContinues")]
        [TestCase(30f, 1.0f, true, TestName = "AngledWall_30Degrees_ChargeEnds")]
        public void AngledWall_UsesStopAngle(float angle, float z, bool ends)
        {
            var controller = CreateController();

            // 앞을 가로막는 벽을 angle만큼 돌려 놓는다. 면의 법선과 돌진 반대 방향 사이가 angle이고, 기본 기준은 45도.
            // 어느 쪽이든 이번 이동(0.4m) 안에서 닿는다(60도 약 0.2m, 30도 약 0.42m).
            var wall = CreateBox("Wall", new Vector3(0f, 1f, z), new Vector3(4f, 2f, 0.2f));
            wall.transform.rotation = Quaternion.Euler(0f, angle, 0f);
            Physics.SyncTransforms();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.4f) };

            new ChargeSweep().BeforeMove(charge, controller);

            Assert.That(charge.IsCharging, Is.EqualTo(!ends));
            Assert.That(charge.WallStops, Is.EqualTo(ends ? 1 : 0));
        }

        [Test]
        public void LowStep_StandingFloor_LivingEnemy_DoNotEndCharge()
        {
            var controller = CreateController();
            var registry = new UnitRegistry();

            // 높이 0.2m 턱(stepOffset 0.3 안), 밟고 선 바닥(캡슐과 겹친다), 바로 앞의 살아 있는 적.
            CreateBox("Step", new Vector3(0f, 0.1f, 1.1f), new Vector3(4f, 0.2f, 1f));
            CreateBox("Floor", new Vector3(0f, -0.49f, 0f), new Vector3(10f, 1f, 10f));
            CreateEnemy(registry, new Vector3(0f, 0f, 1.0f), out _);
            Physics.SyncTransforms();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.4f) };

            new ChargeSweep().BeforeMove(charge, controller);

            Assert.That(charge.IsCharging, Is.True);
            Assert.That(charge.WallStops, Is.Zero);
        }

        // #216: 바닥부터 쌓은 계단은 칸의 앞면 아래쪽이 앞 칸에 가려 있다. 한 번에 몇 칸 앞까지 살피면 캡슐이 그 가려진 부분에 닿는데,
        // 그 점에서는 윗면이 stepOffset보다 높아 턱으로 보지 못하고 벽으로 봤다. 가려진 면은 앞 칸 윗면부터 드러나므로 거기서 턱인지 본다.
        [Test]
        public void StackedStairs_FaceHiddenBehindPreviousStep_IsNotWall()
        {
            var controller = CreateController();
            CreateBox("Floor", new Vector3(0f, -0.49f, 0f), new Vector3(10f, 1f, 10f));
            CreateStackedStairs(7);
            Physics.SyncTransforms();

            // 여섯째 칸(앞면 z=2.35, 윗면 1.2)의 앞면까지 닿는다. 캡슐은 그 앞면 중 다섯째 칸(윗면 1.0)에 가려진 부분(약 y=0.76)에 닿아,
            // 닿은 점에서 보면 윗면이 stepOffset(0.3)보다 높다.
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 2.0f) };

            new ChargeSweep().BeforeMove(charge, controller);

            Assert.That(charge.WallStops, Is.Zero);
            Assert.That(charge.IsCharging, Is.True);
        }

        // 가려진 면이어도 드러난 부분이 높은 벽이면 벽이다: 쌓은 계단 다섯째 칸(윗면 1.0) 바로 뒤의 2m 벽.
        // 캡슐은 벽 앞면 중 다섯째 칸에 가려진 부분(약 y=0.76)에 닿는다.
        [Test]
        public void TallWallRightBehindStackedStairs_EndsCharge()
        {
            var controller = CreateController();
            CreateBox("Floor", new Vector3(0f, -0.49f, 0f), new Vector3(10f, 1f, 10f));
            CreateStackedStairs(5);
            CreateBox("Wall", new Vector3(0f, 1f, 2.85f), new Vector3(4f, 2f, 1f));
            Physics.SyncTransforms();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 2.0f) };

            new ChargeSweep().BeforeMove(charge, controller);

            Assert.That(charge.WallStops, Is.EqualTo(1));
            Assert.That(charge.IsCharging, Is.False);
        }

        [Test]
        public void CrateBehindHeadOnWall_IsNotBroken()
        {
            var controller = CreateController();

            // 벽 면 z=0.5(닿기까지 0.1m), 벽 너머 상자 면 z=0.7(0.3m).
            CreateBox("Wall", new Vector3(0f, 1f, 0.6f), new Vector3(4f, 2f, 0.2f));
            var crate = CreateCrate(new Vector3(0f, 1f, 1.2f));
            Physics.SyncTransforms();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.4f), Moved = true };

            Assert.That(new ChargeSweep().BeforeMove(charge, controller), Is.Zero);

            Assert.That(crate.Destructible.IsBroken, Is.False);
            Assert.That(charge.WallStops, Is.EqualTo(1));
        }

        [Test]
        public void CrateAhead_StepShortenedToTouchDistance()
        {
            var controller = CreateController();

            // 상자 면은 z=0.6, 캡슐 앞은 z=0.4라 닿기까지 0.2m. 이번 이동은 0.4m.
            var crate = CreateCrate(new Vector3(0f, 1f, 1.1f));
            Physics.SyncTransforms();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.4f) };

            Assert.That(new ChargeSweep().BeforeMove(charge, controller), Is.EqualTo(1));

            Assert.That(crate.Destructible.IsBroken, Is.True);
            Assert.That(charge.IsCharging, Is.False);
            Assert.That(charge.ChargeStep.Z, Is.EqualTo(0.2f).Within(0.02f));
        }

        [Test]
        public void CrateJustBeyondStepWithinSkin_IsBroken_FullStepKept_FartherIsNot()
        {
            var controller = CreateController();

            // 이번 이동 0.2m. 닿기까지 0.25m(이동 + skinWidth 0.08 + 여유 안)는 부수고, 0.6m는 아직 부수지 않는다.
            var close = CreateCrate(new Vector3(0f, 1f, 1.15f));
            Physics.SyncTransforms();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.2f) };

            Assert.That(new ChargeSweep().BeforeMove(charge, controller), Is.EqualTo(1));
            Assert.That(close.Destructible.IsBroken, Is.True);
            Assert.That(charge.ChargeStep.Z, Is.EqualTo(0.2f).Within(1e-5f));

            // 부서진 상자는 콜라이더가 꺼져 있어 다음 살핌에 걸리지 않는다.
            var far = CreateCrate(new Vector3(0f, 1f, 1.5f));
            Physics.SyncTransforms();
            var second = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.2f) };

            Assert.That(new ChargeSweep().BeforeMove(second, controller), Is.Zero);
            Assert.That(far.Destructible.IsBroken, Is.False);
            Assert.That(second.IsCharging, Is.True);
        }

        [Test]
        public void NoStep_NotCharging_OrNoController_BreaksNothing()
        {
            var controller = CreateController();
            var crate = CreateCrate(new Vector3(0f, 1f, 1.1f));
            Physics.SyncTransforms();
            var charge = new TestCharge();

            Assert.That(new ChargeSweep().BeforeMove(charge, controller), Is.Zero);

            charge.ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.25f);
            Assert.That(new ChargeSweep().BeforeMove(charge, null), Is.Zero);

            charge.Charging = false;
            Assert.That(new ChargeSweep().BeforeMove(charge, controller), Is.Zero);
            Assert.That(crate.Destructible.IsBroken, Is.False);
        }

        [Test]
        public void DownedEnemyAhead_LeftToUnitLink_CrateBehindStillBroken_AliveEnemyUntouched()
        {
            var controller = CreateController();
            var registry = new UnitRegistry();
            var downed = CreateEnemy(registry, new Vector3(0f, 0f, 0.9f), out var downedCollider);
            var alive = CreateEnemy(registry, new Vector3(0.5f, 0f, 1.0f), out var aliveCollider);
            var crate = CreateCrate(new Vector3(-0.3f, 1f, 1.3f));
            downed.TakeDamage(new DamageInfo(downed.CurrentHealth, DamageKind.NormalAttack));
            Physics.SyncTransforms();
            var charge = new TestCharge { ChargeStep = new System.Numerics.Vector3(0f, 0f, 0.5f) };

            Assert.That(new ChargeSweep().BeforeMove(charge, controller), Is.EqualTo(1));

            // 쓰러진 적의 몸은 UnitLink가 이미 꺼 두었다. 돌진은 그 상태를 바꾸지 않는다.
            Assert.That(downedCollider.enabled, Is.False);
            Assert.That(aliveCollider.enabled, Is.True);
            Assert.That(crate.Destructible.IsBroken, Is.True);
            Assert.That(downed.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(alive.State, Is.EqualTo(UnitLifeState.Alive));
        }

        private Unit CreateEnemy(UnitRegistry registry, Vector3 position, out Collider collider)
        {
            var gameObject = objects.NewGameObject("Enemy");
            gameObject.transform.position = position;
            var capsule = gameObject.AddComponent<CapsuleCollider>();
            capsule.radius = 0.4f;
            capsule.height = 2f;
            capsule.center = new Vector3(0f, 1f, 0f);
            collider = capsule;
            var unit = registry.Create(FeedbackTestObjects.UnitDefinition(), Team.Enemy,
                new System.Numerics.Vector3(position.x, position.y, position.z));
            gameObject.AddComponent<UnitLink>().Bind(unit);
            return unit;
        }

        private GameObject CreateBox(string name, Vector3 position, Vector3 size)
        {
            var box = objects.NewGameObject(name);
            box.AddComponent<BoxCollider>();
            box.transform.position = position;
            box.transform.localScale = size;
            return box;
        }

        // +Z로 올라가는 계단. 칸마다 바닥(y=0)부터 쌓은 상자이고 한 칸은 높이 0.2·깊이 0.35m, 첫 칸 앞면 z=0.6.
        private void CreateStackedStairs(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var height = (i + 1) * 0.2f;
                CreateBox("Stair" + (i + 1), new Vector3(0f, height * 0.5f, 0.6f + (i + 0.5f) * 0.35f),
                    new Vector3(4f, height, 0.35f));
            }
        }

        private CharacterController CreateController()
        {
            var gameObject = objects.NewGameObject("Ember");
            var controller = gameObject.AddComponent<CharacterController>();
            controller.radius = 0.4f;
            controller.height = 1.8f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            return controller;
        }

        private DestructibleLink CreateCrate(Vector3 position)
        {
            var gameObject = objects.NewGameObject("Crate");
            gameObject.AddComponent<BoxCollider>();
            gameObject.transform.position = position;
            var link = gameObject.AddComponent<DestructibleLink>();
            link.ResetNew();
            return link;
        }
    }
}
