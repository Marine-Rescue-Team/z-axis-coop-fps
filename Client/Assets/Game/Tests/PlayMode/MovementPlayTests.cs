using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Game.PlayMode.Tests
{
    /// <summary>
    /// 걷기·앉기를 실제 엠버 프리팹과 실제 입력(가상 키보드 → PlayerControls → PlayerMoveInput → UnitMotorDriver)으로 확인한다.
    /// EditMode에서는 UnitMotorDriver.Step을 직접 부르고 OnControllerColliderHit(벽 법선으로 속도 깎기)가 불리지 않아, 이 경로 전체는
    /// 시험 씬(CharacterTest)에서 손으로 확인하던 것이다. 장면은 그 씬의 시험물과 같은 치수로 코드로 짓는다. 60fps 고정.
    /// </summary>
    public class MovementPlayTests : PlayTestFixture
    {
        // 엠버 컨트롤러 반지름(프리팹 0.35, 기획서 이동 캡슐 지름 70cm, #235).
        private const float Radius = 0.35f;

        // ---- #165 턱 오르기 한도: 0.6m 턱은 정면으로도 대각선으로도 걸어서 못 오른다, 계단은 오른다 ----

        [UnityTest]
        public IEnumerator Ledge06_WalkStraight_NotClimbed()
        {
            const float frontZ = 1.5f;
            TestStage.Floor();
            TestStage.Block("Ledge_0_6m", -10f, 10f, frontZ, frontZ + 6f, 0.6f);
            yield return SpawnEmber(Vector3.zero);
            var restY = Ember.transform.position.y;

            HoldKeys(Key.W);
            var maxY = restY;
            for (var i = 0; i < FramesFor(1.5f); i++)
            {
                yield return null;
                maxY = Mathf.Max(maxY, Ember.transform.position.y);
            }

            var end = Ember.transform.position;
            var info = "maxY=" + maxY.ToString("F3") + " restY=" + restY.ToString("F3") + " end=" + end.ToString("F3");
            TestContext.WriteLine(info);
            Assert.That(maxY, Is.LessThan(restY + 0.02f), "턱에 올라섰다. " + info);
            Assert.That(end.z, Is.LessThan(frontZ - Radius + 0.02f), info);
            Assert.That(end.z, Is.GreaterThan(frontZ - Radius - 0.1f), "턱 앞까지 걸어갔다. " + info);
            Assert.That(EmberMotor.IsGrounded, Is.True, info);
        }

        // 고치기 전(#165)에는 턱 앞면을 따라 미끄러지다 세로 모서리 근처에서 올라섰다. 모서리(x=1.5)를 지나 옆으로 빠져야 한다.
        [UnityTest]
        public IEnumerator Ledge06_WalkDiagonalPastCorner_NotClimbed()
        {
            const float frontZ = 1.5f;
            const float cornerX = 1.5f;
            TestStage.Floor();
            TestStage.Block("Ledge_0_6m", -cornerX, cornerX, frontZ, frontZ + 6f, 0.6f);
            yield return SpawnEmber(Vector3.zero);
            var restY = Ember.transform.position.y;

            HoldKeys(Key.W, Key.D);
            var maxY = restY;
            for (var i = 0; i < FramesFor(1.5f); i++)
            {
                yield return null;
                maxY = Mathf.Max(maxY, Ember.transform.position.y);
            }

            var end = Ember.transform.position;
            var info = "maxY=" + maxY.ToString("F3") + " restY=" + restY.ToString("F3") + " end=" + end.ToString("F3");
            TestContext.WriteLine(info);
            Assert.That(maxY, Is.LessThan(restY + 0.02f), "턱에 올라섰다. " + info);
            Assert.That(end.x, Is.GreaterThan(cornerX + Radius), "모서리를 지나 턱 옆으로 빠졌다. " + info);
            Assert.That(EmberMotor.IsGrounded, Is.True, info);
        }

        // 시험 씬의 계단(한 칸 0.2m × 0.35m, 2m 단상까지)을 걸어서 끝까지 오른다.
        [UnityTest]
        public IEnumerator Stairs_Walk_ClimbsToTop()
        {
            const float frontZ = 1.5f;
            const float run = 0.35f;
            const int count = 10;
            TestStage.Floor();
            var top = TestStage.Stairs(frontZ, 0.2f, run, count, topLength: 10f);
            yield return SpawnEmber(Vector3.zero);
            var restY = Ember.transform.position.y;

            HoldKeys(Key.W);
            yield return WaitSeconds(1.5f);
            ReleaseAllKeys();
            yield return WaitSeconds(0.2f);

            var end = Ember.transform.position;
            var info = "end=" + end.ToString("F3") + " restY=" + restY.ToString("F3");
            TestContext.WriteLine(info);
            Assert.That(end.z, Is.GreaterThan(frontZ + count * run + Radius), "계단 끝을 지났다. " + info);
            Assert.That(end.y, Is.EqualTo(top + restY).Within(0.02f), "단상 위에 섰다. " + info);
            Assert.That(EmberMotor.IsGrounded, Is.True, info);
        }

        // ---- #98 앉은 채 낮은 통로에 들어갈 때 입구에서 속도가 끊기지 않는다 ----

        // 시험 씬의 낮은 천장(밑면 1.5m). 앉은 몸(꼭대기 1.3m)은 들어가지만, 컨트롤러가 옆으로 가기 전에 stepOffset(0.3m)만큼 들어 올린 몸은
        // 천장 앞 모서리에 닿는다. 고치기 전에는 그 닿음을 벽으로 보아(OnControllerColliderHit) 매 스텝 속도가 0이 되어 입구에서 멈칫거렸다.
        // 고친 뒤에도 입구의 두 프레임은 그 프레임 이동이 걸음의 75~90%로 짧다(속도는 그대로, 컨트롤러가 들어 올린 몸을 천장에 막혀
        // 거둬들이는 몫으로 보인다. 합쳐 약 0.02m, 한 프레임 이동의 절반쯤). 그래서 프레임 이동이 아니라 속도와 지나는 데 걸린 시간을 본다.
        [UnityTest]
        public IEnumerator Crouched_IntoLowPassage_KeepsSpeed()
        {
            const float entranceZ = 3f;
            const float fromZ = 2f;
            const float toZ = entranceZ + 1.5f;
            TestStage.Floor();
            TestStage.Block("LowCeiling_1_5m", -2f, 2f, entranceZ, entranceZ + 6f, 0.3f, bottom: 1.5f);
            yield return SpawnEmber(Vector3.zero);

            HoldKeys(Key.LeftCtrl);
            yield return WaitUntil(() => EmberMotor.IsCrouched, 0.5f, "앉는다");
            HoldKeys(Key.W);

            // 입구 앞(1~2m)에서 앉은 걸음의 속도를 재고, fromZ에서 통로 안 toZ까지 지나는 동안 속도(UnitMotorDriver.Velocity)가
            // 깎이지 않는지와 걸린 시간이 그 속도로 걸을 때와 같은지 본다.
            var dt = Time.captureDeltaTime;
            var previous = Ember.transform.position;
            var approachSpeed = 0f;
            var minSpeed = float.PositiveInfinity;
            var minVelocity = float.PositiveInfinity;
            var passFrames = 0;
            var crouchedThroughout = true;
            for (var i = 0; i < FramesFor(4f) && Ember.transform.position.z < toZ; i++)
            {
                yield return null;
                var position = Ember.transform.position;
                var speed = TestStage.Flat(position - previous) / dt;
                previous = position;
                if (position.z >= 1f && position.z < fromZ)
                {
                    approachSpeed = Mathf.Max(approachSpeed, speed);
                }
                else if (position.z >= fromZ)
                {
                    passFrames++;
                    minSpeed = Mathf.Min(minSpeed, speed);
                    minVelocity = Mathf.Min(minVelocity, TestStage.Flat(EmberMotor.Velocity));
                    crouchedThroughout &= EmberMotor.IsCrouched;
                }
            }

            var end = Ember.transform.position;
            var expectedFrames = (toZ - fromZ) / (approachSpeed * dt);
            var info = "approach=" + approachSpeed.ToString("F3") + " minSpeed=" + minSpeed.ToString("F3") +
                       " minVelocity=" + minVelocity.ToString("F3") + " passFrames=" + passFrames +
                       " expected=" + expectedFrames.ToString("F1") + " end=" + end.ToString("F3");
            TestContext.WriteLine(info);
            Assert.That(end.z, Is.GreaterThanOrEqualTo(toZ), "통로 안까지 들어갔다. " + info);
            Assert.That(approachSpeed, Is.GreaterThan(1f).And.LessThan(5.5f * 0.6f), "앉은 걸음 속도로 다가갔다. " + info);
            Assert.That(minVelocity, Is.GreaterThan(approachSpeed * 0.99f), "입구에서 속도가 깎였다. " + info);
            Assert.That(passFrames, Is.LessThanOrEqualTo(Mathf.CeilToInt(expectedFrames) + 2), "입구에서 멈칫거렸다. " + info);
            Assert.That(minSpeed, Is.GreaterThan(approachSpeed * 0.5f), "입구에서 멈칫거렸다. " + info);
            Assert.That(crouchedThroughout, Is.True, info);
        }
    }
}
