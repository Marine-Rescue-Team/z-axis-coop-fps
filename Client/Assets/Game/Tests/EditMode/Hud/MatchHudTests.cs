using System.Collections.Generic;
using System.Reflection;
using Game.Core;
using Game.Data;
using Game.MatchFlow;
using Game.Waves;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using NumericsVector3 = System.Numerics.Vector3;

namespace Game.Hud.Tests
{
    // EditMode에서는 Awake, OnEnable, Start가 불리지 않는다. 참조 찾기는 FindMissingReferences로, 판은 Restart로 만든다.
    public class MatchHudTests
    {
        private readonly List<Object> objects = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            // HUD는 씬 전체에서 MatchRunner와 WaveSpawner를 찾는다. 다른 테스트가 남긴 오브젝트를 잡지 않게 빈 씬에서 시작한다.
            // 테스트 러너가 실행 전에 열린 씬을 저장할지 묻고 실행 뒤 되돌리므로, 사용자의 씬은 잃지 않는다.
            // NewScene은 저장 여부를 묻지 않는다(대화상자가 없어 배치 실행에서도 멈추지 않는다).
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TearDown]
        public void TearDown()
        {
            for (var index = objects.Count - 1; index >= 0; index--)
            {
                if (objects[index] != null)
                {
                    Object.DestroyImmediate(objects[index]);
                }
            }

            objects.Clear();
        }

        private T NewComponent<T>(string name) where T : Component
        {
            var gameObject = new GameObject(name);
            objects.Add(gameObject);
            return gameObject.AddComponent<T>();
        }

        private static void Hit(IDamageable target, int amount)
        {
            target.TakeDamage(new DamageInfo(amount, DamageKind.NormalAttack));
        }

        // 웨이브 두 개(1초, 2초)짜리 라운드를 넣은 WaveSpawner. 적 항목은 없어 웨이브 시작만 일어난다.
        private WaveSpawner NewWaveSpawner(MatchRunner runner)
        {
            var round = ScriptableObject.CreateInstance<RoundWavesAsset>();
            objects.Add(round);
            var roundData = new SerializedObject(round);
            roundData.FindProperty("entranceCount").intValue = 1;
            var waves = roundData.FindProperty("waves");
            waves.arraySize = 2;
            waves.GetArrayElementAtIndex(0).FindPropertyRelative("startTime").floatValue = 1f;
            waves.GetArrayElementAtIndex(1).FindPropertyRelative("startTime").floatValue = 2f;
            roundData.ApplyModifiedPropertiesWithoutUndo();

            var spawner = runner.gameObject.AddComponent<WaveSpawner>();
            var spawnerData = new SerializedObject(spawner);
            spawnerData.FindProperty("runner").objectReferenceValue = runner;
            spawnerData.FindProperty("round").objectReferenceValue = round;
            spawnerData.ApplyModifiedPropertiesWithoutUndo();

            // EditMode에서는 Unity가 Awake를 부르지 않는다. 플레이할 때처럼 Awake 메시지를 대신 보내,
            // 직렬화된 runner의 MatchCreated에 붙는 실제 경로로 웨이브 진행이 만들어지게 한다.
            typeof(WaveSpawner).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(spawner, null);
            return spawner;
        }

        [Test]
        public void FindMissingReferences_EmptyFields_FindsRunnerAndSpawnerInScene()
        {
            var runner = NewComponent<MatchRunner>("Match");
            var spawner = runner.gameObject.AddComponent<WaveSpawner>();
            var hud = NewComponent<MatchHud>("Hud");

            var searched = hud.FindMissingReferences(0f);

            Assert.That(searched, Is.True);
            Assert.That(hud.MatchRunner, Is.SameAs(runner));
            Assert.That(hud.WaveSpawner, Is.SameAs(spawner));
        }

        [Test]
        public void FindMissingReferences_AssignedField_KeepsIt()
        {
            NewComponent<MatchRunner>("Other Match");
            var assigned = NewComponent<MatchRunner>("Assigned Match");
            var hud = NewComponent<MatchHud>("Hud");
            var serialized = new SerializedObject(hud);
            serialized.FindProperty("matchRunner").objectReferenceValue = assigned;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            hud.FindMissingReferences(0f);

            Assert.That(hud.MatchRunner, Is.SameAs(assigned));
        }

        [Test]
        public void FindMissingReferences_NothingInScene_DrawsNothingWithoutException()
        {
            var hud = NewComponent<MatchHud>("Hud");

            HudReadout readout = default;
            Assert.DoesNotThrow(() =>
            {
                hud.FindMissingReferences(0f);
                readout = hud.Read();
            });

            Assert.That(hud.MatchRunner, Is.Null);
            Assert.That(hud.WaveSpawner, Is.Null);
            Assert.That(readout.Player.Visible, Is.False);
            Assert.That(readout.Base.Visible, Is.False);
            Assert.That(readout.Wave.Visible, Is.False);
        }

