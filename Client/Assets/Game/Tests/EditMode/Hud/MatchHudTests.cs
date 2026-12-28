using System.Collections.Generic;
using System.Reflection;
using Game.Core;
using Game.Data;
using Game.MatchFlow;
using Game.Runtime;
using Game.Waves;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using NumericsVector3 = System.Numerics.Vector3;

namespace Game.Hud.Tests
{
    // EditMode에서는 Awake, OnEnable, Start, OnDestroy가 불리지 않는다. 판은 Restart로 만들고, 파괴는 OnDestroy 메시지를 대신 보낸다.
    // HUD는 MatchViews(정적)에서 읽으므로 테스트마다 비우고 시작하고 끝낸다.
    public class MatchHudTests
    {
        private readonly List<Object> objects = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            ClearViews();

            // 다른 테스트가 남긴 오브젝트가 끼어들지 않게 빈 씬에서 시작한다.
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
            ClearViews();
        }

        private static void ClearViews()
        {
            MatchViews.LocalPlayer = null;
            MatchViews.Base = null;
            MatchViews.Waves = null;
            MatchViews.Rounds = null;
            MatchViews.Match = null;
            MatchViews.Requests = null;
            MatchViews.Teammates = null;
        }

        // 플레이 중 파괴될 때처럼 OnDestroy 메시지를 보낸 뒤 파괴한다.
        private static void DestroyLikePlay(Component component, Object target)
        {
            component.GetType().GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(component, null);
            Object.DestroyImmediate(target);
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

        // 세 라운드(보스 1, 1, 3)의 판 계획을 넣은 MatchRunner. 웨이브 구성은 비어 있다.
        private MatchRunner NewRunnerWithPlan()
        {
            var runner = NewComponent<MatchRunner>("Match");
            var boss = ScriptableObject.CreateInstance<EnemyTypeAsset>();
            objects.Add(boss);
            var bossData = new SerializedObject(boss);
            bossData.FindProperty("id").stringValue = "boss";
            bossData.ApplyModifiedPropertiesWithoutUndo();
            var waves = ScriptableObject.CreateInstance<RoundWavesAsset>();
            objects.Add(waves);

            var plan = ScriptableObject.CreateInstance<MatchPlanAsset>();
            objects.Add(plan);
            var planData = new SerializedObject(plan);
            var rounds = planData.FindProperty("rounds");
            var bossCounts = new[] { 1, 1, 3 };
            rounds.arraySize = bossCounts.Length;
            for (var index = 0; index < bossCounts.Length; index++)
            {
                var round = rounds.GetArrayElementAtIndex(index);
                round.FindPropertyRelative("waves").objectReferenceValue = waves;
                var bosses = round.FindPropertyRelative("bosses");
                bosses.arraySize = bossCounts[index];
                for (var bossIndex = 0; bossIndex < bossCounts[index]; bossIndex++)
                {
                    bosses.GetArrayElementAtIndex(bossIndex).FindPropertyRelative("enemy").objectReferenceValue = boss;
                }
            }

            planData.ApplyModifiedPropertiesWithoutUndo();
            var runnerData = new SerializedObject(runner);
            runnerData.FindProperty("plan").objectReferenceValue = plan;
            runnerData.ApplyModifiedPropertiesWithoutUndo();
            return runner;
        }

        // 실제 판 없이도 MatchViews에 들어 있는 뷰를 그대로 읽는다. 멀티플레이에서 받은 값으로 채운 뷰가 들어와도 HUD는 같다.
        [Test]
        public void Read_ViewsWithoutRunner_ReadsThem()
        {
            var hud = NewComponent<MatchHud>("Hud");
            MatchViews.LocalPlayer = new FakeUnitView { CurrentHealth = 40, MaxHealth = 120 };
            MatchViews.Base = new FakeGateView { CurrentDurability = 900, MaxDurability = 2500 };
            MatchViews.Waves = new FakeWaveView { CurrentWave = 2, WaveCount = 5, Cycle = 1 };

            var readout = hud.Read();

            Assert.That(readout.Player.Current, Is.EqualTo(40));
            Assert.That(readout.Player.Max, Is.EqualTo(120));
            Assert.That(readout.PlayerDowned, Is.False);
            Assert.That(readout.Base.Current, Is.EqualTo(900));
            Assert.That(readout.Base.Max, Is.EqualTo(2500));
            Assert.That(readout.Wave.Number, Is.EqualTo(2));
            Assert.That(readout.Wave.Count, Is.EqualTo(5));
            Assert.That(readout.Wave.Cycle, Is.EqualTo(1));
        }

        [Test]
        public void Read_RoundViewWithoutRunner_ReadsIt()
        {
            var hud = NewComponent<MatchHud>("Hud");
            MatchViews.Rounds = new FakeRoundView { Round = 2, RoundCount = 3, Section = RoundSection.Transition };

            var round = hud.Read().Round;

            Assert.That((round.Visible, round.Number, round.Count), Is.EqualTo((true, 2, 3)));
            Assert.That(round.Announcement, Is.EqualTo(HudRoundAnnouncement.End));
        }

        [Test]
        public void Read_RunnerWithoutPlan_HidesRound()
        {
            var runner = NewComponent<MatchRunner>("Match");
            var hud = NewComponent<MatchHud>("Hud");
            runner.Restart();

            Assert.That(hud.Read().Round.Visible, Is.False);
        }

        [Test]
        public void Read_RunnerWithPlan_ReadsRound_AndRestartStartsAtRoundOne()
        {
            var runner = NewRunnerWithPlan();
            var hud = NewComponent<MatchHud>("Hud");
            runner.Restart();
            var start = hud.Read().Round;
            for (var i = 0; i < 5; i++)
            {
                Assert.That(runner.Rounds.SkipSection(), Is.True);
            }

            Assume.That(runner.Rounds.Section, Is.EqualTo(RoundSection.Transition));
            var end = hud.Read().Round;

            runner.Restart();
            var restarted = hud.Read().Round;

            Assert.That((start.Visible, start.Number, start.Count, start.Announcement),
                Is.EqualTo((true, 1, 3, HudRoundAnnouncement.Start)));
            Assert.That((end.Number, end.Announcement), Is.EqualTo((2, HudRoundAnnouncement.End)));
            Assert.That((restarted.Number, restarted.Count, restarted.Announcement),
                Is.EqualTo((1, 3, HudRoundAnnouncement.Start)));
        }

        [Test]
        public void Read_DestroyedRunnerWithPlan_HidesRoundWithoutException()
        {
            var runner = NewRunnerWithPlan();
            var hud = NewComponent<MatchHud>("Hud");
            runner.Restart();
            Assert.That(hud.Read().Round.Visible, Is.True);

            DestroyLikePlay(runner, runner.gameObject);
            HudReadout readout = default;
            Assert.DoesNotThrow(() => readout = hud.Read());

            Assert.That(readout.Round.Visible, Is.False);
        }

        [Test]
        public void Read_NoViews_DrawsNothingWithoutException()
        {
            var hud = NewComponent<MatchHud>("Hud");

            HudReadout readout = default;
            Assert.DoesNotThrow(() => readout = hud.Read());

            Assert.That(readout.Player.Visible, Is.False);
            Assert.That(readout.Base.Visible, Is.False);
            Assert.That(readout.Wave.Visible, Is.False);
        }

        [Test]
        public void Read_RunnerWithoutMatchOrWaves_HidesThoseItems()
        {
            var runner = NewComponent<MatchRunner>("Match");
            runner.gameObject.AddComponent<WaveSpawner>();
            var hud = NewComponent<MatchHud>("Hud");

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
            runner.Restart();
            Assert.That(hud.Read().Base.Visible, Is.True);

            DestroyLikePlay(runner, runner.gameObject);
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
            runner.Restart();
            Assert.That(hud.Read().Wave.Visible, Is.True);

            DestroyLikePlay(spawner, spawner);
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

        [Test]
        public void RoundText_SameValues_ReusesStringAndRebuildsOnChange()
        {
            var hud = NewComponent<MatchHud>("Hud");

            var first = hud.RoundText(new HudRound(1, 3, HudRoundAnnouncement.Start));
            var same = hud.RoundText(new HudRound(1, 3, HudRoundAnnouncement.None));
            var changed = hud.RoundText(new HudRound(2, 3, HudRoundAnnouncement.None));

            Assert.That(first, Is.EqualTo("라운드 1 / 3"));
            Assert.That(same, Is.SameAs(first));
            Assert.That(changed, Is.EqualTo("라운드 2 / 3"));
        }

        [Test]
        public void AnnouncementText_StartEndAndNone()
        {
            var hud = NewComponent<MatchHud>("Hud");

            var none = hud.AnnouncementText(new HudRound(1, 3, HudRoundAnnouncement.None));
            var start = hud.AnnouncementText(new HudRound(2, 3, HudRoundAnnouncement.Start));
            var same = hud.AnnouncementText(new HudRound(2, 3, HudRoundAnnouncement.Start));
            var end = hud.AnnouncementText(new HudRound(2, 3, HudRoundAnnouncement.End));

            Assert.That(none, Is.Null);
            Assert.That(start, Is.EqualTo("2라운드 시작"));
            Assert.That(same, Is.SameAs(start));
            Assert.That(end, Is.EqualTo("2라운드 종료\n곧 3라운드 시작"));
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

        private static readonly Vector2 RoundSize = new Vector2(280f, 48f);
        private static readonly Vector2 AnnouncementSize = new Vector2(720f, 150f);

        [TestCase(1920f, 1080f)]
        [TestCase(1280f, 720f)]
        [TestCase(3840f, 2160f)]
        [TestCase(800f, 600f)]
        [TestCase(2560f, 1080f)]
        [TestCase(1080f, 1920f)]
        [TestCase(320f, 240f)]
        [TestCase(1080f, 1080f)]
        [TestCase(200f, 1080f)]
        public void ArrangeRound_StaysInsideScreenWithoutOverlap(float width, float height)
        {
            var layout = MatchHud.Arrange(width, height, Margin, PlayerSize, BaseSize, WaveSize);
            var round = MatchHud.ArrangeRound(width, height, Margin, layout, RoundSize, AnnouncementSize);

            foreach (var rect in new[] { round.Round, round.Announcement })
            {
                Assert.That(rect.xMin, Is.GreaterThanOrEqualTo(0f));
                Assert.That(rect.yMin, Is.GreaterThanOrEqualTo(0f));
                Assert.That(rect.xMax, Is.LessThanOrEqualTo(width + 1e-3f));
                Assert.That(rect.yMax, Is.LessThanOrEqualTo(height + 1e-3f));
                Assert.That(rect.Overlaps(layout.Player), Is.False, "내 체력");
                Assert.That(rect.Overlaps(layout.Base), Is.False, "거점");
                Assert.That(rect.Overlaps(layout.Wave), Is.False, "웨이브");
            }

            Assert.That(round.Round.Overlaps(round.Announcement), Is.False, "라운드-연출");
        }

        [Test]
        public void ArrangeRound_At1080_TopLeftAndUpperCenter()
        {
            var layout = MatchHud.Arrange(1920f, 1080f, Margin, PlayerSize, BaseSize, WaveSize);
            var round = MatchHud.ArrangeRound(1920f, 1080f, Margin, layout, RoundSize, AnnouncementSize);

            Assert.That(round.Round, Is.EqualTo(new Rect(40f, 32f, 280f, 48f)));
            Assert.That(round.Announcement.x, Is.EqualTo(600f));
            Assert.That(round.Announcement.center.y, Is.EqualTo(1080f * MatchHud.AnnouncementCenterY).Within(1e-3f));
            Assert.That(round.Announcement.size, Is.EqualTo(new Vector2(720f, 150f)));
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

        private sealed class FakeUnitView : IUnitView
        {
            public int CurrentHealth { get; set; }
            public int MaxHealth { get; set; }
            public UnitLifeState State { get; set; }
            public bool IsRemoved { get; set; }
            public bool IsInvincible { get; set; }
            public float StunRemaining { get; set; }
            public bool IsHeld { get; set; }
            public UnityEngine.Vector3 DownedDirection { get; set; }
            public event System.Action Damaged { add { } remove { } }
            public event System.Action Downed { add { } remove { } }
            public event System.Action Revived { add { } remove { } }
        }

        private sealed class FakeGateView : IGateView
        {
            public int CurrentDurability { get; set; }
            public int MaxDurability { get; set; }
            public bool IsDestroyed => CurrentDurability <= 0;
            public event System.Action Damaged { add { } remove { } }
            public event System.Action Destroyed { add { } remove { } }
        }

        private sealed class FakeRoundView : IRoundView
        {
            public int Round { get; set; }
            public int RoundCount { get; set; }
            public RoundSection Section { get; set; }
            public float NormalElapsed { get; set; }
        }

        private sealed class FakeWaveView : IWaveView
        {
            public int CurrentWave { get; set; }
            public int WaveCount { get; set; }
            public int Cycle { get; set; }
        }
    }
}
