using System;
using System.Collections.Generic;
using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Runtime.Tests
{
    /// <summary>
    /// 쓰러지면 3인칭으로 내 래그돌을 본다(#265): 상태 전환(쓰러짐→3인칭, 부활→바로 1인칭), 보는 점(굴러간 골반),
    /// 돌진 3인칭과의 우선순위, 내 캐릭터만, 시점 고정, 프리팹 연결. 기준점 요청 자체는 아래 Focus_ 시험에서 본다.
    /// </summary>
    public class DownedThirdPersonViewTests
    {
        private const string PrefabPath = "Assets/Game/Prefabs/EmberPlayer.prefab";
        private const float Dt = 1f / 60f;
        private static readonly Vector3 Away = new Vector3(3000f, 0f, 3000f);

        private readonly List<GameObject> created = new List<GameObject>();
        private Func<bool> savedHasGraphics;
        private UnitRegistry registry;

        private static GameObject Prefab => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);

        [SetUp]
        public void SetUp()
        {
            savedHasGraphics = CharacterRagdoll.HasGraphics;
            CharacterRagdoll.HasGraphics = () => true;
            registry = new UnitRegistry();
        }

        [TearDown]
        public void TearDown()
        {
            CharacterRagdoll.HasGraphics = savedHasGraphics;
            foreach (var camera in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (camera != null && camera.name == "ThirdPersonViewCamera")
                {
                    Object.DestroyImmediate(camera.gameObject);
                }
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

        // ---- 프리팹 ----

        [Test]
        public void Prefab_DownedView_IsWiredAndAboveChargeBelowDev()
        {
            var downed = Prefab.GetComponent<DownedThirdPersonView>();
            Assert.That(downed, Is.Not.Null);
            var serialized = new SerializedObject(downed);
            Assert.That(serialized.FindProperty("zoom").objectReferenceValue, Is.SameAs(Prefab.GetComponent<ThirdPersonZoomView>()));
            Assert.That(serialized.FindProperty("ragdoll").objectReferenceValue, Is.SameAs(Prefab.GetComponent<CharacterRagdoll>()));
            Assert.That(serialized.FindProperty("look").objectReferenceValue, Is.SameAs(Prefab.GetComponent<PlayerLook>()));
            Assert.That(DownedThirdPersonView.Priority, Is.GreaterThan(ChargeThirdPersonView.Priority));
            Assert.That(DownedThirdPersonView.Priority, Is.LessThan(Game.Runtime.Dev.DevThirdPersonView.Priority));
            var settings = downed.Settings;
            Assert.That(settings.outTime, Is.GreaterThan(0f));
            Assert.That(settings.bodyFadeEnd, Is.LessThan(settings.Offset.magnitude), "body fully visible before the end pose");
            Assert.That(settings.armsFadeEnd, Is.LessThan(settings.Offset.magnitude), "arms fully gone before the end pose");
        }

        // ---- 쓰러짐과 부활 ----

        [Test]
        public void Downed_ZoomsOutToTheFallenBody_HidingArms_ThenReviveSnapsBackToFirstPerson()
        {
            var ember = NewEmber(Vector3.zero, true);
            var unit = Bind(ember);
            Frame(ember);
            Assert.IsFalse(ember.Rig.IsThirdPerson, "standing: first person");

            Down(unit);
            Assert.IsTrue(ember.Ragdoll.IsActive);
            Frame(ember);
            Assert.IsTrue(ember.Rig.IsThirdPerson, "third person from the first downed frame");
            Assert.IsTrue(ember.Zoom.IsFocusing);
            var eye = ember.Camera.transform.position;
            Assert.Less(Vector3.Distance(eye, ember.Rig.ViewCamera.transform.position), 0.2f, "starts at the eye, no jump");

            var previous = ember.Rig.ViewCamera.transform.position;
            for (var i = 0; i < 120; i++)
            {
                Frame(ember);
                var now = ember.Rig.ViewCamera.transform.position;
                Assert.Less(Vector3.Distance(previous, now), 0.3f, "moves without jumps, frame " + i);
                previous = now;
            }

            var settings = ember.Downed.Settings;
            var view = ember.Rig.ViewCamera.transform;
            var focus = ember.Downed.Focus;
            Assert.AreEqual(settings.Offset.magnitude, Vector3.Distance(view.position, focus), 1e-3f, "at the end pose around the body");
            Assert.Less(Vector3.Angle(view.forward, focus - view.position), 0.5f, "looks at the body");
            Assert.AreEqual(1f, ember.Zoom.BodyFadeValue, "body fully visible");
            Assert.AreEqual(0f, ember.Zoom.ArmsFadeValue, "first-person arms gone");
            Assert.IsFalse(ember.Camera.enabled);

            // 부활: 다른 자리로 옮겨지고 같은 프레임에 1인칭으로 돌아온다(날아가지 않는다).
            var revivePoint = unit.Position + new System.Numerics.Vector3(20f, 0f, 0f);
            unit.Revive(revivePoint, 100);
            ember.Root.position = revivePoint.ToUnity();
            Frame(ember);
            Assert.IsFalse(ember.Rig.IsThirdPerson, "first person on the revive frame");
            Assert.IsTrue(ember.Camera.enabled);
            Assert.IsFalse(ember.Zoom.IsFading, "body hidden again by its layer, arms back");
            Assert.AreEqual(1f, ember.Zoom.ArmsFadeValue);
            Assert.IsFalse(ember.Ragdoll.IsActive);
        }

        [Test]
        public void Focus_FollowsTheRolledPelvis_NotTheCapsule()
        {
            var ember = NewEmber(Vector3.zero, true);
            var unit = Bind(ember);
            Down(unit);
            var pelvis = ember.Ragdoll.Bodies[0].transform;
            Assert.AreEqual(0f, Vector3.Distance(pelvis.position + Vector3.up * 0.3f, ember.Downed.Focus), 1e-4f);

            for (var i = 0; i < 60; i++)
            {
                Frame(ember);
            }

            // 몸이 캡슐에서 4m 굴러갔다.
            pelvis.position += new Vector3(4f, 0f, 0f);
            Frame(ember);
            var view = ember.Rig.ViewCamera.transform;
            var focus = ember.Downed.Focus;
            Assert.AreEqual(0f, Vector3.Distance(pelvis.position + Vector3.up * 0.3f, focus), 1e-4f);
            Assert.AreEqual(ember.Downed.Settings.Offset.magnitude, Vector3.Distance(view.position, focus), 1e-3f);
            Assert.Less(Vector3.Angle(view.forward, focus - view.position), 0.5f);
        }

        [Test]
        public void Downed_WithoutRagdoll_LooksAtTheBodyRoot()
        {
            // 그래픽이 없으면 래그돌이 무너지지 않는다. 화면도 없지만 요청해도 문제없이 몸 뿌리를 본다.
            CharacterRagdoll.HasGraphics = () => false;
            var ember = NewEmber(Vector3.zero, true);
            var unit = Bind(ember);
            Down(unit);
            Assert.IsFalse(ember.Ragdoll.IsActive);
            var body = ember.Root.GetComponent<PlayerLocality>().Body;
            Assert.AreEqual(0f, Vector3.Distance(body.position + Vector3.up * 0.3f, ember.Downed.Focus), 1e-4f);
            Frame(ember);
            Assert.IsTrue(ember.Rig.IsThirdPerson);
        }

        // ---- 우선순위 ----

        [Test]
        public void DownedWhileChargeViewIsShowing_TakesOverFromTheChargeCameraWithoutAJump()
        {
            var ember = NewEmber(Vector3.zero, true);
            var unit = Bind(ember);
            var charge = ember.Root.GetComponent<ChargeThirdPersonView>().Settings;
            for (var i = 0; i < 30; i++)
            {
                ember.Zoom.Request(charge, ChargeThirdPersonView.Priority);
                Frame(ember);
            }

            Assert.IsTrue(ember.Rig.IsThirdPerson);
            Assert.IsFalse(ember.Zoom.IsFocusing);
            var chargePosition = ember.Rig.ViewCamera.transform.position;

            Down(unit);
            // 돌진 요청이 아직 남아 있는 프레임(같은 프레임, 순서 상관없이)에도 쓰러진 쪽이 쓴다.
            ember.Zoom.Request(charge, ChargeThirdPersonView.Priority);
            Frame(ember);
            Assert.IsTrue(ember.Zoom.IsFocusing, "downed wins over the charge view");
            Assert.Less(Vector3.Distance(chargePosition, ember.Rig.ViewCamera.transform.position), 0.2f, "starts from the charge camera");

            var previous = ember.Rig.ViewCamera.transform.position;
            for (var i = 0; i < 60; i++)
            {
                if (i < 5)
                {
                    ember.Zoom.Request(charge, ChargeThirdPersonView.Priority);
                }

                Frame(ember);
                Assert.IsTrue(ember.Rig.IsThirdPerson, "the charge view ending does not drop the downed view");
                Assert.Less(Vector3.Distance(previous, ember.Rig.ViewCamera.transform.position), 0.3f, "no jump, frame " + i);
                previous = ember.Rig.ViewCamera.transform.position;
            }

            Assert.AreEqual(1f, ember.Zoom.Progress);
            Assert.IsTrue(ember.Zoom.IsFocusing);
        }

        [Test]
        public void DownedFromTheChargeView_ArmsDoNotComeBack_AndBodyDoesNotDisappear()
        {
            var ember = NewEmber(Vector3.zero, true);
            var unit = Bind(ember);
            var charge = ember.Root.GetComponent<ChargeThirdPersonView>().Settings;
            for (var i = 0; i < 9; i++) // 돌진 0.15초: 아직 끝 자리에 닿지 않았다.
            {
                ember.Zoom.Request(charge, ChargeThirdPersonView.Priority);
                Frame(ember);
            }

            var arms = ember.Zoom.ArmsFadeValue;
            var body = ember.Zoom.BodyFadeValue;
            Assert.Less(arms, 0.5f, "arms mostly gone in the charge view");
            Assert.Greater(body, 0.5f, "body mostly shown in the charge view");

            Down(unit);
            for (var i = 0; i < 60; i++)
            {
                Frame(ember);
                Assert.LessOrEqual(ember.Zoom.ArmsFadeValue, arms + 1e-5f, "arms do not come back, frame " + i);
                Assert.GreaterOrEqual(ember.Zoom.BodyFadeValue, body - 1e-5f, "body does not disappear, frame " + i);
                arms = ember.Zoom.ArmsFadeValue;
                body = ember.Zoom.BodyFadeValue;
            }

            Assert.AreEqual(0f, arms);
            Assert.AreEqual(1f, body);
        }

        [Test]
        public void RootDroppedOnTheDownedFrame_CameraStartsFromTheLastDrawnView()
        {
            // 공중에서 쓰러지면 쓰러지는 순간 루트(1인칭 카메라 포함)를 바닥으로 내려놓는다(#266). 줌은 그 뒤에 돈다.
            var ember = NewEmber(new Vector3(0f, 5f, 0f), true);
            var unit = Bind(ember);
            Frame(ember);
            var lastEye = ember.Camera.transform.position;

            Down(unit);
            ember.Root.position += Vector3.down * 5f;
            Physics.SyncTransforms();
            Frame(ember);
            Assert.IsTrue(ember.Rig.IsThirdPerson);
            var previous = ember.Rig.ViewCamera.transform.position;
            Assert.Less(Vector3.Distance(lastEye, previous), 0.3f, "continues from the last drawn camera, not the dropped eye");

            for (var i = 0; i < 60; i++)
            {
                Frame(ember);
                var now = ember.Rig.ViewCamera.transform.position;
                Assert.Less(Vector3.Distance(previous, now), 0.5f, "no jump, frame " + i);
                previous = now;
            }
        }

        [Test]
        public void DevView_StillWinsWhileDowned_AndHandsBack()
        {
            var ember = NewEmber(Vector3.zero, true);
            var unit = Bind(ember);
            Down(unit);
            for (var i = 0; i < 60; i++)
            {
                Frame(ember);
            }

            var dev = new Vector3(0f, 50f, 0f);
            ember.Rig.Request(dev, Quaternion.identity, Game.Runtime.Dev.DevThirdPersonView.Priority);
            Frame(ember);
            Assert.AreEqual(0f, Vector3.Distance(dev, ember.Rig.ViewCamera.transform.position), 1e-4f);
            Assert.IsFalse(ember.Zoom.IsFading, "the dev view shows the body and arms as they are");

            Frame(ember);
            Assert.IsTrue(ember.Rig.IsThirdPerson);
            Assert.AreEqual(1f, ember.Zoom.BodyFadeValue);
            Assert.AreEqual(0f, ember.Zoom.ArmsFadeValue);
        }

        [Test]
        public void RunsAfterTheMatchTickAndBeforeTheZoom()
        {
            // 쓰러짐·부활은 MatchRunner.LateUpdate(순서 0)에서 일어난다. 그 뒤에 봐야 부활한 프레임에 바로 1인칭이다.
            static int Order(Type type)
            {
                var attribute = (DefaultExecutionOrder)Attribute.GetCustomAttribute(type, typeof(DefaultExecutionOrder));
                return attribute != null ? attribute.order : 0;
            }

            // 시험 어셈블리는 Game.MatchFlow를 참조하지 않아 이름으로 찾는다.
            var runner = Type.GetType("Game.MatchFlow.MatchRunner, Game.MatchFlow");
            Assert.IsNotNull(runner);
            Assert.Greater(Order(typeof(DownedThirdPersonView)), Order(runner));
            Assert.Less(Order(typeof(DownedThirdPersonView)), Order(typeof(ThirdPersonZoomView)));
        }

        // ---- 내 캐릭터만, 시점 고정 ----

        [Test]
        public void OtherPlayersEmberDowned_DoesNotChangeAnyView()
        {
            var mine = NewEmber(Vector3.zero, true);
            var other = NewEmber(new Vector3(5f, 0f, 0f), false);
            Bind(mine);
            var otherUnit = Bind(other);
            Down(otherUnit);
            for (var i = 0; i < 30; i++)
            {
                Frame(other);
                Frame(mine);
            }

            Assert.IsTrue(other.Ragdoll.IsActive, "the other ember still falls");
            Assert.IsFalse(other.Downed.IsDowned, "not mine");
            Assert.AreEqual(0f, other.Zoom.Progress);
            Assert.IsFalse(other.Rig.IsThirdPerson);
            Assert.IsFalse(mine.Rig.IsThirdPerson);
            Assert.IsTrue(mine.Camera.enabled);
        }

        [Test]
        public void Downed_HoldsTheLook_SoTheBodyAndCameraDoNotSwing()
        {
            var ember = NewEmber(Vector3.zero, true);
            var unit = Bind(ember);
            var look = ember.Root.GetComponent<PlayerLook>();
            var yaw = ember.Root.eulerAngles.y;

            Down(unit);
            ember.Downed.HoldLook();
            look.Step(new Vector2(90f, 30f), Dt);
            Assert.IsTrue(look.IsLookHeld);
            Assert.AreEqual(yaw, ember.Root.eulerAngles.y, 1e-3f, "mouse does not turn the downed player");

            unit.Revive(unit.Position, 100);
            ember.Downed.HoldLook();
            look.Step(new Vector2(90f, 0f), Dt);
            Assert.IsFalse(look.IsLookHeld);
            Assert.AreEqual(Mathf.Repeat(yaw + 90f, 360f), ember.Root.eulerAngles.y, 1e-3f, "free again after revive");
        }

        // ---- 기준점 요청(ThirdPersonZoomView) ----

        [Test]
        public void Focus_WallBehind_LooksDownFromAboveInstead_InFrontOfTheWall()
        {
            var ember = NewEmber(Vector3.zero, true);
            var unit = Bind(ember);
            Down(unit);
            var focus = ember.Downed.Focus;
            var wall = new GameObject("Wall").AddComponent<BoxCollider>();
            created.Add(wall.gameObject);
            wall.size = new Vector3(10f, 10f, 0.2f);
            wall.transform.position = focus + ember.Root.forward * -1f;
            wall.transform.rotation = ember.Root.rotation;
            Physics.SyncTransforms();

            ember.Ragdoll.Settle(10f); // 굳혀 골반이 시험 중에 움직이지 않게 한다.
            for (var i = 0; i < 60; i++)
            {
                Frame(ember);
            }

            focus = ember.Downed.Focus;
            var view = ember.Rig.ViewCamera.transform;
            Assert.IsTrue(ember.Rig.IsThirdPerson, "does not fold back to first person");
            var behind = Vector3.Dot(view.position - focus, -ember.Root.forward);
            Assert.Less(behind, 1f - 0.1f - ember.Downed.Settings.collisionRadius + 1e-3f, "in front of the wall face");
            Assert.GreaterOrEqual(Vector3.Distance(view.position, focus), ember.Downed.Settings.bodyFadeEnd - 1e-3f,
                "raised above instead of hugging the body");
            Assert.Greater(Vector3.Angle(-view.forward, Vector3.ProjectOnPlane(-view.forward, Vector3.up)),
                Vector3.Angle(ember.Downed.Settings.Offset, Vector3.ProjectOnPlane(ember.Downed.Settings.Offset, Vector3.up)) + 1f,
                "steeper than the usual pose");
            Assert.Less(Vector3.Angle(view.forward, focus - view.position), 0.5f, "still looks at the body");
            Assert.AreEqual(1f, ember.Zoom.BodyFadeValue, "body stays visible");
        }

        // ---- 궤도(#268) ----

        [Test]
        public void HeldLook_KeepsTheDiscardedInputOnce_OnlyWhileHeld()
        {
            var ember = NewEmber(Vector3.zero, true);
            var look = ember.Root.GetComponent<PlayerLook>();
            look.HoldLook(ember.Root.forward, 0f, false);
            look.Step(new Vector2(4f, -2f), Dt);
            Assert.AreEqual(new Vector2(4f, -2f), look.TakeHeldLook());
            Assert.AreEqual(Vector2.zero, look.TakeHeldLook(), "taken once");

            look.HoldLook(ember.Root.forward, 0f, false);
            look.Step(new Vector2(1f, 1f), Dt);
            look.Step(new Vector2(3f, 0f), Dt); // 고정이 풀린 프레임: 시점을 돌리고 남기지 않는다.
            Assert.AreEqual(Vector2.zero, look.TakeHeldLook(), "nothing kept when not held");
        }

        [Test]
        public void Orbit_MouseTurnsTheCameraAroundTheBody_RootAndLookDoNotTurn()
        {
            var ember = NewEmber(Vector3.zero, true);
            var unit = Bind(ember);
            var look = ember.Root.GetComponent<PlayerLook>();
            Down(unit);
            ember.Ragdoll.Settle(10f);
            ember.Downed.HoldLook();
            for (var i = 0; i < 60; i++)
            {
                LookFrame(ember, look, Vector2.zero);
            }

            Assert.IsFalse(ember.Zoom.IsOrbiting, "no orbit until the mouse moves");
            var rotation = ember.Root.rotation;
            var pitch = look.Pitch;
            var focus = ember.Downed.Focus;
            var full = ember.Downed.Settings.Offset.magnitude;
            var view = ember.Rig.ViewCamera.transform;
            var start = view.position - focus;
            var previous = view.position;

            // 오른쪽으로 90도(3도씩 30프레임).
            for (var i = 0; i < 30; i++)
            {
                LookFrame(ember, look, new Vector2(3f, 0f));
                Assert.Less(Vector3.Distance(previous, view.position), 0.3f, "no jump, frame " + i);
                previous = view.position;
            }

            Assert.IsTrue(ember.Zoom.IsOrbiting);
            Assert.Less(Quaternion.Angle(rotation, ember.Root.rotation), 1e-3f, "the player does not turn");
            Assert.AreEqual(pitch, look.Pitch, 1e-4f, "the first-person pitch does not change");
            var now = view.position - focus;
            Assert.AreEqual(90f, Vector3.SignedAngle(Vector3.ProjectOnPlane(start, Vector3.up), Vector3.ProjectOnPlane(now, Vector3.up), Vector3.up), 0.5f,
                "mouse right turns the camera around the body like turning right");
            Assert.AreEqual(full, now.magnitude, 1e-3f, "same distance around the body");
            Assert.Less(Vector3.Angle(view.forward, -now), 0.5f, "still looks at the body");

            // 한 바퀴 더 돌아도 루트는 그대로다.
            for (var i = 0; i < 120; i++)
            {
                LookFrame(ember, look, new Vector2(3f, 0f));
            }

            Assert.Less(Quaternion.Angle(rotation, ember.Root.rotation), 1e-3f);
            Assert.AreEqual(full, (view.position - focus).magnitude, 1e-3f);
        }

        [Test]
        public void Orbit_PitchStaysInTheInspectorRange()
        {
            var ember = NewEmber(Vector3.zero, true);
            var unit = Bind(ember);
            var look = ember.Root.GetComponent<PlayerLook>();
            Down(unit);
            ember.Ragdoll.Settle(10f);
            ember.Downed.HoldLook();
            for (var i = 0; i < 60; i++)
            {
                LookFrame(ember, look, Vector2.zero);
            }

            var range = ember.Downed.OrbitPitchRange;
            var view = ember.Rig.ViewCamera.transform;
            float Elevation() => Mathf.Asin(Mathf.Clamp((view.position - ember.Downed.Focus).normalized.y, -1f, 1f)) * Mathf.Rad2Deg;

            var before = Elevation();
            LookFrame(ember, look, new Vector2(0f, -5f));
            Assert.AreEqual(before + 5f, Elevation(), 0.1f, "mouse down raises the camera (looks further down), like the usual look");

            for (var i = 0; i < 30; i++)
            {
                LookFrame(ember, look, new Vector2(0f, -20f));
            }

            Assert.AreEqual(range.y, Elevation(), 0.1f, "stops at the top limit, not over the body");
            Assert.Less(Vector3.Angle(view.forward, ember.Downed.Focus - view.position), 0.5f);

            for (var i = 0; i < 30; i++)
            {
                LookFrame(ember, look, new Vector2(0f, 20f));
            }

            Assert.AreEqual(range.x, Elevation(), 0.1f, "stops at the bottom limit, above the floor");
            Assert.Greater(range.x, 0f);
            Assert.Less(range.y, 90f);
        }

        [Test]
        public void Orbit_ReviveReturnsToFirstPersonWithTheLookFromBeforeDowned()
        {
            var ember = NewEmber(Vector3.zero, true);
            var unit = Bind(ember);
            var look = ember.Root.GetComponent<PlayerLook>();
            look.Step(new Vector2(37f, 12f), Dt); // 쓰러지기 전에 둘러본 시점.
            Frame(ember);
            var yaw = ember.Root.eulerAngles.y;
            var pitch = look.Pitch;
            var eyeForward = ember.Camera.transform.forward;

            Down(unit);
            Frame(ember);
            ember.Downed.HoldLook();
            for (var i = 0; i < 90; i++)
            {
                LookFrame(ember, look, new Vector2(5f, i < 45 ? -2f : 1f));
            }

            Assert.IsTrue(ember.Zoom.IsOrbiting);
            unit.Revive(unit.Position, 100);
            LookFrame(ember, look, new Vector2(5f, 1f)); // 부활 프레임: 아직 고정된 입력은 버려진다.
            Assert.IsFalse(ember.Rig.IsThirdPerson, "first person on the revive frame");
            Assert.IsFalse(ember.Zoom.IsOrbiting);
            Assert.AreEqual(yaw, ember.Root.eulerAngles.y, 1e-3f, "the orbit does not carry into the look");
            Assert.AreEqual(pitch, look.Pitch, 1e-4f);
            Assert.Less(Vector3.Angle(eyeForward, ember.Camera.transform.forward), 1e-2f);

            LookFrame(ember, look, new Vector2(10f, 0f));
            Assert.IsFalse(look.IsLookHeld);
            Assert.AreEqual(Mathf.Repeat(yaw + 10f, 360f), ember.Root.eulerAngles.y, 1e-3f, "the look works again");
        }

        [Test]
        public void Orbit_TurningIntoAWall_PullsInFrontOfItAlongTheChosenDirection()
        {
            var ember = NewEmber(Vector3.zero, true);
            var unit = Bind(ember);
            var look = ember.Root.GetComponent<PlayerLook>();
            Down(unit);
            ember.Ragdoll.Settle(10f);
            var focus = ember.Downed.Focus;
            // 카메라를 오른쪽으로 90도 돌리면 가는 쪽(몸의 왼쪽) 1m에 벽.
            var wall = new GameObject("Wall").AddComponent<BoxCollider>();
            created.Add(wall.gameObject);
            wall.size = new Vector3(0.2f, 10f, 10f);
            wall.transform.position = focus - ember.Root.right * 1f;
            wall.transform.rotation = ember.Root.rotation;
            Physics.SyncTransforms();

            ember.Downed.HoldLook();
            for (var i = 0; i < 60; i++)
            {
                LookFrame(ember, look, Vector2.zero);
            }

            var view = ember.Rig.ViewCamera.transform;
            Assert.AreEqual(ember.Downed.Settings.Offset.magnitude, Vector3.Distance(view.position, focus), 1e-3f, "behind is clear");
            var previous = view.position;
            for (var i = 0; i < 30; i++)
            {
                LookFrame(ember, look, new Vector2(3f, 0f));
                // 벽면을 비스듬히 스치기 시작할 때는 당기는 거리가 각도보다 빨리 줄어(벽면까지의 거리 / sin) 한 프레임에 조금 더 움직인다.
                Assert.Less(Vector3.Distance(previous, view.position), 0.45f, "no jump, frame " + i);
                previous = view.position;
            }

            var offset = view.position - focus;
            Assert.Less(Vector3.Angle(Vector3.ProjectOnPlane(offset, Vector3.up), -ember.Root.right), 1f, "keeps the chosen direction, does not turn away");
            Assert.Less(Vector3.Dot(offset, -ember.Root.right), 1f - 0.1f - ember.Downed.Settings.collisionRadius + 1e-3f, "in front of the wall face");
            Assert.Less(Vector3.Angle(view.forward, -offset), 0.5f, "still looks at the body");
            Assert.IsTrue(ember.Rig.IsThirdPerson);
        }

        [Test]
        public void Orbit_StartingFromTheAutoPickedDirection_DoesNotJump()
        {
            // 뒤가 벽이라 자동으로 위로 세운 방향에서 마우스를 움직이면 그 자리에서 이어 돈다.
            var ember = NewEmber(Vector3.zero, true);
            var unit = Bind(ember);
            var look = ember.Root.GetComponent<PlayerLook>();
            Down(unit);
            ember.Ragdoll.Settle(10f);
            var focus = ember.Downed.Focus;
            var wall = new GameObject("Wall").AddComponent<BoxCollider>();
            created.Add(wall.gameObject);
            wall.size = new Vector3(10f, 10f, 0.2f);
            wall.transform.position = focus + ember.Root.forward * -1f;
            wall.transform.rotation = ember.Root.rotation;
            Physics.SyncTransforms();

            ember.Downed.HoldLook();
            for (var i = 0; i < 60; i++)
            {
                LookFrame(ember, look, Vector2.zero);
            }

            var view = ember.Rig.ViewCamera.transform;
            var before = view.position;
            LookFrame(ember, look, new Vector2(1f, 0f));
            Assert.IsTrue(ember.Zoom.IsOrbiting);
            Assert.Less(Vector3.Distance(before, view.position), 0.1f, "continues from where the camera was");
            LookFrame(ember, look, new Vector2(0f, 1f)); // 1도 내리면 벽에 조금 더 당겨진다.
            Assert.Less(Vector3.Distance(before, view.position), 0.3f);
            Assert.Less(Vector3.Angle(view.forward, focus - view.position), 0.5f);
        }

        // ---- 도우미 ----

        // 한 프레임: 시점(Update, 앞 프레임의 고정 요청을 쓴다) → 쓰러진 시점(LateUpdate: 다음 프레임 고정 요청, 3인칭 요청) → 줌 → rig.
        private static void LookFrame(Ember ember, PlayerLook look, Vector2 lookDegrees)
        {
            look.Step(lookDegrees, Dt);
            ember.Downed.HoldLook();
            Frame(ember);
        }

        private Ember NewEmber(Vector3 offset, bool local)
        {
            var instance = Object.Instantiate(Prefab, Away + offset, Quaternion.identity);
            created.Add(instance);
            instance.GetComponent<PlayerLocality>().IsLocalPlayer = local;
            var ragdoll = instance.GetComponent<CharacterRagdoll>();
            ragdoll.Initialize(); // 에디트 모드에서는 Awake가 불리지 않는다.
            Physics.SyncTransforms();
            return new Ember
            {
                Root = instance.transform,
                Ragdoll = ragdoll,
                Downed = instance.GetComponent<DownedThirdPersonView>(),
                Zoom = instance.GetComponent<ThirdPersonZoomView>(),
                Rig = instance.GetComponent<ThirdPersonViewRig>(),
                Camera = instance.GetComponent<ThirdPersonViewRig>().FirstPersonCamera,
            };
        }

        private Unit Bind(Ember ember)
        {
            var definition = new UnitDefinition(100, false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            var unit = registry.Create(definition, Team.Player, ember.Root.position.ToNumerics());
            ember.Root.GetComponent<UnitLink>().Bind(unit);
            return unit;
        }

        private static void Down(Unit unit)
        {
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.TerrainDevice));
        }

        private static void Frame(Ember ember)
        {
            ember.Downed.Step();
            ember.Zoom.Step(Dt);
            ember.Rig.Apply();
        }

        private sealed class Ember
        {
            public Transform Root;
            public CharacterRagdoll Ragdoll;
            public DownedThirdPersonView Downed;
            public ThirdPersonZoomView Zoom;
            public ThirdPersonViewRig Rig;
            public Camera Camera;
        }
    }
}