        [Test]
        public void FindMissingReferences_RunnerCreatedLater_FindsItAfterInterval()
        {
            var hud = NewComponent<MatchHud>("Hud");
            hud.FindMissingReferences(10f);
            var runner = NewComponent<MatchRunner>("Late Match");

            var searchedEarly = hud.FindMissingReferences(10f + MatchHud.FindInterval * 0.5f);
            var foundEarly = hud.MatchRunner;
            var searchedLater = hud.FindMissingReferences(10f + MatchHud.FindInterval);

            Assert.That(searchedEarly, Is.False);
            Assert.That(foundEarly, Is.Null);
            Assert.That(searchedLater, Is.True);
            Assert.That(hud.MatchRunner, Is.SameAs(runner));
        }

        [Test]
        public void FindMissingReferences_DestroyedRunner_FindsReplacement()
        {
            var first = NewComponent<MatchRunner>("First Match");
            var hud = NewComponent<MatchHud>("Hud");
            hud.FindMissingReferences(0f);
            Assert.That(hud.MatchRunner, Is.SameAs(first));

            Object.DestroyImmediate(first.gameObject);
            var second = NewComponent<MatchRunner>("Second Match");
            hud.FindMissingReferences(MatchHud.FindInterval);

            Assert.That(hud.MatchRunner, Is.SameAs(second));
        }

        [Test]
        public void FindMissingReferences_AllAssigned_DoesNotSearch()
        {
            var runner = NewComponent<MatchRunner>("Match");
            runner.gameObject.AddComponent<WaveSpawner>();
            var hud = NewComponent<MatchHud>("Hud");
            hud.FindMissingReferences(0f);

            Assert.That(hud.FindMissingReferences(100f), Is.False);
        }

        [Test]
        public void Read_RunnerWithoutMatchOrWaves_HidesThoseItems()
        {
            var runner = NewComponent<MatchRunner>("Match");
            runner.gameObject.AddComponent<WaveSpawner>();
            var hud = NewComponent<MatchHud>("Hud");
            hud.FindMissingReferences(0f);

            var readout = hud.Read();

            Assert.That(readout.Player.Visible, Is.False);
            Assert.That(readout.Base.Visible, Is.False);
            Assert.That(readout.Wave.Visible, Is.False);
        }

        [Test]
        public void Read_DestroyedRunner_HidesPlayerAndBaseWithoutException()
        {
            var runner = NewComponent<MatchRunner>("Match");
            var hud = NewComponent<MatchHud>("Hud");
            hud.FindMissingReferences(0f);
            runner.Restart();
            Assert.That(hud.Read().Base.Visible, Is.True);

            Object.DestroyImmediate(runner.gameObject);
            HudReadout readout = default;
            Assert.DoesNotThrow(() => readout = hud.Read());

            Assert.That(readout.Player.Visible, Is.False);
            Assert.That(readout.Base.Visible, Is.False);
        }

        [Test]
        public void Read_AfterRestart_ReadsNewMatch()
        {
            var runner = NewComponent<MatchRunner>("Match");
            var hud = NewComponent<MatchHud>("Hud");
            hud.FindMissingReferences(0f);
            runner.Restart();
            Hit(runner.Player, 15);
            Hit(runner.Current.Base, 150);
            var damaged = hud.Read();

            runner.Restart();
            var restarted = hud.Read();

            Assert.That(damaged.Player.Current, Is.EqualTo(85));
            Assert.That(damaged.Base.Current, Is.EqualTo(2350));
            Assert.That(restarted.Player.Current, Is.EqualTo(100));
            Assert.That(restarted.Player.Max, Is.EqualTo(100));
            Assert.That(restarted.Base.Current, Is.EqualTo(2500));
            Assert.That(restarted.Base.Max, Is.EqualTo(2500));
        }

        [Test]
        public void Read_SpawnerWithRunner_ReadsWaveProgress()
        {
            var runner = NewComponent<MatchRunner>("Match");
            var spawner = NewWaveSpawner(runner);
            var hud = NewComponent<MatchHud>("Hud");
            hud.FindMissingReferences(0f);
            runner.Restart();
            Assert.That(spawner.Runner, Is.Not.Null);
            var ready = hud.Read().Wave;

            spawner.Runner.Tick(1.5f);
            var first = hud.Read().Wave;

            Assert.That(ready.Visible, Is.True);
            Assert.That(ready.IsBeforeFirstWave, Is.True);
            Assert.That(ready.Count, Is.EqualTo(2));
            Assert.That(first.Number, Is.EqualTo(1));
            Assert.That(first.Count, Is.EqualTo(2));
        }

