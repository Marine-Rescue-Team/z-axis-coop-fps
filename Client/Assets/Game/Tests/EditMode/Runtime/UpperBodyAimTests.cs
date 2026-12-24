using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Runtime.Tests
{
    // 상체 조준 보정(#300): 계산(UpperBodyAimPose)과 뼈에 옮기는 일(UpperBodyAim). 실제 애니메이션에서의 총구 방향은 UpperBodyAimPlayTests.
    public class UpperBodyAimTests
    {
        private const string PrefabPath = "Assets/Game/Prefabs/EmberPlayer.prefab";
        private static readonly UpperBodyAimSettings Settings = UpperBodyAimSettings.Default;
        private readonly List<GameObject> created = new List<GameObject>();

        private System.Func<bool> hasGraphics;

        // 그래픽이 없는 실행(-nographics)에서도 보정을 붙여 본다.
        [SetUp]
        public void SetUp()
        {
            hasGraphics = CharacterAnimationDriver.HasGraphics;
            CharacterAnimationDriver.HasGraphics = () => true;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var gameObject in created)
            {
                Object.DestroyImmediate(gameObject);
            }

            created.Clear();
            CharacterAnimationDriver.HasGraphics = hasGraphics;
        }

        private static float Yaw(Quaternion rotation)
        {
            var forward = rotation * Vector3.forward;
            return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }

        private static Quaternion Turn(float yaw) => Quaternion.AngleAxis(yaw, Vector3.up);

        // 걷는 방향이 바뀌지 않고 있을 때의 자세. 두 팔의 몫이 다 넘어간 뒤다.
        private static UpperBodyAimPose Solve(in UpperBodyAimSettings settings, Quaternion hipTurn, float fire, float reload,
            float hornCall, float pitch, float weight) =>
            UpperBodyAimPose.Solve(settings, hipTurn, fire, reload, hornCall, pitch, UpperBodyAimPose.ArmShare(settings, hipTurn), weight);

        [TestCase(-76f)]
        [TestCase(0f)]
        [TestCase(76f)]
        public void Fire_PointsTheGunForward_WhateverTheHipTurn(float hipYaw)
        {
            var pose = Solve(Settings, Turn(hipYaw), 1f, 0f, 0f, 0f, 1f);
            // 보정 전 총구는 골반을 따라 돈다: 골반이 stanceHipYaw일 때 stanceGunYaw.
            var gun = Turn(hipYaw - Settings.stanceHipYaw + Settings.stanceGunYaw);
            Assert.That(Yaw(pose.Pitch * pose.Arms * pose.Twist * gun), Is.EqualTo(0f).Within(0.1f));
            // 머리는 총을 맞추려고 더 돌린 만큼을 되돌려 클립의 방향을 본다.
            var head = Turn(hipYaw - Settings.stanceHipYaw);
            Assert.That(Yaw(pose.Neck * pose.Pitch * pose.Twist * head), Is.EqualTo(0f).Within(0.1f));
        }

        [Test]
        public void Reload_OnlyUndoesTheHipTurn_AlsoWhileFireFadesUnderIt()
        {
            foreach (var fire in new[] { 0f, 0.5f, 1f })
            {
                var pose = Solve(Settings, Turn(-70f), fire, 1f, 0f, 0f, 1f);
                Assert.That(Yaw(pose.Twist), Is.EqualTo(70f + Settings.stanceHipYaw).Within(0.1f));
            }
        }

        // 총구를 맞추는 각도는 왼쪽으로 많이 틀었을 때만 팔이 맡는다. 제자리와 오른쪽에서는 전처럼 상체가 돈다.
        [TestCase(5f, 0f)]
        [TestCase(76f, 0f)]
        [TestCase(-15f, 0f)]
        [TestCase(-56f, 1f)]
        [TestCase(-76f, 1f)]
        public void Fire_TurnsTheArmsInsteadOfTheChest_OnlyWhenTurnedFarLeft(float hipYaw, float share)
        {
            var pose = Solve(Settings, Turn(hipYaw), 1f, 0f, 0f, 0f, 1f);
            Assert.That(Yaw(pose.Arms), Is.EqualTo(-Settings.stanceGunYaw * share).Within(0.1f));
            var other = Solve(Settings, Turn(hipYaw), 1f, 1f, 0f, 0f, 1f);
            Assert.That(Yaw(other.Arms), Is.EqualTo(0f).Within(0.01f), "재장전은 총구를 맞추지 않는다");
        }

        // 골반이 나눠 맡아도(hipShare) 가슴과 머리가 향하는 방향은 같다.
        [Test]
        public void HipShare_TakesPartOfTheUntwist_WithoutMovingTheChestOrTheHead()
        {
            var spineOnly = Settings;
            spineOnly.hipShare = 0f;
            foreach (var hipYaw in new[] { -76f, -40f, 5f, 76f })
            {
                foreach (var (fire, reload, hornCall) in new[] { (1f, 0f, 0f), (1f, 0.5f, 0f), (0f, 1f, 0f), (1f, 0f, 0.5f), (0f, 0f, 1f) })
                {
                    var pose = Solve(Settings, Turn(hipYaw), fire, reload, hornCall, 20f, 1f);
                    var before = Solve(spineOnly, Turn(hipYaw), fire, reload, hornCall, 20f, 1f);
                    var name = hipYaw + " " + fire + " " + reload + " " + hornCall;
                    Assert.That(Quaternion.Angle(pose.SpineTwist * pose.Hip, before.SpineTwist), Is.LessThan(0.1f), name);
                    Assert.That(Quaternion.Angle(pose.Neck, before.Neck), Is.LessThan(0.1f), name);
                    Assert.That(Quaternion.Angle(before.Hip, Quaternion.identity), Is.LessThan(0.01f), name);
                    Assert.That(Yaw(pose.Hip), Is.EqualTo(Settings.hipShare * (Settings.stanceHipYaw - hipYaw)).Within(0.1f), name);
                }

                // 걷기만 할 때도 골반은 같은 만큼 돌고, 가슴은 클립 그대로다.
                var walk = Solve(Settings, Turn(hipYaw), 0f, 0f, 0f, 0f, 1f);
                Assert.That(Yaw(walk.Hip), Is.EqualTo(Settings.hipShare * (Settings.stanceHipYaw - hipYaw)).Within(0.1f), "걷기 " + hipYaw);
                Assert.That(Quaternion.Angle(walk.SpineTwist * walk.Hip, Quaternion.identity), Is.LessThan(0.1f), "걷기 " + hipYaw);
            }
        }

        [Test]
        public void HornCall_UndoesTheHipYaw_AndKeepsTheStandingPose()
        {
            foreach (var (fire, reload) in new[] { (0f, 0f), (1f, 0f), (0.5f, 1f) })
            {
                var walking = Solve(Settings, Turn(-70f), fire, reload, 1f, 0f, 1f);
                Assert.That(Yaw(walking.Twist), Is.EqualTo(70f + Settings.stanceHipYaw).Within(0.1f));
                // 제자리(앉으면 골반이 앞으로 조금 기운다)에서는 호령 클립 그대로다.
                var inPlace = Turn(Settings.stanceHipYaw) * Quaternion.AngleAxis(6f, Vector3.right);
                var standing = Solve(Settings, inPlace, fire, reload, 1f, 0f, 1f);
                Assert.That(Quaternion.Angle(standing.Twist, Quaternion.identity), Is.LessThan(0.1f));
                Assert.That(Quaternion.Angle(standing.Neck, Quaternion.identity), Is.LessThan(0.1f));
            }
        }

        [Test]
        public void HornCall_FadesInAndOutOfTheLayersBelow_WithoutAStep()
        {
            foreach (var (fire, reload) in new[] { (0f, 0f), (1f, 0f), (0f, 1f) })
            {
                UpperBodyAimPose At(float hornCall) => Solve(Settings, Turn(-70f), fire, reload, hornCall, 0f, 1f);
                for (var horn = 0f; horn < 1f; horn += 0.01f)
                {
                    Assert.That(Quaternion.Angle(At(horn).Twist, At(horn + 0.01f).Twist), Is.LessThan(1f), fire + " " + reload + " " + horn);
                }
            }
        }

        [Test]
        public void WithoutUpperLayers_OnlyPitches()
        {
            var pose = Solve(Settings, Turn(-70f), 0f, 0f, 0f, 20f, 1f);
            Assert.That(Quaternion.Angle(pose.Twist, Quaternion.identity), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(pose.Pitch, Quaternion.AngleAxis(20f, Vector3.right)), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(pose.Neck, Quaternion.identity), Is.LessThan(0.01f));
        }

        [Test]
        public void ZeroWeight_ChangesNothing()
        {
            var pose = Solve(Settings, Turn(-70f), 1f, 0.5f, 0.5f, 60f, 0f);
            foreach (var turn in new[] { pose.Hip, pose.Twist, pose.Pitch, pose.Neck, pose.Arms })
            {
                Assert.That(Quaternion.Angle(turn, Quaternion.identity), Is.LessThan(0.01f));
            }
        }

        [Test]
        public void SpinePitch_FollowsSmallAngles_ThenEasesToTheLimit_WithoutAStep()
        {
            foreach (var look in new[] { -30f, -10f, 0f, 10f, 30f })
            {
                Assert.That(UpperBodyAimPose.SpinePitch(Settings, look), Is.EqualTo(look).Within(1e-4f));
            }

            Assert.That(UpperBodyAimPose.SpinePitch(Settings, -90f), Is.InRange(-Settings.maxSpineUp, -0.9f * Settings.maxSpineUp));
            Assert.That(UpperBodyAimPose.SpinePitch(Settings, 90f), Is.InRange(0.9f * Settings.maxSpineDown, Settings.maxSpineDown));
            for (var look = -90f; look < 90f; look += 1f)
            {
                var step = UpperBodyAimPose.SpinePitch(Settings, look + 1f) - UpperBodyAimPose.SpinePitch(Settings, look);
                Assert.That(step, Is.InRange(0f, 1.001f), "" + look);
            }
        }

        [Test]
        public void Shares_AddUpToOne()
        {
            Assert.That(Settings.twistShare.x + Settings.twistShare.y + Settings.twistShare.z, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(Settings.pitchShare.x + Settings.pitchShare.y + Settings.pitchShare.z, Is.EqualTo(1f).Within(1e-5f));
        }

        // 상체 클립의 골반 각도를 적은 값(stanceHipYaw)이 클립과 어긋나면 실패한다. 클립을 바꾸면 함께 고친다.
        [Test]
        public void StanceHipYaw_MatchesTheUpperBodyClips()
        {
            var driver = NewEmber();
            var root = driver.Animator.transform;
            var hip = Bone(driver, "CC_Base_Hip");
            var rest = Quaternion.Inverse(root.rotation) * hip.rotation;
            foreach (var name in new[] { "Ember_IdleFire", "Ember_Reload" })
            {
                driver.Animator.runtimeAnimatorController.animationClips.First(c => c.name == name).SampleAnimation(root.gameObject, 0f);
                var turned = Quaternion.Inverse(root.rotation) * hip.rotation * Quaternion.Inverse(rest);
                Assert.That(Yaw(turned), Is.EqualTo(Settings.stanceHipYaw).Within(1.5f), name);
            }
        }

        private CharacterAnimationDriver NewEmber()
        {
            var ember = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            created.Add(ember);
            var driver = ember.GetComponent<CharacterAnimationDriver>();
            Invoke(driver, "Awake");
            return driver;
        }

        private static void Invoke(object target, string method) =>
            target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);

        private static Transform Bone(CharacterAnimationDriver driver, string name) =>
            driver.Animator.GetComponentsInChildren<Transform>(true).First(bone => bone.name == name);

        [Test]
        public void ReceivedPitch_TiltsTheChest_AndDoesNotPileUpWhenThePoseIsNotRewritten()
        {
            var driver = NewEmber();
            var aim = driver.GetComponent<UpperBodyAim>();
            var bones = driver.Animator.GetComponentsInChildren<Transform>(true);
            var clip = bones.Select(bone => bone.localRotation).ToArray();
            var chest = Bone(driver, "CC_Base_Spine02");
            var before = chest.rotation;
            driver.SetRemotePose(true, false, 30f);

            aim.Apply(1f);
            var tilted = chest.rotation;
            Assert.That(Quaternion.Angle(tilted * Quaternion.Inverse(before), Quaternion.AngleAxis(30f, Vector3.right)), Is.LessThan(0.1f));

            aim.Apply(1f);
            Assert.That(Quaternion.Angle(chest.rotation, tilted), Is.LessThan(0.01f), "애니메이터가 다시 쓰지 않은 프레임");

            for (var i = 0; i < bones.Length; i++)
            {
                bones[i].localRotation = clip[i];
            }

            aim.Apply(1f);
            Assert.That(Quaternion.Angle(chest.rotation, tilted), Is.LessThan(0.01f), "애니메이터가 다시 쓴 프레임");
        }

        // 프리팹에 적힌 값이 있으면 새로 생긴 칸이 0으로 남지 않았는지 본다.
        [Test]
        public void Prefab_UsesTheDefaultSettings()
        {
            Assert.That(NewEmber().AimSettings, Is.EqualTo(Settings));
        }

        // 옆걸음 자세에서 한 층의 무게만 1로 두고(빈 이름이면 걷기만) 보정한다. before는 보정하기 전의 자세를 잰다.
        private CharacterAnimationDriver NewStrafingEmber(string clip, string layerWeight, float hipShare, float pitch = 0f,
            System.Action<CharacterAnimationDriver> before = null)
        {
            var driver = NewEmber();
            var settings = Settings;
            settings.hipShare = hipShare;
            typeof(CharacterAnimationDriver).GetField("aim", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(driver, settings);
            if (layerWeight != "")
            {
                typeof(CharacterAnimationState).GetProperty(layerWeight).SetValue(driver.State, 1f);
            }

            driver.SetRemotePose(true, false, pitch);
            driver.Animator.runtimeAnimatorController.animationClips.First(c => c.name == clip).SampleAnimation(driver.Animator.gameObject, 0.3f);
            before?.Invoke(driver);
            driver.GetComponent<UpperBodyAim>().Apply(1f);
            return driver;
        }

        private static readonly string[] Sides = { "CC_Base_L_", "CC_Base_R_" };

        // 무릎이 고관절과 발목을 잇는 선에서 튀어나온 방향.
        private static Vector3 KneeOut(CharacterAnimationDriver driver, string side)
        {
            var thigh = Bone(driver, side + "Thigh").position;
            return Vector3.ProjectOnPlane(Bone(driver, side + "Calf").position - thigh, Bone(driver, side + "Foot").position - thigh);
        }

        [Test]
        public void HipTurnsForward_WhileTheAnklesStay_AndTheKneesAndToesFollowPartly(
            [Values("Ember_Left", "Ember_Right", "Ember_CrouchLeft", "Ember_CrouchRight")] string clip,
            [Values("", "FireWeight", "ReloadWeight", "HornCallWeight")] string layerWeight)
        {
            var spineOnly = NewStrafingEmber(clip, layerWeight, 0f);
            var clipHip = Quaternion.identity;
            var ankles = new Vector3[2];
            var toes = new Quaternion[2];
            var knees = new Vector3[2];
            var driver = NewStrafingEmber(clip, layerWeight, Settings.hipShare, before: ember =>
            {
                clipHip = Bone(ember, "CC_Base_Hip").rotation;
                for (var i = 0; i < 2; i++)
                {
                    ankles[i] = Bone(ember, Sides[i] + "Foot").position;
                    toes[i] = Bone(ember, Sides[i] + "Foot").rotation;
                    knees[i] = KneeOut(ember, Sides[i]);
                }
            });
            foreach (var name in new[] { "CC_Base_Spine02", "CC_Base_Head", "Muzzle" })
            {
                Assert.That(Quaternion.Angle(Bone(driver, name).rotation, Bone(spineOnly, name).rotation), Is.LessThan(0.2f), name);
            }

            var turn = Yaw(Bone(driver, "CC_Base_Hip").rotation * Quaternion.Inverse(clipHip));
            Assert.That(Mathf.Abs(turn), Is.GreaterThan(30f));
            for (var i = 0; i < 2; i++)
            {
                var foot = Bone(driver, Sides[i] + "Foot");
                // 보폭 끝에서는 다리가 다 닿지 않아 조금 끌려온다.
                Assert.That((foot.position - ankles[i]).magnitude, Is.LessThan(0.06f), Sides[i]);
                Assert.That(Quaternion.Angle(foot.rotation * Quaternion.Inverse(toes[i]), Turn(turn * Settings.footFollow)), Is.LessThan(0.5f), Sides[i]);
                var knee = KneeOut(driver, Sides[i]);
                Assert.That(Vector3.Angle(knee, Turn(turn * Settings.kneeFollow) * knees[i]), Is.LessThan(60f), Sides[i] + "무릎이 뒤집히지 않는다");
            }
        }

        // 왼쪽으로 걸으며 쏠 때 팔이 총구를 맞춘다. 위아래를 봐도 두 손은 총을 쥔 자리 그대로이고 총구는 상체가 맞출 때와 같은 곳을 향한다.
        [Test]
        public void ArmsAimTheGun_AndKeepTheGrip_WhateverThePitch([Values(-80f, -50f, 0f, 50f, 80f)] float pitch,
            [Values("Ember_Left", "Ember_CrouchLeft")] string clip)
        {
            (Vector3, Quaternion) Grip(CharacterAnimationDriver ember)
            {
                var left = Bone(ember, "CC_Base_L_Hand");
                var right = Bone(ember, "CC_Base_R_Hand");
                return (right.InverseTransformPoint(left.position), Quaternion.Inverse(right.rotation) * left.rotation);
            }

            var grip = (Vector3.zero, Quaternion.identity);
            var chest = Quaternion.identity;
            var gun = Quaternion.identity;
            var driver = NewStrafingEmber(clip, "FireWeight", Settings.hipShare, pitch, ember =>
            {
                grip = Grip(ember);
                chest = Bone(ember, "CC_Base_Spine02").rotation;
                gun = Bone(ember, "Muzzle").rotation;
            });
            var after = Grip(driver);
            Assert.That((after.Item1 - grip.Item1).magnitude, Is.LessThan(0.005f));
            Assert.That(Quaternion.Angle(after.Item2, grip.Item2), Is.LessThan(0.5f));
            // 상체와 총이 한 덩어리로 돌 때보다 총이 더 돌고(앉아 걸을 때는 골반이 덜 틀려 몫이 조금 작다), 그 축은 숙인 가슴의 수직축이다.
            var together = Bone(driver, "CC_Base_Spine02").rotation * Quaternion.Inverse(chest) * gun;
            (Bone(driver, "Muzzle").rotation * Quaternion.Inverse(together)).ToAngleAxis(out var angle, out var axis);
            Assert.That(angle, Is.InRange(-Settings.stanceGunYaw * 0.7f, -Settings.stanceGunYaw + 0.1f));
            var chestUp = Quaternion.AngleAxis(UpperBodyAimPose.SpinePitch(Settings, pitch), Vector3.right) * Vector3.up;
            Assert.That(Vector3.Angle(axis, chestUp), Is.LessThan(1f));
        }

        // 걷는 방향이 한 프레임에 뒤집혀도 가슴이 튀지 않고 조금 뒤에 자리를 잡는다. 총구는 그동안에도 같은 곳을 향한다.
        [Test]
        public void ReversingTheStride_MovesTheChestGradually_WhileFiring()
        {
            var driver = NewStrafingEmber("Ember_Right", "FireWeight", Settings.hipShare);
            var settled = NewStrafingEmber("Ember_Left", "FireWeight", Settings.hipShare);
            var clip = driver.Animator.runtimeAnimatorController.animationClips.First(c => c.name == "Ember_Left");
            var chest = Bone(driver, "CC_Base_Spine02");
            var clipHip = Vector3.zero;
            var last = chest.rotation;
            var offset = Vector3.zero;
            for (var i = 0; i < 30; i++)
            {
                clip.SampleAnimation(driver.Animator.gameObject, 0.3f);
                clipHip = Bone(driver, "CC_Base_Hip").position;
                driver.GetComponent<UpperBodyAim>().Apply(1f / 60f);
                var moved = Bone(driver, "CC_Base_Hip").position - clipHip;
                if (i > 0)
                {
                    // 첫 프레임은 클립 자체가 바뀐다.
                    Assert.That(Quaternion.Angle(chest.rotation, last), Is.LessThan(2f), i + "프레임");
                    Assert.That((moved - offset).magnitude, Is.LessThan(Settings.hipMoveSpeed / 60f + 0.001f), i + "프레임");
                }

                Assert.That(Quaternion.Angle(Bone(driver, "Muzzle").rotation, Bone(settled, "Muzzle").rotation), Is.LessThan(0.5f), i + "프레임");
                last = chest.rotation;
                offset = moved;
            }

            AssertSamePose(driver, Pose(settled), "자리를 잡은 뒤");
        }

        [Test]
        public void WholeBody_DoesNotPileUp_AndComesBackWhenTheClipIsRewritten([Values("", "FireWeight", "HornCallWeight")] string layerWeight)
        {
            var driver = NewStrafingEmber("Ember_Left", layerWeight, Settings.hipShare, 30f);
            var aim = driver.GetComponent<UpperBodyAim>();
            var once = Pose(driver);
            for (var i = 0; i < 5; i++)
            {
                aim.Apply(0.02f);
            }

            AssertSamePose(driver, once, "애니메이터가 다시 쓰지 않은 프레임");
            for (var i = 0; i < 3; i++)
            {
                driver.Animator.runtimeAnimatorController.animationClips.First(c => c.name == "Ember_Left").SampleAnimation(driver.Animator.gameObject, 0.3f);
                aim.Apply(0.02f);
                AssertSamePose(driver, once, "애니메이터가 다시 쓴 프레임");
            }

            // 골반의 자리는 그대로 두고 회전만 다시 쓴 프레임에도 골반이 더 옮겨 가지 않는다.
            var hip = Bone(driver, "CC_Base_Hip");
            var kept = hip.localPosition;
            driver.Animator.runtimeAnimatorController.animationClips.First(c => c.name == "Ember_Left").SampleAnimation(driver.Animator.gameObject, 0.3f);
            hip.localPosition = kept;
            aim.Apply(0.02f);
            AssertSamePose(driver, once, "회전만 다시 쓴 프레임");
        }

        private static (Vector3, Quaternion)[] Pose(CharacterAnimationDriver driver) =>
            driver.Animator.GetComponentsInChildren<Transform>(true).Select(bone => (bone.localPosition, bone.localRotation)).ToArray();

        private static void AssertSamePose(CharacterAnimationDriver driver, (Vector3, Quaternion)[] expected, string when)
        {
            var bones = driver.Animator.GetComponentsInChildren<Transform>(true);
            for (var i = 0; i < bones.Length; i++)
            {
                Assert.That((bones[i].localPosition - expected[i].Item1).magnitude, Is.LessThan(1e-4f), bones[i].name + " 자리, " + when);
                Assert.That(Quaternion.Angle(bones[i].localRotation, expected[i].Item2), Is.LessThan(0.1f), bones[i].name + " 회전, " + when);
            }
        }

        [Test]
        public void AnimatorOff_LeavesTheBonesAlone_AndComesBackFromZero()
        {
            var driver = NewEmber();
            var aim = driver.GetComponent<UpperBodyAim>();
            var chest = Bone(driver, "CC_Base_Spine02");
            driver.SetRemotePose(true, false, 30f);
            aim.Apply(1f);
            Assert.That(aim.Weight, Is.EqualTo(1f));

            // 쓰러지면 래그돌이 애니메이터를 끄고 뼈를 움직인다.
            driver.Animator.enabled = false;
            chest.localRotation = Quaternion.Euler(10f, 20f, 30f);
            var ragdoll = chest.rotation;
            aim.Apply(1f);
            Assert.That(Quaternion.Angle(chest.rotation, ragdoll), Is.LessThan(0.01f));
            Assert.That(aim.Weight, Is.EqualTo(0f));

            driver.Animator.enabled = true;
            aim.Apply(Settings.blendInTime * 0.25f);
            Assert.That(aim.Weight, Is.EqualTo(0.25f).Within(1e-3f));
        }

        // 화면 밖이라 애니메이터가 뼈를 다시 쓰지 않는 몸: 애니메이터나 드라이버가 꺼졌다 켜지고 뼈가 앞에 쓴 자세로 돌아오면 다시 돌리지 않는다.
        [TestCase(true)]
        [TestCase(false)]
        public void SwitchedOffAndOn_WithTheWrittenPoseRestored_IsNotCorrectedTwice(bool animator)
        {
            var driver = NewEmber();
            var aim = driver.GetComponent<UpperBodyAim>();
            var chest = Bone(driver, "CC_Base_Spine02");
            driver.SetRemotePose(true, false, 80f);
            aim.Apply(1f);
            var local = chest.localRotation;
            var world = chest.rotation;
            var target = animator ? (Behaviour)driver.Animator : driver;
            for (var i = 0; i < 4; i++)
            {
                target.enabled = false;
                chest.localRotation = Quaternion.Euler(10f, 20f, 30f);
                aim.Apply(0.02f);
                chest.localRotation = local;
                target.enabled = true;
                aim.Apply(1f);
                aim.Apply(1f);
                Assert.That(Quaternion.Angle(chest.rotation, world), Is.LessThan(0.01f));
            }
        }

        // 쓰러뜨린 피해를 받으면 래그돌이 자세를 가져가기 전에 숙임을 30°까지 줄인다. 덜 숙였거나 젖힌 자세는 그대로다.
        // 호령 층은 숙임을 그 무게만큼 뺀 뒤의 각도로 본다.
        [TestCase(80f, 0f, 30f)]
        [TestCase(20f, 0f, 20f)]
        [TestCase(-60f, 0f, -60f)]
        [TestCase(80f, 0.25f, 40f)]
        [TestCase(80f, 0.75f, 80f)]
        public void DowningDamage_LeavesOnlyAShallowBend(float look, float hornCall, float left)
        {
            CharacterAnimationDriver Posed(float pitch, bool down)
            {
                var driver = NewEmber();
                driver.Animator.runtimeAnimatorController.animationClips.First(c => c.name == "Ember_Left").SampleAnimation(driver.Animator.gameObject, 0.3f);
                driver.SetRemotePose(true, false, pitch);
                typeof(CharacterAnimationState).GetProperty("HornCallWeight").SetValue(driver.State, hornCall);
                var definition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                    revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
                var unit = new UnitRegistry().Create(definition, Team.Player, System.Numerics.Vector3.Zero);
                driver.GetComponent<UnitLink>().Bind(unit);
                driver.GetComponent<UpperBodyAim>().Apply(1f);
                if (down)
                {
                    unit.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
                    Assert.That(unit.State, Is.EqualTo(UnitLifeState.Downed));
                }

                return driver;
            }

            // 옆으로 걷던 자세라 옮긴 골반과 다리도 처음부터 다시 맞춘 것과 같아야 한다.
            AssertSamePose(Posed(look, true), Pose(Posed(left, false)), "쓰러진 순간");
        }

        // 플레이 중인 엠버를 복제한 것: 보정이 이미 붙어 있고, 골반은 기본 자세가 아니다.
        [Test]
        public void CloneOfAPosedEmber_IsCorrectedLikeTheOriginal()
        {
            var driver = NewEmber();
            var clip = driver.Animator.runtimeAnimatorController.animationClips.First(c => c.name == "Ember_Left");
            clip.SampleAnimation(driver.Animator.gameObject, 0f);
            var copy = Object.Instantiate(driver.gameObject);
            created.Add(copy);
            var copyDriver = copy.GetComponent<CharacterAnimationDriver>();
            Invoke(copyDriver, "Awake");
            Assert.That(copy.GetComponents<UpperBodyAim>(), Has.Length.EqualTo(1));

            foreach (var one in new[] { driver, copyDriver })
            {
                // 쏘기 층의 무게만 1로 두고 보정한다.
                typeof(CharacterAnimationState).GetProperty("FireWeight").SetValue(one.State, 1f);
                one.GetComponent<UpperBodyAim>().Apply(1f);
            }

            Assert.That(Quaternion.Angle(Bone(copyDriver, "CC_Base_Spine02").rotation, Bone(driver, "CC_Base_Spine02").rotation),
                Is.LessThan(0.1f));
        }

        [Test]
        public void WithoutGraphics_IsNotAdded()
        {
            CharacterAnimationDriver.HasGraphics = () => false;
            Assert.That(NewEmber().GetComponent<UpperBodyAim>(), Is.Null);
        }

        [Test]
        public void LookPitch_IsReceivedForOthers_AndInvalidValuesAreDropped()
        {
            var driver = NewEmber();
            Assert.That(driver.LookPitch, Is.EqualTo(0f));
            driver.SetRemotePose(true, false, -40f);
            Assert.That(driver.LookPitch, Is.EqualTo(-40f));
            driver.SetRemotePose(true, false, float.NaN);
            Assert.That(driver.LookPitch, Is.EqualTo(0f));
        }
    }
}
