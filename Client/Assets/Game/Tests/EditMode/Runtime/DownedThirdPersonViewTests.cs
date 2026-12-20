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

        // ---- 도우미 ----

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