        [Test]
        public void Read_AfterRestart_ReadsNewWaveRunner()
        {
            var runner = NewComponent<MatchRunner>("Match");
            var spawner = NewWaveSpawner(runner);
            var hud = NewComponent<MatchHud>("Hud");
            hud.FindMissingReferences(0f);
            runner.Restart();
            var previous = spawner.Runner;
            previous.Tick(2.5f);
            Assert.That(hud.Read().Wave.Number, Is.EqualTo(2));

            runner.Restart();
            var wave = hud.Read().Wave;

            Assert.That(spawner.Runner, Is.Not.SameAs(previous));
            Assert.That(wave.Visible, Is.True);
            Assert.That(wave.IsBeforeFirstWave, Is.True);
        }

        [Test]
        public void Read_DestroyedSpawner_HidesWaveWithoutException()
        {
            var runner = NewComponent<MatchRunner>("Match");
            var spawner = NewWaveSpawner(runner);
            var hud = NewComponent<MatchHud>("Hud");
            hud.FindMissingReferences(0f);
            runner.Restart();
            Assert.That(hud.Read().Wave.Visible, Is.True);

            Object.DestroyImmediate(spawner);
            HudReadout readout = default;
            Assert.DoesNotThrow(() => readout = hud.Read());

            Assert.That(readout.Wave.Visible, Is.False);
            Assert.That(readout.Base.Visible, Is.True);
        }

        [Test]
        public void PlayerText_DownedThenRevived_ShowsHealthAgain()
        {
            var runner = NewComponent<MatchRunner>("Match");
            var hud = NewComponent<MatchHud>("Hud");
            hud.FindMissingReferences(0f);
            runner.Restart();

            Hit(runner.Player, 1000);
            var downed = hud.Read();
            var downedText = hud.PlayerText(downed.Player, downed.PlayerDowned);
            runner.Player.Revive(NumericsVector3.Zero, 50);
            var revived = hud.Read();
            var revivedText = hud.PlayerText(revived.Player, revived.PlayerDowned);

            Assert.That(downedText, Is.EqualTo(MatchHud.DownedText));
            Assert.That(revived.PlayerDowned, Is.False);
            Assert.That(revivedText, Is.EqualTo("체력 50 / 100"));
        }

        [Test]
        public void PlayerText_SameValues_ReusesStringAndRebuildsOnChange()
        {
            var hud = NewComponent<MatchHud>("Hud");

            var first = hud.PlayerText(new HudBar(85, 100), false);
            var same = hud.PlayerText(new HudBar(85, 100), false);
            var changed = hud.PlayerText(new HudBar(70, 100), false);
            var downed = hud.PlayerText(new HudBar(0, 100), true);

            Assert.That(first, Is.EqualTo("체력 85 / 100"));
            Assert.That(same, Is.SameAs(first));
            Assert.That(changed, Is.EqualTo("체력 70 / 100"));
            Assert.That(downed, Is.EqualTo(MatchHud.DownedText));
        }

        [Test]
        public void BaseText_SameValues_ReusesStringAndRebuildsOnChange()
        {
            var hud = NewComponent<MatchHud>("Hud");

            var first = hud.BaseText(new HudBar(2350, 2500));
            var same = hud.BaseText(new HudBar(2350, 2500));
            var changed = hud.BaseText(new HudBar(0, 2500));

            Assert.That(first, Is.EqualTo("거점 2350 / 2500"));
            Assert.That(same, Is.SameAs(first));
            Assert.That(changed, Is.EqualTo("거점 0 / 2500"));
        }

        [Test]
        public void WaveText_SameValues_ReusesStringAndShowsReadyAndCycle()
        {
            var hud = NewComponent<MatchHud>("Hud");

            var ready = hud.WaveText(new HudWave(0, 5, 0));
            var second = hud.WaveText(new HudWave(2, 5, 0));
            var same = hud.WaveText(new HudWave(2, 5, 0));
            var repeated = hud.WaveText(new HudWave(1, 5, 1));
            var repeatedReady = hud.WaveText(new HudWave(0, 5, 2));

            Assert.That(ready, Is.EqualTo(MatchHud.WaveReadyText));
            Assert.That(second, Is.EqualTo("웨이브 2 / 5"));
            Assert.That(same, Is.SameAs(second));
            Assert.That(repeated, Is.EqualTo("웨이브 1 / 5 (2회차)"));
            Assert.That(repeatedReady, Is.EqualTo("웨이브 준비 (3회차)"));
        }

