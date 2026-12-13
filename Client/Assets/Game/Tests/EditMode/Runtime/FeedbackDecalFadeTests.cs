using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Game.Runtime.Tests
{
    // EditMode에서는 OnEnable·Update가 불리지 않는다. Play와 Step을 직접 부른다.
    public class FeedbackDecalFadeTests
    {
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

        private FeedbackDecalFade CreateDecal(string name, out DecalProjector projector, float hold = 2f, float fade = 1f,
            float diameter = 1.5f)
        {
            var decalObject = objects.NewPrefab(name);
            projector = decalObject.AddComponent<DecalProjector>();
            projector.size = new Vector3(1f, 1f, 0.15f);
            var decal = decalObject.AddComponent<FeedbackDecalFade>();
            FeedbackTestObjects.Set(decal, "holdTime", hold);
            FeedbackTestObjects.Set(decal, "fadeTime", fade);
            FeedbackTestObjects.Set(decal, "diameter", diameter);
            return decal;
        }

        [Test]
        public void Play_Holds_ThenFades_ThenTurnsItselfOff()
        {
            var decal = CreateDecal("Crack", out var projector);

            decal.Play(new Vector3(1f, 2f, 3f), Quaternion.LookRotation(Vector3.right));

            Assert.That(decal.transform.position, Is.EqualTo(new Vector3(1f, 2f, 3f)));
            Assert.That(Vector3.Dot(decal.transform.forward, Vector3.right), Is.GreaterThan(0.999f));
            Assert.That(projector.size.x, Is.EqualTo(1.5f));
            Assert.That(projector.size.y, Is.EqualTo(1.5f));
            Assert.That(projector.size.z, Is.EqualTo(0.15f), "깊이는 프리팹 값 그대로");
            Assert.That(projector.fadeFactor, Is.EqualTo(1f));
            Assert.That(decal.IsPlaying, Is.True);

            // 유지: 그대로 보인다.
            decal.Step(1.9f);
            Assert.That(projector.fadeFactor, Is.EqualTo(1f));

            // 사라지는 중: 절반.
            decal.Step(0.6f);
            Assert.That(projector.fadeFactor, Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(decal.IsPlaying, Is.True);
            Assert.That(decal.gameObject.activeSelf, Is.True);

            // 다 사라지면 파괴하지 않고 꺼진다.
            decal.Step(0.6f);
            Assert.That(decal != null, Is.True);
            Assert.That(decal.gameObject.activeSelf, Is.False);
            Assert.That(decal.IsPlaying, Is.False);
        }

        [Test]
        public void Play_AfterTurnedOff_StartsOver()
        {
            var decal = CreateDecal("Crack", out var projector);
            decal.Play(Vector3.zero, Quaternion.identity);
            decal.Step(10f);
            Assert.That(decal.gameObject.activeSelf, Is.False);

            decal.Play(new Vector3(0f, 1f, 0f), Quaternion.identity);

            Assert.That(decal.gameObject.activeSelf, Is.True);
            Assert.That(decal.IsPlaying, Is.True);
            Assert.That(projector.fadeFactor, Is.EqualTo(1f));
            decal.Step(2.5f);
            Assert.That(projector.fadeFactor, Is.EqualTo(0.5f).Within(1e-4f));
        }

        [Test]
        public void RandomRoll_TurnsOnlyAroundProjectionAxis()
        {
            var decal = CreateDecal("Crack", out _);

            decal.Play(Vector3.zero, Quaternion.LookRotation(Vector3.left));

            Assert.That(Vector3.Dot(decal.transform.forward, Vector3.left), Is.GreaterThan(0.999f));
        }

        [Test]
        public void ZeroFadeTime_DisappearsRightAfterHold()
        {
            var decal = CreateDecal("Crack", out var projector, hold: 1f, fade: 0f);
            decal.Play(Vector3.zero, Quaternion.identity);

            decal.Step(0.9f);
            Assert.That(projector.fadeFactor, Is.EqualTo(1f));
            decal.Step(0.2f);
            Assert.That(decal.gameObject.activeSelf, Is.False);
        }

        // ---- EmberKitFeedback의 벽 균열 다시 쓰기와 동시 개수 ----

        private EmberKitFeedback CreateFeedback(GameObject prefab, int maxCount)
        {
            var player = objects.NewGameObject("Player");
            player.AddComponent<EmberKitDriver>();
            var feedback = player.AddComponent<EmberKitFeedback>();
            FeedbackTestObjects.Set(feedback, "wallCrackPrefab", prefab);
            FeedbackTestObjects.Set(feedback, "wallCrackMaxCount", maxCount);
            feedback.Initialize();
            return feedback;
        }

        [Test]
        public void WallCracks_OnePerHit_ReusedAfterFadedOut()
        {
            var prefab = CreateDecal("WallCrack", out _).gameObject;
            var feedback = CreateFeedback(prefab, 12);

            feedback.ShowWallCrack(new Vector3(0f, 1f, 5f), Vector3.back);
            feedback.ShowWallCrack(new Vector3(1f, 1f, 5f), Vector3.back);
            feedback.ShowWallCrack(new Vector3(2f, 1f, 5f), Vector3.back);

            var cracks = FeedbackTestObjects.InstancesOf(prefab);
            Assert.That(cracks.Count, Is.EqualTo(3));
            Assert.That(feedback.WallCrackPlayingCount, Is.EqualTo(3));
            foreach (var crack in cracks)
            {
                Assert.That(crack.transform.parent, Is.Null, "월드에 고정");
                Assert.That(Vector3.Dot(crack.transform.forward, Vector3.forward), Is.GreaterThan(0.999f), "벽 안쪽으로 투영");
            }

            // 다 사라지면 꺼지고, 다음 알림은 새로 만들지 않고 꺼진 것을 다시 쓴다.
            foreach (var crack in cracks)
            {
                crack.GetComponent<FeedbackDecalFade>().Step(10f);
            }

            Assert.That(feedback.WallCrackPlayingCount, Is.Zero);
            feedback.ShowWallCrack(new Vector3(-3f, 1f, 5f), Vector3.right);

            Assert.That(FeedbackTestObjects.InstancesOf(prefab).Count, Is.EqualTo(3));
            Assert.That(feedback.WallCrackPlayingCount, Is.EqualTo(1));
            var reused = FeedbackTestObjects.InstancesOf(prefab).Find(c => c.activeSelf);
            Assert.That(reused.transform.position, Is.EqualTo(new Vector3(-3f, 1f, 5f)));
            Assert.That(Vector3.Dot(reused.transform.forward, Vector3.left), Is.GreaterThan(0.999f));
        }

        [Test]
        public void WallCracks_OverMaxCount_OldestIsMoved()
        {
            var prefab = CreateDecal("WallCrack", out _).gameObject;
            var feedback = CreateFeedback(prefab, 2);

            feedback.ShowWallCrack(new Vector3(0f, 1f, 5f), Vector3.back);
            feedback.ShowWallCrack(new Vector3(1f, 1f, 5f), Vector3.back);
            feedback.ShowWallCrack(new Vector3(2f, 1f, 5f), Vector3.back);

            var cracks = FeedbackTestObjects.InstancesOf(prefab);
            Assert.That(cracks.Count, Is.EqualTo(2));
            Assert.That(feedback.WallCrackPlayingCount, Is.EqualTo(2));
            var xs = cracks.ConvertAll(c => c.transform.position.x);
            xs.Sort();
            Assert.That(xs, Is.EqualTo(new[] { 1f, 2f }), "가장 오래된 것(x=0)이 새 자리로 옮겨졌다");
        }

        [Test]
        public void WallCrack_PrefabWithoutDecalFade_IsJustSpawned()
        {
            var prefab = objects.NewPrefab("OtherCrack");
            var feedback = CreateFeedback(prefab, 1);

            feedback.ShowWallCrack(new Vector3(0f, 1f, 5f), Vector3.back);
            feedback.ShowWallCrack(new Vector3(1f, 1f, 5f), Vector3.back);

            Assert.That(FeedbackTestObjects.InstancesOf(prefab).Count, Is.EqualTo(2));
            Assert.That(feedback.WallCrackPlayingCount, Is.Zero);
        }
    }
}
