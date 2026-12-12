using System.Linq;
using Game.Dev.CharacterTest;
using Game.Hud;
using Game.MatchFlow;
using Game.Waves;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.CharacterTestScene.Tests
{
    /// <summary>
    /// 캐릭터 시험 씬에 최소 HUD(#36)를 붙인다(#166). 이 씬에는 웨이브가 없어 내 체력과 거점만 보이고,
    /// 시험용 표시(CharacterTestBootstrap)는 HUD의 두 줄과 겹치지 않는다.
    /// </summary>
    public class CharacterTestSceneHudTests
    {
        private const string ScenePath = "Assets/Game/Scenes/Dev/CharacterTest/CharacterTest.unity";
        private const string HudPrefabPath = "Assets/Game/Prefabs/UI/MatchHud.prefab";

        // HUD가 크기 값의 기준으로 삼는 화면(MatchHud.ReferenceWidth, ReferenceHeight).
        private const float ReferenceWidth = 1920f;
        private const float ReferenceHeight = 1080f;

        private Scene scene;

        [OneTimeSetUp]
        public void OpenScene()
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        }

        [OneTimeTearDown]
        public void CloseScene()
        {
            if (scene.IsValid())
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        // HUD는 그릴 때마다 MatchRunner의 지금 값을 읽으므로 이어져 있으면 Enter로 재시작한 판의 값도 따라간다.
        [Test]
        public void Hud_IsPrefabInstanceWiredToRunner()
        {
            var hud = Single<MatchHud>();

            Assert.That(hud.isActiveAndEnabled, Is.True);
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(hud.gameObject), Is.EqualTo(HudPrefabPath));
            Assert.That(new SerializedObject(hud).FindProperty("matchRunner").objectReferenceValue,
                Is.SameAs(Single<MatchRunner>()));
        }

        // 이 씬에는 웨이브가 없다. HUD는 읽을 WaveSpawner가 없으면 웨이브 칸을 그리지 않는다(Game.Hud.Tests).
        [Test]
        public void Hud_HasNoWaveSpawner_BecauseSceneHasNoWaves()
        {
            var spawners = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<WaveSpawner>(true)).ToArray();

            Assert.That(spawners, Is.Empty);
            Assert.That(new SerializedObject(Single<MatchHud>()).FindProperty("waveSpawner").objectReferenceValue, Is.Null);
        }

        // HUD의 모양과 배치는 프리팹(클라 2)의 것을 그대로 쓴다. 씬에서 덮어쓰는 것은 참조 하나뿐이다.
        [Test]
        public void Hud_OverridesOnlyRunnerReference()
        {
            var hud = Single<MatchHud>();
            var overridden = PrefabUtility.GetPropertyModifications(hud.gameObject)
                .Where(modification => modification.target is MatchHud)
                .Select(modification => modification.propertyPath)
                .ToArray();

            Assert.That(overridden, Is.EquivalentTo(new[] { "matchRunner" }));
        }

        // 시험용 표시는 HUD의 거점 막대 줄(위)과 내 체력 막대 줄(아래) 사이에만 그린다.
        // HUD 프리팹의 여백이나 막대 높이가 커지면 여기서 걸린다. 그때는 씬의 hudTopReserve, hudBottomReserve를 늘린다.
        [TestCase(1920f, 1080f)]
        [TestCase(1280f, 720f)]
        [TestCase(960f, 540f)]
        [TestCase(2560f, 1080f)]
        [TestCase(1024f, 1024f)]
        public void DevPanel_StaysBetweenHudRows(float width, float height)
        {
            var hud = new SerializedObject(Single<MatchHud>());
            var margin = hud.FindProperty("margin").vector2Value;
            var playerBar = hud.FindProperty("playerBarSize").vector2Value;
            var baseBar = hud.FindProperty("baseBarSize").vector2Value;
            var bootstrap = new SerializedObject(Single<CharacterTestBootstrap>());
            var scale = Mathf.Min(width / ReferenceWidth, height / ReferenceHeight);

            var panel = CharacterTestBootstrap.PanelRect(width, height,
                bootstrap.FindProperty("hudTopReserve").floatValue,
                bootstrap.FindProperty("hudBottomReserve").floatValue);

            Assert.That(panel.yMin, Is.GreaterThanOrEqualTo((margin.y + baseBar.y) * scale), "거점 막대 줄");
            Assert.That(panel.yMax, Is.LessThanOrEqualTo(height - (margin.y + playerBar.y) * scale), "내 체력 막대 줄");
            Assert.That(panel.height, Is.GreaterThan(0f));
        }

        // 작은 화면에서는 시험용 표시의 내용(지금 씬에서 약 737픽셀)이 두 줄 사이에 다 들어가지 않는다.
        // 그때는 표시 전체를 줄여 그려 마지막 줄까지 보이게 하고, 화면 가운데의 조준점을 덮지 않는다.
        [TestCase(1920f, 1080f)]
        [TestCase(1366f, 768f)]
        [TestCase(1280f, 720f)]
        [TestCase(960f, 540f)]
        [TestCase(1024f, 1024f)]
        public void DevPanel_ShrinksToShowAllContent(float width, float height)
        {
            const float contentHeight = 737f;
            var bootstrap = new SerializedObject(Single<CharacterTestBootstrap>());
            var panel = CharacterTestBootstrap.PanelRect(width, height,
                bootstrap.FindProperty("hudTopReserve").floatValue,
                bootstrap.FindProperty("hudBottomReserve").floatValue);

            var scale = CharacterTestBootstrap.PanelScale(width, panel, contentHeight);

            Assert.That(scale, Is.GreaterThan(0f).And.LessThanOrEqualTo(1f));
            Assert.That(contentHeight * scale, Is.LessThanOrEqualTo(panel.height + 0.01f), "내용이 잘리지 않는다");
            Assert.That(panel.x + panel.width * scale, Is.LessThan(width * 0.5f), "조준점을 덮지 않는다");
        }

        [Test]
        public void DevPanel_IsNotShrunkAtFullHd()
        {
            var bootstrap = new SerializedObject(Single<CharacterTestBootstrap>());
            var panel = CharacterTestBootstrap.PanelRect(1920f, 1080f,
                bootstrap.FindProperty("hudTopReserve").floatValue,
                bootstrap.FindProperty("hudBottomReserve").floatValue);

            Assert.That(CharacterTestBootstrap.PanelScale(1920f, panel, 737f), Is.EqualTo(1f));
            Assert.That(CharacterTestBootstrap.PanelScale(1920f, panel, 0f), Is.EqualTo(1f));
        }

        private T Single<T>() where T : Component
        {
            var found = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();
            Assert.That(found, Has.Length.EqualTo(1), typeof(T).Name);
            return found[0];
        }
    }
}
