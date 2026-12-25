using System.Collections;
using Game.Core;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Game.PlayMode.Tests
{
    /// <summary>
    /// 쓰러진 플레이어의 몸은 쓰러진 적처럼 판정에서 빠진다(#266, UnitLink + DownedBodyColliders).
    /// 실제 엠버 프리팹 둘로 본다: 다른 엠버·적이 쓰러진 엠버 자리를 걸어서 지나가고, 사격 레이가 지나가며, 계단 위에서도 같다.
    /// 쓰러진 엠버는 밑의 바닥이 사라져도 내려가지 않고, 부활하면 다시 막고 맞는다. 둘째 엠버는 남의 캐릭터처럼 판의 플레이어 유닛을 직접 잇는다.
    /// </summary>
    public class DownedPlayerPlayTests : PlayTestFixture
    {
        private const float Radius = 0.4f;

        private static readonly Ray Shot = new Ray(new Vector3(0f, 1.2f, 0f), Vector3.forward);

        [UnityTest]
        public IEnumerator Flat_WalkAndShootThroughDownedEmber_BlockedAndHitAgainAfterRevive()
        {
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            var other = SpawnOther(new Vector3(0f, 0f, 2.5f), out var otherUnit);
            yield return Settle(other.transform, other.GetComponent<UnitMotorDriver>());
            var otherController = other.GetComponent<CharacterController>();
            Assert.That(ShotHitsBodyOf(other), Is.True, "서 있는 엠버는 사격에 맞는다");

            var standingBeforeDown = other.transform.position;
            Down(otherUnit);
            var downedPosition = other.transform.position;
            Assert.That(downedPosition, Is.EqualTo(standingBeforeDown), "평지에서 쓰러지면 캡슐이 움직이지 않는다");
            Assert.That(otherController.enabled, Is.False);
            Assert.That(ShotHitsBodyOf(other), Is.False, "쓰러진 엠버는 사격이 지나간다");

            HoldKeys(Key.W);
            var maxSide = 0f;
            var maxRise = 0f;
            var startY = Ember.transform.position.y;
            for (var i = 0; i < FramesFor(1.5f); i++)
            {
                yield return null;
                maxSide = Mathf.Max(maxSide, Mathf.Abs(Ember.transform.position.x));
                maxRise = Mathf.Max(maxRise, Ember.transform.position.y - startY);
            }

            ReleaseAllKeys();
            yield return WaitSeconds(0.2f);
            var info = "end=" + Ember.transform.position.ToString("F3") + " maxSide=" + maxSide.ToString("F4") +
                       " maxRise=" + maxRise.ToString("F4") + " downedMoved=" +
                       (other.transform.position - downedPosition).magnitude.ToString("F4");
            TestContext.WriteLine("평지 통과: " + info);
            Assert.That(Ember.transform.position.z, Is.GreaterThan(downedPosition.z + 2f * Radius), info);
            Assert.That(maxSide, Is.LessThan(0.01f), "옆으로 비켜나지 않는다. " + info);
            Assert.That(maxRise, Is.LessThan(0.01f), "위로 올라타지 않는다. " + info);
            Assert.That(other.transform.position, Is.EqualTo(downedPosition), "쓰러진 엠버는 그 자리에 있다. " + info);

            // 쓰러진 엠버와 같은 자리에 선 채로 부활시킨다.
            Teleport(Ember.transform, new Vector3(0f, startY, downedPosition.z));
            yield return null;
            Assert.That(otherUnit.Revive(otherUnit.Position, otherUnit.MaxHealth), Is.True);
            Assert.That(otherController.enabled, Is.True);
            var mineAtRevive = Ember.transform.position;
            yield return WaitSeconds(0.5f);
            var overlapInfo = "mineMoved=" + (Ember.transform.position - mineAtRevive).ToString("F3") +
                              " otherMoved=" + (other.transform.position - downedPosition).ToString("F3");
            TestContext.WriteLine("겹친 채 부활: " + overlapInfo);
            Assert.That((Ember.transform.position - mineAtRevive).magnitude, Is.LessThan(1f), "튕겨 나가지 않는다. " + overlapInfo);
            Assert.That((other.transform.position - downedPosition).magnitude, Is.LessThan(1f), "튕겨 나가지 않는다. " + overlapInfo);

            HoldKeys(Key.D);
            yield return WaitSeconds(0.6f);
            ReleaseAllKeys();
            var walkedAway = Ember.transform.position.x - mineAtRevive.x;
            TestContext.WriteLine("겹친 자리에서 걸어 나간 거리: " + walkedAway.ToString("F3"));
            Assert.That(walkedAway, Is.GreaterThan(1f), "끼지 않고 걸어 나간다");

            // 부활한 엠버는 다시 맞고 막는다.
            Teleport(Ember.transform, new Vector3(0f, startY, 0f));
            Physics.SyncTransforms();
            Assert.That(ShotHitsBodyOf(other), Is.True, "부활한 엠버는 사격에 맞는다");
            var standing = other.transform.position;
            HoldKeys(Key.W);
            yield return WaitSeconds(1.5f);
            ReleaseAllKeys();
            var blockedInfo = "end=" + Ember.transform.position.ToString("F3") + " other=" + other.transform.position.ToString("F3");
            TestContext.WriteLine("부활 뒤 막힘: " + blockedInfo);
            Assert.That(Ember.transform.position.z, Is.LessThan(standing.z), "부활한 엠버에 막힌다. " + blockedInfo);
        }

        [UnityTest]
        public IEnumerator Stairs_WalkThroughDownedEmber_AndItDoesNotFallWhenTheStairsGo()
        {
            const float frontZ = 2f;
            const float rise = 0.2f;
            const float run = 0.35f;
            const int count = 10;
            TestStage.Floor();
            var top = TestStage.Stairs(frontZ, rise, run, count, topLength: 10f);
            yield return SpawnEmber(Vector3.zero);
            var restY = Ember.transform.position.y;
            // 5번째 칸(윗면 1.2m) 한가운데.
            var other = SpawnOther(new Vector3(0f, 6 * rise, frontZ + 5.5f * run), out var otherUnit);
            yield return Settle(other.transform, other.GetComponent<UnitMotorDriver>());

            Down(otherUnit);
            var downedPosition = other.transform.position;

            HoldKeys(Key.W);
            var maxSide = 0f;
            for (var i = 0; i < FramesFor(2f); i++)
            {
                yield return null;
                maxSide = Mathf.Max(maxSide, Mathf.Abs(Ember.transform.position.x));
            }

            ReleaseAllKeys();
            yield return WaitSeconds(0.2f);
            var end = Ember.transform.position;
            var info = "end=" + end.ToString("F3") + " top=" + top + " maxSide=" + maxSide.ToString("F4") +
                       " downed=" + downedPosition.ToString("F3");
            TestContext.WriteLine("계단 통과: " + info);
            Assert.That(end.z, Is.GreaterThan(frontZ + count * run + Radius), "계단 끝을 지났다. " + info);
            Assert.That(end.y, Is.EqualTo(top + restY).Within(0.02f), "단상 위에 섰다. " + info);
            Assert.That(maxSide, Is.LessThan(0.01f), "옆으로 비켜나지 않는다. " + info);

            // 쓰러진 엠버 밑의 계단을 모두 없앤다. 내려가지 않는다.
            for (var i = 1; i <= count; i++)
            {
                Object.Destroy(GameObject.Find("Stair" + i));
            }

            yield return WaitSeconds(1f);
            var drop = downedPosition.y - other.transform.position.y;
            TestContext.WriteLine("계단을 없앤 뒤 쓰러진 엠버가 내려간 높이: " + drop.ToString("F4"));
            Assert.That(other.transform.position, Is.EqualTo(downedPosition));
        }

        [UnityTest]
        public IEnumerator Enemy_WalksThroughDownedEmber()
        {
            TestStage.Floor();
            yield return SpawnEmber(new Vector3(6f, 0f, 0f));
            var other = SpawnOther(new Vector3(0f, 0f, 2.5f), out var otherUnit);
            yield return Settle(other.transform, other.GetComponent<UnitMotorDriver>());
            var enemy = TestStage.Enemy(Runner, new Vector3(0f, 0f, 6f));
            var enemyMotor = enemy.GetComponent<UnitMotorDriver>();
            yield return Settle(enemy.transform, enemyMotor);

            Down(otherUnit);
            enemyMotor.SetIntent(new MoveIntent(new System.Numerics.Vector3(0f, 0f, -1f), false));
            var maxSide = 0f;
            for (var i = 0; i < FramesFor(2f); i++)
            {
                yield return null;
                maxSide = Mathf.Max(maxSide, Mathf.Abs(enemy.transform.position.x));
            }

            enemyMotor.SetIntent(default);
            var info = "enemyEnd=" + enemy.transform.position.ToString("F3") + " maxSide=" + maxSide.ToString("F4");
            TestContext.WriteLine("적 통과: " + info);
            Assert.That(enemy.transform.position.z, Is.LessThan(2.5f - 2f * Radius), info);
            Assert.That(maxSide, Is.LessThan(0.01f), info);
        }

        [UnityTest]
        public IEnumerator DownedAtJumpApex_CapsuleAndUnitPositionLandOnTheFloor_ReviveUnchanged()
        {
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            var restY = Ember.transform.position.y;
            var unit = Runner.Player;

            yield return Tap(Key.Space);
            yield return WaitUntil(() => Ember.transform.position.y > restY + 0.3f && EmberMotor.Velocity.y <= 0f, 2f, "점프 정점");
            var apexY = Ember.transform.position.y;
            Down(unit);
            var info = "apexY=" + apexY.ToString("F3") + " downedY=" + Ember.transform.position.y.ToString("F4") +
                       " unitY=" + unit.Position.Y.ToString("F4") + " restY=" + restY.ToString("F4");
            TestContext.WriteLine("점프 정점에서 쓰러짐: " + info);
            Assert.That(Ember.transform.position.y, Is.EqualTo(restY).Within(0.005f), info);
            Assert.That(unit.Position.Y, Is.EqualTo(Ember.transform.position.y), info);

            var downed = Ember.transform.position;
            yield return WaitSeconds(1f);
            Assert.That(Ember.transform.position, Is.EqualTo(downed), "쓰러진 동안 그대로다");
            Assert.That(unit.Position.Y, Is.EqualTo(downed.y).Within(1e-5f));

            var revivePoint = new System.Numerics.Vector3(3f, restY, 0f);
            Assert.That(unit.Revive(revivePoint, unit.MaxHealth), Is.True);
            Assert.That(Ember.transform.position, Is.EqualTo(new Vector3(3f, restY, 0f)));
            Assert.That(Ember.GetComponent<CharacterController>().enabled, Is.True);
            yield return WaitSeconds(0.3f);
            Assert.That(Ember.transform.position.y, Is.EqualTo(restY).Within(0.005f), "부활한 자리에 선다");
        }

        [UnityTest]
        public IEnumerator DownedWhileFallingFromHeight_CapsuleAndUnitPositionLandOnTheFloor()
        {
            TestStage.Floor();
            yield return SpawnEmber(Vector3.zero);
            var restY = Ember.transform.position.y;
            var unit = Runner.Player;

            // 6m 위에서 떨어뜨리고 0.3초(약 0.45m 낙하) 뒤 공중에서 쓰러뜨린다.
            Teleport(Ember.transform, new Vector3(0f, 6f, 0f));
            yield return WaitSeconds(0.3f);
            var fallingY = Ember.transform.position.y;
            Assert.That(fallingY, Is.GreaterThan(4f), "아직 공중이다");
            Down(unit);
            var info = "fallingY=" + fallingY.ToString("F3") + " downedY=" + Ember.transform.position.y.ToString("F4") +
                       " unitY=" + unit.Position.Y.ToString("F4") + " restY=" + restY.ToString("F4");
            TestContext.WriteLine("떨어지는 중에 쓰러짐: " + info);
            Assert.That(Ember.transform.position.y, Is.EqualTo(restY).Within(0.005f), info);
            Assert.That(unit.Position.Y, Is.EqualTo(Ember.transform.position.y), info);
            yield return WaitSeconds(1f);
            Assert.That(Ember.transform.position.y, Is.EqualTo(restY).Within(0.005f), "쓰러진 동안 그대로다");
        }

        private GameObject SpawnOther(Vector3 position, out Unit unit)
        {
            position += Vector3.up * TestStage.DropHeight;
            var other = Object.Instantiate(LoadPrefab(EmberPrefabPath), position, Quaternion.identity);
            other.name = "OtherEmber";
            // 남의 캐릭터는 판에 스스로 붙지 않는다. 네트워크가 정할 플레이어 유닛을 여기서 직접 잇는다.
            var definition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            unit = Runner.Current.Registry.Create(definition, Team.Player,
                new System.Numerics.Vector3(position.x, position.y, position.z));
            other.GetComponent<UnitLink>().Bind(unit);
            Physics.SyncTransforms();
            return other;
        }

        private static void Down(Unit unit)
        {
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack));
            Assert.That(unit.State, Is.EqualTo(UnitLifeState.Downed));
        }

        private static bool ShotHitsBodyOf(GameObject target)
        {
            Physics.SyncTransforms();
            var hits = Physics.RaycastAll(Shot, 20f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (var hit in hits)
            {
                if (hit.collider.transform.IsChildOf(target.transform))
                {
                    return true;
                }
            }

            return false;
        }

        private static void Teleport(Transform body, Vector3 position)
        {
            var controller = body.GetComponent<CharacterController>();
            controller.enabled = false;
            body.position = position;
            controller.enabled = true;
            body.GetComponent<UnitMotorDriver>().ResetMotion();
        }
    }
}
