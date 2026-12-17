using System.Collections.Generic;
using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Game.Runtime.Tests
{
    // 벽에 부딪힌 자리 알림(#170, EmberKitDriver.ChargeWallHit): 돌진으로 실제로 벽에 닿은 몸마다 한 번, 지점과 면 법선과 함께.
    // 값은 CreateRealEmber: 속도 20m/s, 0.4초(8m), 몸 반지름 0.4m, 프리팹 높이 1.8m. 캡슐은 발 0.08m에서 꼭대기 1.8m까지(높이 1.72m, #233).
    // 지점 높이는 캡슐 바닥 + 캡슐 높이 × 0.89 = 0.08 + 1.72 × 0.89 = 약 1.61m(머리 높이).
    public partial class EmberKitDriverTests
    {
        private static List<(Unit Unit, Vector3 Point, Vector3 Normal)> ListenWallHits(EmberKitDriver driver)
        {
            var hits = new List<(Unit, Vector3, Vector3)>();
            driver.ChargeWallHit += (unit, point, normal) => hits.Add((unit, point, normal));
            return hits;
        }

        private static void AssertOnWall((Unit Unit, Vector3 Point, Vector3 Normal) hit, float wallFaceZ, float x,
            string info)
        {
            Assert.That(hit.Point.z, Is.EqualTo(wallFaceZ).Within(0.01f), "지점은 벽 면 위. " + info);
            Assert.That(hit.Point.x, Is.EqualTo(x).Within(0.1f), "지점은 그 몸 앞. " + info);
            Assert.That(hit.Point.y, Is.EqualTo(0.08f + (1.8f - 0.08f) * 0.89f).Within(0.05f), "지점은 머리 높이. " + info);
            Assert.That(Vector3.Dot(hit.Normal, Vector3.back), Is.GreaterThan(0.99f), "법선은 벽에서 바깥쪽. " + info);
        }

        private static string Describe(List<(Unit Unit, Vector3 Point, Vector3 Normal)> hits)
        {
            return "hits=" + string.Join(" ", hits.ConvertAll(h => h.Point + "/" + h.Normal));
        }

        [TestCase(60, TestName = "WallHit_EmberAlone_OneAtEmber_60fps")]
        [TestCase(20, TestName = "WallHit_EmberAlone_OneAtEmber_20fps")]
        public void WallHit_EmberAlone_OneAtEmber(int fps)
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var hits = ListenWallHits(driver);
            CreateBox("Wall", new Vector3(0f, 1f, 5.25f), new Vector3(6f, 2f, 0.5f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, 1f / fps, fps);

            var info = Describe(hits);
            Assert.That(hits.Count, Is.EqualTo(1), info);
            Assert.That(hits[0].Unit, Is.SameAs(kit.Hero.Unit), info);
            AssertOnWall(hits[0], 5f, 0f, info);
        }

        // 정면의 적을 벽에 밀어붙여 멈춘다: 벽에 닿은 것은 그 적뿐이다(엠버는 적 뒤에서 멈춘다). 그 뒤로도 다시 알리지 않는다.
        [TestCase(60, TestName = "WallHit_CarriedFrontEnemy_OneAtEnemy_NoneForEmber_60fps")]
        [TestCase(20, TestName = "WallHit_CarriedFrontEnemy_OneAtEnemy_NoneForEmber_20fps")]
        public void WallHit_CarriedFrontEnemy_OneAtEnemy_NoneForEmber(int fps)
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var hits = ListenWallHits(driver);
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            CreateBox("Wall", new Vector3(0f, 1f, 5.25f), new Vector3(6f, 2f, 0.5f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, 1f / fps, fps, enemy);

            var info = Describe(hits);
            Assert.That(hits.Count, Is.EqualTo(1), info);
            Assert.That(hits[0].Unit, Is.SameAs(enemy.Unit), info);
            AssertOnWall(hits[0], 5f, enemy.Position.x, info);
            Assert.That(enemy.Unit.IsStunned, Is.True, info);
        }

        // 한 줄로 선 두 적: 줄 전체가 막힌 것이 되지만(추가 피해·기절) 벽에 닿은 몸은 맨 앞의 적뿐이다.
        [Test]
        public void WallHit_CarriedLineOfTwo_OnlyTheOneTouchingTheWall()
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var hits = ListenWallHits(driver);
            var first = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            var second = SpawnEnemy(new Vector3(0f, 0.05f, 2.15f));
            CreateBox("Wall", new Vector3(0f, 1f, 5.25f), new Vector3(6f, 2f, 0.5f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, 1f / 60f, 60, first, second);

            var info = Describe(hits);
            Assert.That(hits.Count, Is.EqualTo(1), info);
            Assert.That(hits[0].Unit, Is.SameAs(second.Unit), info);
            Assert.That(first.Unit.IsStunned && second.Unit.IsStunned, Is.True, info);
        }

        // 옆으로 벌려 선 세 적: 저마다 벽에 닿는다(끌려가다 막히든, 끝에 밀려 날아가다 막히든). 적 수만큼, 적마다 한 번, 각자의 자리에.
        [TestCase(60, TestName = "WallHit_ThreeEnemiesSideBySide_OneEach_60fps")]
        [TestCase(20, TestName = "WallHit_ThreeEnemiesSideBySide_OneEach_20fps")]
        public void WallHit_ThreeEnemiesSideBySide_OneEach(int fps)
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var hits = ListenWallHits(driver);
            var enemies = new[]
            {
                SpawnEnemy(new Vector3(-1.1f, 0.05f, 1f)),
                SpawnEnemy(new Vector3(0f, 0.05f, 1.2f)),
                SpawnEnemy(new Vector3(1.1f, 0.05f, 1f))
            };
            CreateBox("Wall", new Vector3(0f, 2f, 5.25f), new Vector3(10f, 4f, 0.5f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, 1f / fps, fps * 2, enemies);

            var info = Describe(hits);
            TestContext.WriteLine(info);
            var enemyHits = hits.FindAll(h => !ReferenceEquals(h.Unit, kit.Hero.Unit));
            Assert.That(enemyHits.Count, Is.EqualTo(3), info);
            foreach (var enemy in enemies)
            {
                var own = enemyHits.FindAll(h => ReferenceEquals(h.Unit, enemy.Unit));
                Assert.That(own.Count, Is.EqualTo(1), "적마다 한 번. " + info);
                // 끝에 밀려 날아가다 닿은 적은 떠 있는 만큼 높다.
                Assert.That(own[0].Point.z, Is.EqualTo(5f).Within(0.01f), info);
                Assert.That(own[0].Point.y, Is.InRange(1.6f, 2.4f), info);
                Assert.That(Vector3.Dot(own[0].Normal, Vector3.back), Is.GreaterThan(0.99f), info);
                Assert.That(Mathf.Abs(own[0].Point.x - enemy.Position.x), Is.LessThan(0.5f), "그 적의 자리. " + info);
            }

            // 엠버는 정면의 적 뒤에서 멈춰 벽에 닿지 않았다.
            Assert.That(hits.Count, Is.EqualTo(3), info);
        }

        // 돌진 끝에 밀려 날아가던 적이 벽(면 z=10)에 막힌다: 그 적의 자리에 한 번. 엠버는 벽에 닿지 않았다.
        [TestCase(60, TestName = "WallHit_FinalPushIntoWall_OneAtEnemy_60fps")]
        [TestCase(20, TestName = "WallHit_FinalPushIntoWall_OneAtEnemy_20fps")]
        public void WallHit_FinalPushIntoWall_OneAtEnemy(int fps)
        {
            UseLaunchedPush();
            var driver = CreateRealEmber(out var motor, out var kit);
            var hits = ListenWallHits(driver);
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            CreateBox("Wall", new Vector3(0f, 1.5f, 10.25f), new Vector3(6f, 3f, 0.5f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, 1f / fps, fps * 2, enemy);

            var info = Describe(hits);
            Assert.That(finalPushes.Count, Is.EqualTo(1), info);
            Assert.That(hits.Count, Is.EqualTo(1), info);
            Assert.That(hits[0].Unit, Is.SameAs(enemy.Unit), info);
            Assert.That(hits[0].Point.z, Is.EqualTo(10f).Within(0.01f), info);
            Assert.That(hits[0].Point.x, Is.EqualTo(0f).Within(0.1f), info);
            Assert.That(Vector3.Dot(hits[0].Normal, Vector3.back), Is.GreaterThan(0.99f), info);
        }

        // 상자(파괴 가능한 물체)에 막힌 것은 알리지 않는다: 엠버가 닿은 상자, 끌려가던 적이 닿은 상자, 끝에 밀리다 닿은 상자.
        [Test]
        public void WallHit_Crates_None()
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var hits = ListenWallHits(driver);
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            var carriedInto = CreateCrate(new Vector3(0f, 1f, 4.3f), new Vector3(1f, 2f, 0.6f));
            var pushedInto = CreateCrate(new Vector3(0f, 1f, 10.3f), new Vector3(1f, 2f, 0.6f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, 1f / 60f, 60, enemy);

            Assert.That(carriedInto.Destructible.IsBroken && pushedInto.Destructible.IsBroken, Is.True);
            Assert.That(hits, Is.Empty, Describe(hits));
        }

        [Test]
        public void WallHit_EmberIntoCrate_None()
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var hits = ListenWallHits(driver);
            var crate = CreateCrate(new Vector3(0f, 1f, 3f), new Vector3(1f, 2f, 0.6f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, 1f / 60f, 60);

            Assert.That(crate.Destructible.IsBroken, Is.True);
            Assert.That(hits, Is.Empty, Describe(hits));
        }

        // 낮은 담(머리 높이에 면이 없다): 캐스트가 닿은 점을 그대로 쓴다(담의 면 위).
        [Test]
        public void WallHit_LowWall_PointStaysOnTheWall()
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var hits = ListenWallHits(driver);
            CreateBox("LowWall", new Vector3(0f, 0.35f, 5.25f), new Vector3(6f, 0.7f, 0.5f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, 1f / 60f, 60);

            var info = Describe(hits);
            Assert.That(hits.Count, Is.EqualTo(1), info);
            Assert.That(hits[0].Point.z, Is.EqualTo(5f).Within(0.01f), info);
            Assert.That(hits[0].Point.y, Is.InRange(0f, 0.7f), info);
        }

        // 높이 비율(인스펙터 값): 부딪힌 몸의 발에서 캡슐 높이 × 비율. 키가 다른 적은 그 적의 캡슐 기준이다.
        [TestCase(0.5f, TestName = "WallHit_HeightRatio_Half_BodyCenter")]
        [TestCase(0.89f, TestName = "WallHit_HeightRatio_Default_Head")]
        public void WallHit_HeightRatio_OfEachBodysCapsule(float ratio)
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            FeedbackTestObjects.Set(driver, "wallHitHeight", ratio);
            var hits = ListenWallHits(driver);
            var enemy = SpawnEnemy(new Vector3(0f, 0.05f, 1.2f));
            var enemyController = enemy.Body.GetComponent<CharacterController>();
            enemyController.height = 2.8f;
            enemyController.center = new Vector3(0f, 1.4f, 0f);
            CreateBox("Wall", new Vector3(0f, 2f, 5.25f), new Vector3(6f, 4f, 0.5f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, 1f / 60f, 60, enemy);

            var info = Describe(hits);
            Assert.That(hits.Count, Is.EqualTo(1), info);
            Assert.That(hits[0].Unit, Is.SameAs(enemy.Unit), info);
            Assert.That(hits[0].Point.y, Is.EqualTo(enemy.Position.y + 2.8f * ratio).Within(0.02f), info);
            Assert.That(hits[0].Point.z, Is.EqualTo(5f).Within(0.01f), info);
        }

        // 표시까지: 알림마다 그 지점에 벽 균열이 뜨고, 투영 방향(+Z)이 벽 안쪽을 본다.
        [Test]
        public void WallHit_ShowsCrackDecal_AtThePoint_FacingIntoTheWall()
        {
            var driver = CreateRealEmber(out var motor, out var kit);
            var hits = ListenWallHits(driver);
            var feedback = driver.gameObject.AddComponent<EmberKitFeedback>();
            var prefab = objects.NewPrefab("WallCrack");
            prefab.AddComponent<DecalProjector>();
            prefab.AddComponent<FeedbackDecalFade>();
            prefab.SetActive(false);
            FeedbackTestObjects.Set(feedback, "wallCrackPrefab", prefab);
            feedback.Initialize();
            CreateBox("Wall", new Vector3(0f, 1f, 5.25f), new Vector3(6f, 2f, 0.5f));
            Physics.SyncTransforms();

            Assert.That(driver.UseSkill1(Vector3.forward), Is.True);
            RunFrames(driver, motor, kit, 1f / 60f, 60);

            Assert.That(hits.Count, Is.EqualTo(1));
            Assert.That(feedback.WallCrackPlayingCount, Is.EqualTo(1));
            var crack = FeedbackTestObjects.SingleInstanceOf(prefab);
            Assert.That(crack, Is.Not.Null);
            Assert.That(crack.activeSelf, Is.True);
            Assert.That(Vector3.Distance(crack.transform.position, hits[0].Point), Is.LessThan(1e-4f));
            Assert.That(Vector3.Dot(crack.transform.forward, Vector3.forward), Is.GreaterThan(0.99f));

            // 연결이 풀리면(새 판) 띄운 것을 모두 지운다.
            driver.Unbind();
            Assert.That(FeedbackTestObjects.InstancesOf(prefab), Is.Empty);
            Assert.That(feedback.WallCrackPlayingCount, Is.Zero);
        }
    }
}
