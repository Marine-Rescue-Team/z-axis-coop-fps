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

        [TestCase(-76f)]
        [TestCase(0f)]
        [TestCase(76f)]
        public void Fire_PointsTheGunForward_WhateverTheHipTurn(float hipYaw)
        {
            var pose = UpperBodyAimPose.Solve(Settings, Turn(hipYaw), 1f, 0f, 0f, 0f, 1f);
            // 보정 전 총구는 골반을 따라 돈다: 골반이 stanceHipYaw일 때 stanceGunYaw.
            var gun = Turn(hipYaw - Settings.stanceHipYaw + Settings.stanceGunYaw);
            Assert.That(Yaw(pose.Pitch * pose.Twist * gun), Is.EqualTo(0f).Within(0.1f));
            // 머리는 총을 맞추려고 더 돌린 만큼을 되돌려 클립의 방향을 본다.
            var head = Turn(hipYaw - Settings.stanceHipYaw);
            Assert.That(Yaw(pose.Neck * pose.Pitch * pose.Twist * head), Is.EqualTo(0f).Within(0.1f));
        }

        [Test]
        public void Reload_OnlyUndoesTheHipTurn_AlsoWhileFireFadesUnderIt()
        {
            foreach (var fire in new[] { 0f, 0.5f, 1f })
            {
                var pose = UpperBodyAimPose.Solve(Settings, Turn(-70f), fire, 1f, 0f, 0f, 1f);
                Assert.That(Yaw(pose.Twist), Is.EqualTo(70f + Settings.stanceHipYaw).Within(0.1f));
            }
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
                    var pose = UpperBodyAimPose.Solve(Settings, Turn(hipYaw), fire, reload, hornCall, 20f, 1f);
                    var before = UpperBodyAimPose.Solve(spineOnly, Turn(hipYaw), fire, reload, hornCall, 20f, 1f);
                    var name = hipYaw + " " + fire + " " + reload + " " + hornCall;
                    Assert.That(Quaternion.Angle(pose.SpineTwist * pose.Hip, before.SpineTwist), Is.LessThan(0.1f), name);
                    Assert.That(Quaternion.Angle(pose.Neck, before.Neck), Is.LessThan(0.1f), name);
                    Assert.That(Quaternion.Angle(before.Hip, Quaternion.identity), Is.LessThan(0.01f), name);
                    Assert.That(Yaw(pose.Hip), Is.EqualTo(Settings.hipShare * (Settings.stanceHipYaw - hipYaw)).Within(0.1f), name);
                }

                Assert.That(Quaternion.Angle(UpperBodyAimPose.Solve(Settings, Turn(hipYaw), 0f, 0f, 0f, 20f, 1f).Hip, Quaternion.identity),
                    Is.LessThan(0.01f), "걷기만 할 때");
            }
        }

        [Test]
        public void HornCall_LeavesTheChestALittleTowardTheWalk_AndTheHeadLooksForward()
        {
            float Left(float untwist, out UpperBodyAimPose pose)
            {
                pose = UpperBodyAimPose.Solve(Settings, Turn(Settings.stanceHipYaw - untwist), 0f, 0f, 1f, 0f, 1f);
                return untwist - Yaw(pose.Twist);
            }

            var last = Left(-90f, out _);
            for (var untwist = -90f; untwist <= 90f; untwist += 1f)
            {
                var left = Left(untwist, out var pose);
                Assert.That(Yaw(pose.Neck * pose.Pitch * pose.Twist), Is.EqualTo(untwist).Within(0.1f), "머리 " + untwist);
                Assert.That(Mathf.Abs(left - last), Is.LessThan(1f), "건너뛰지 않는다 " + untwist);
                last = left;
                if (Mathf.Abs(untwist) <= Settings.hornCallChestFrom)
                {
                    Assert.That(left, Is.EqualTo(0f).Within(0.1f), "제자리와 앞걸음 " + untwist);
                }
                else if (Mathf.Abs(untwist) >= Settings.hornCallChestFull)
                {
                    Assert.That(left, Is.EqualTo(Mathf.Sign(untwist) * Settings.hornCallChestYaw).Within(0.1f), "" + untwist);
                }
            }
        }

        [Test]
        public void HornCall_UndoesTheHipYaw_AndKeepsTheStandingPose()
        {
            foreach (var (fire, reload) in new[] { (0f, 0f), (1f, 0f), (0.5f, 1f) })
            {
                var walking = UpperBodyAimPose.Solve(Settings, Turn(-70f), fire, reload, 1f, 0f, 1f);
                Assert.That(Yaw(walking.Twist), Is.EqualTo(70f + Settings.stanceHipYaw - Settings.hornCallChestYaw).Within(0.1f));
                // 제자리(앉으면 골반이 앞으로 조금 기운다)에서는 호령 클립 그대로다.
                var inPlace = Turn(Settings.stanceHipYaw) * Quaternion.AngleAxis(6f, Vector3.right);
                var standing = UpperBodyAimPose.Solve(Settings, inPlace, fire, reload, 1f, 0f, 1f);
                Assert.That(Quaternion.Angle(standing.Twist, Quaternion.identity), Is.LessThan(0.1f));
                Assert.That(Quaternion.Angle(standing.Neck, Quaternion.identity), Is.LessThan(0.1f));
            }
        }

        [Test]
        public void HornCall_FadesInAndOutOfTheLayersBelow_WithoutAStep()
        {
            foreach (var (fire, reload) in new[] { (0f, 0f), (1f, 0f), (0f, 1f) })
            {
                UpperBodyAimPose At(float hornCall) => UpperBodyAimPose.Solve(Settings, Turn(-70f), fire, reload, hornCall, 0f, 1f);
                for (var horn = 0f; horn < 1f; horn += 0.01f)
                {
                    Assert.That(Quaternion.Angle(At(horn).Twist, At(horn + 0.01f).Twist), Is.LessThan(1f), fire + " " + reload + " " + horn);
                }
            }
        }

        [Test]
        public void WithoutUpperLayers_OnlyPitches()
        {
            var pose = UpperBodyAimPose.Solve(Settings, Turn(-70f), 0f, 0f, 0f, 20f, 1f);
            Assert.That(Quaternion.Angle(pose.Twist, Quaternion.identity), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(pose.Pitch, Quaternion.AngleAxis(20f, Vector3.right)), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(pose.Neck, Quaternion.identity), Is.LessThan(0.01f));
        }

        [Test]
        public void ZeroWeight_ChangesNothing()
        {
            var pose = UpperBodyAimPose.Solve(Settings, Turn(-70f), 1f, 0.5f, 0.5f, 60f, 0f);
            foreach (var turn in new[] { pose.Hip, pose.Twist, pose.Pitch, pose.Neck })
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

        private static readonly string[] LegBones = { "CC_Base_L_Thigh", "CC_Base_R_Thigh", "CC_Base_L_Foot", "CC_Base_R_Foot" };

        // 옆걸음 자세에서 한 층의 무게만 1로 두고 보정한다.
        private CharacterAnimationDriver NewStrafingEmber(string clip, string layerWeight, float hipShare, out Dictionary<string, Quaternion> clipLegs,
            out Dictionary<string, Vector3> clipFeet, out Vector3 clipHip)
        {
            var driver = NewEmber();
            var settings = Settings;
            settings.hipShare = hipShare;
            typeof(CharacterAnimationDriver).GetField("aim", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(driver, settings);
            typeof(CharacterAnimationState).GetProperty(layerWeight).SetValue(driver.State, 1f);
            driver.Animator.runtimeAnimatorController.animationClips.First(c => c.name == clip).SampleAnimation(driver.Animator.gameObject, 0.3f);
            clipLegs = LegBones.ToDictionary(name => name, name => Bone(driver, name).rotation);
            clipFeet = LegBones.Skip(2).ToDictionary(name => name, name => Bone(driver, name).position);
            clipHip = Bone(driver, "CC_Base_Hip").position;
            driver.GetComponent<UpperBodyAim>().Apply(1f);
            return driver;
        }

        [Test]
        public void HipTurnsTowardTheAim_WhileTheLegsAndTheUpperBodyKeepTheirDirection([Values("Ember_Left", "Ember_Right", "Ember_CrouchLeft", "Ember_CrouchRight")] string clip,
            [Values("FireWeight", "ReloadWeight", "HornCallWeight")] string layerWeight)
        {
            var spineOnly = NewStrafingEmber(clip, layerWeight, 0f, out _, out _, out _);
            var driver = NewStrafingEmber(clip, layerWeight, Settings.hipShare, out var clipLegs, out var clipFeet, out var clipHip);
            foreach (var name in new[] { "CC_Base_Spine02", "CC_Base_Head", "Muzzle" })
            {
                Assert.That(Quaternion.Angle(Bone(driver, name).rotation, Bone(spineOnly, name).rotation), Is.LessThan(0.2f), name);
            }

            Assert.That(Quaternion.Angle(Bone(driver, "CC_Base_Hip").rotation, Bone(spineOnly, "CC_Base_Hip").rotation), Is.GreaterThan(10f));
            Assert.That((Bone(driver, "CC_Base_Hip").position - clipHip).magnitude, Is.LessThan(1e-4f));
            foreach (var leg in clipLegs)
            {
                Assert.That(Quaternion.Angle(Bone(driver, leg.Key).rotation, leg.Value), Is.LessThan(0.1f), leg.Key);
            }

            // 허벅지 관절이 골반을 따라 옮겨 간 만큼 발도 수평으로 옮겨 간다. 뜨거나 파묻히지는 않는다.
            foreach (var foot in clipFeet)
            {
                var moved = Bone(driver, foot.Key).position - foot.Value;
                Assert.That(moved.y, Is.EqualTo(0f).Within(1e-3f), foot.Key);
                Assert.That(moved.magnitude, Is.LessThan(0.13f), foot.Key);
            }
        }

        [Test]
        public void HipAndThighs_DoNotPileUp_AndComeBackWhenTheClipIsRewritten()
        {
            var driver = NewStrafingEmber("Ember_Left", "FireWeight", Settings.hipShare, out _, out _, out _);
            var aim = driver.GetComponent<UpperBodyAim>();
            var bones = driver.Animator.GetComponentsInChildren<Transform>(true);
            var once = bones.Select(bone => bone.localRotation).ToArray();
            void AssertSame(string when)
            {
                for (var i = 0; i < bones.Length; i++)
                {
                    Assert.That(Quaternion.Angle(bones[i].localRotation, once[i]), Is.LessThan(0.05f), bones[i].name + " " + when);
                }
            }

            for (var i = 0; i < 5; i++)
            {
                aim.Apply(0.02f);
            }

            AssertSame("애니메이터가 다시 쓰지 않은 프레임");
            driver.Animator.runtimeAnimatorController.animationClips.First(c => c.name == "Ember_Left").SampleAnimation(driver.Animator.gameObject, 0.3f);
            aim.Apply(0.02f);
            AssertSame("애니메이터가 다시 쓴 프레임");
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
            Quaternion Head(float pitch, bool down)
            {
                var driver = NewEmber();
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

                return Bone(driver, "CC_Base_Head").rotation;
            }

            Assert.That(Quaternion.Angle(Head(look, true), Head(left, false)), Is.LessThan(0.1f));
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