        private static readonly Vector2 Margin = new Vector2(40f, 32f);
        private static readonly Vector2 PlayerSize = new Vector2(380f, 40f);
        private static readonly Vector2 BaseSize = new Vector2(640f, 40f);
        private static readonly Vector2 WaveSize = new Vector2(280f, 48f);

        private static void AssertInsideAndApart(MatchHud.Layout layout, float width, float height, string label)
        {
            var rects = new[] { layout.Player, layout.Base, layout.Wave };
            foreach (var rect in rects)
            {
                Assert.That(rect.xMin, Is.GreaterThanOrEqualTo(0f), label);
                Assert.That(rect.yMin, Is.GreaterThanOrEqualTo(0f), label);
                Assert.That(rect.xMax, Is.LessThanOrEqualTo(width + 1e-3f), label);
                Assert.That(rect.yMax, Is.LessThanOrEqualTo(height + 1e-3f), label);
            }

            Assert.That(layout.Player.Overlaps(layout.Base), Is.False, $"{label} 내 체력-거점");
            Assert.That(layout.Player.Overlaps(layout.Wave), Is.False, $"{label} 내 체력-웨이브");
            Assert.That(layout.Base.Overlaps(layout.Wave), Is.False, $"{label} 거점-웨이브");
        }

        [TestCase(1920f, 1080f)]
        [TestCase(1280f, 720f)]
        [TestCase(3840f, 2160f)]
        [TestCase(800f, 600f)]
        [TestCase(2560f, 1080f)]
        [TestCase(1080f, 1920f)]
        [TestCase(320f, 240f)]
        [TestCase(1080f, 1080f)]
        [TestCase(200f, 1080f)]
        public void Arrange_StaysInsideScreenWithoutOverlap(float width, float height)
        {
            var normal = MatchHud.Arrange(width, height, Margin, PlayerSize, BaseSize, WaveSize);
            var longWave = MatchHud.Arrange(width, height, Margin, PlayerSize, BaseSize,
                new Vector2(MatchHud.WaveBoxWidth(WaveSize.x, 600f), WaveSize.y));

            AssertInsideAndApart(normal, width, height, "기본 폭");
            AssertInsideAndApart(longWave, width, height, "긴 웨이브 글자");
        }

        [Test]
        public void Arrange_At1080_UsesReferencePixelsAtEachAnchor()
        {
            var layout = MatchHud.Arrange(1920f, 1080f, Margin, PlayerSize, BaseSize, WaveSize);

            Assert.That(layout.Player, Is.EqualTo(new Rect(40f, 1008f, 380f, 40f)));
            Assert.That(layout.Base, Is.EqualTo(new Rect(640f, 32f, 640f, 40f)));
            Assert.That(layout.Wave, Is.EqualTo(new Rect(1600f, 32f, 280f, 48f)));
        }

        [Test]
        public void Arrange_WaveOverlappingBase_MovesBelowBase()
        {
            var layout = MatchHud.Arrange(1920f, 1080f, Margin, PlayerSize, BaseSize, new Vector2(900f, 48f));

            Assert.That(layout.Wave.yMin, Is.EqualTo(layout.Base.yMax + MatchHud.RowGap));
            Assert.That(layout.Wave.xMax, Is.EqualTo(1880f));
        }

        [Test]
        public void Arrange_ScalesWithNarrowerSide()
        {
            var wide = MatchHud.Arrange(3840f, 2160f, Margin, PlayerSize, BaseSize, WaveSize);
            var portrait = MatchHud.Arrange(1080f, 1920f, Margin, PlayerSize, BaseSize, WaveSize);

            Assert.That(wide.Player, Is.EqualTo(new Rect(80f, 2016f, 760f, 80f)));
            Assert.That(MatchHud.Scale(1080f, 1920f), Is.EqualTo(0.5625f));
            Assert.That(portrait.Base.width, Is.EqualTo(360f));
            Assert.That(MatchHud.ScaledFontSize(26, 3840f, 2160f), Is.EqualTo(52));
            Assert.That(MatchHud.ScaledFontSize(26, 1280f, 720f), Is.EqualTo(17));
            Assert.That(MatchHud.ScaledFontSize(26, 1080f, 1920f), Is.EqualTo(15));
            Assert.That(MatchHud.ScaledFontSize(26, 0f, 0f), Is.EqualTo(1));
        }

        [Test]
        public void WaveBoxWidth_WidensOnlyForLongText()
        {
            Assert.That(MatchHud.WaveBoxWidth(280f, 100f), Is.EqualTo(280f));
            Assert.That(MatchHud.WaveBoxWidth(280f, 400f), Is.EqualTo(400f + MatchHud.WaveTextPadding * 2f));
        }
    }
}
