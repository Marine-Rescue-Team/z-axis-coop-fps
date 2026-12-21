using System;
using System.Collections.Generic;
using Game.Core;
using Game.MatchFlow;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Hud.Tests
{
    // 승리·패배 화면, HUD의 팀원 줄, 판이 끝났을 때 라운드 연출과 스킬 칸 가리기(#202).
    // HUD는 MatchViews(정적)에서 읽으므로 테스트마다 비우고 시작하고 끝낸다.
    public class MatchResultHudTests
    {
        private readonly List<Object> objects = new List<Object>();

        [SetUp]
        public void SetUp()
        {
            ClearViews();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var obj in objects)
            {
                if (obj != null)
                {
                    Object.DestroyImmediate(obj);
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
            MatchViews.LocalAbilities = null;
            MatchViews.Match = null;
            MatchViews.Requests = null;
            MatchViews.Teammates = null;
        }

        private T NewComponent<T>(string name) where T : Component
        {
            var gameObject = new GameObject(name);
            objects.Add(gameObject);
            return gameObject.AddComponent<T>();
        }

        // ---- 결과 화면의 값 ----

        [Test]
        public void Readout_NoMatch_OrInProgress_IsHidden()
        {
            var requests = new FakeRequests { CanRestart = true, CanLeaveToMain = true };

            Assert.That(MatchResultReadout.From(null, requests).Visible, Is.False);
            foreach (var state in new[] { MatchState.Waiting, MatchState.InProgress })
            {
                var readout = MatchResultReadout.From(new FakeMatchView { State = state }, requests);
                Assert.That(readout.Visible, Is.False, state.ToString());
                Assert.That(readout.Title, Is.Null, state.ToString());
                Assert.That(readout.ShowRestart, Is.False, state.ToString());
                Assert.That(readout.ShowLeaveToMain, Is.False, state.ToString());
            }
        }

        [TestCase(true, true)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(false, false)]
        public void Readout_Lost_ShowsDefeatAndAllowedButtons(bool canRestart, bool canLeave)
        {
            var requests = new FakeRequests { CanRestart = canRestart, CanLeaveToMain = canLeave };

            var readout = MatchResultReadout.From(new FakeMatchView { State = MatchState.Lost }, requests);

            Assert.That(readout.Visible, Is.True);
            Assert.That(readout.Kind, Is.EqualTo(MatchResultKind.Lost));
            Assert.That(readout.Title, Is.EqualTo(MatchResultReadout.LostTitle));
            Assert.That(readout.ShowRestart, Is.EqualTo(canRestart));
            Assert.That(readout.ShowLeaveToMain, Is.EqualTo(canLeave));
        }

        [TestCase(true, true)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(false, false)]
        public void Readout_Won_ShowsVictoryAndOnlyLeaveToMain(bool canRestart, bool canLeave)
        {
            var requests = new FakeRequests { CanRestart = canRestart, CanLeaveToMain = canLeave };

            var readout = MatchResultReadout.From(new FakeMatchView { State = MatchState.Won }, requests);

            Assert.That(readout.Visible, Is.True);
            Assert.That(readout.Kind, Is.EqualTo(MatchResultKind.Won));
            Assert.That(readout.Title, Is.EqualTo(MatchResultReadout.WonTitle));
            Assert.That(readout.ShowRestart, Is.False);
            Assert.That(readout.ShowLeaveToMain, Is.EqualTo(canLeave));
        }

        [Test]
        public void Readout_WithoutRequests_ShowsTitleOnly()
        {
            var readout = MatchResultReadout.From(new FakeMatchView { State = MatchState.Lost }, null);

            Assert.That(readout.Visible, Is.True);
            Assert.That(readout.ShowRestart, Is.False);
            Assert.That(readout.ShowLeaveToMain, Is.False);
        }

        [Test]
        public void Read_UsesMatchViews()
        {
            MatchViews.Match = new FakeMatchView { State = MatchState.Lost };
            MatchViews.Requests = new FakeRequests { CanRestart = true };

            var readout = MatchResultScreen.Read();

            Assert.That(readout.Kind, Is.EqualTo(MatchResultKind.Lost));
            Assert.That(readout.ShowRestart, Is.True);
            Assert.That(readout.ShowLeaveToMain, Is.False);
        }

        // ---- 버튼 → 요청 ----

        [Test]
        public void Press_ShownButtons_ForwardToRequests()
        {
            var requests = new FakeRequests { CanRestart = true, CanLeaveToMain = true };
            var readout = MatchResultReadout.From(new FakeMatchView { State = MatchState.Lost }, requests);

            Assert.That(MatchResultReadout.Press(MatchResultButton.Restart, readout, requests), Is.True);
            Assert.That(MatchResultReadout.Press(MatchResultButton.LeaveToMain, readout, requests), Is.True);

            Assert.That(requests.RestartCount, Is.EqualTo(1));
            Assert.That(requests.LeaveCount, Is.EqualTo(1));
        }

        [Test]
        public void Press_HiddenButton_OrNoLongerAllowed_SendsNothing()
        {
            var requests = new FakeRequests { CanRestart = true, CanLeaveToMain = true };
            var won = MatchResultReadout.From(new FakeMatchView { State = MatchState.Won }, requests);
            var hidden = MatchResultReadout.From(new FakeMatchView { State = MatchState.InProgress }, requests);
            var lost = MatchResultReadout.From(new FakeMatchView { State = MatchState.Lost }, requests);

            // 승리 화면에는 재시작 버튼이 없다. 진행 중에는 화면이 없다.
            Assert.That(MatchResultReadout.Press(MatchResultButton.Restart, won, requests), Is.False);
            Assert.That(MatchResultReadout.Press(MatchResultButton.Restart, hidden, requests), Is.False);
            Assert.That(MatchResultReadout.Press(MatchResultButton.LeaveToMain, hidden, requests), Is.False);

            // 화면을 그린 뒤 요청 쪽이 더는 할 수 없게 됐으면 보내지 않는다.
            requests.CanRestart = false;
            requests.CanLeaveToMain = false;
            Assert.That(MatchResultReadout.Press(MatchResultButton.Restart, lost, requests), Is.False);
            Assert.That(MatchResultReadout.Press(MatchResultButton.LeaveToMain, lost, requests), Is.False);
            Assert.That(MatchResultReadout.Press(MatchResultButton.Restart, lost, null), Is.False);

            Assert.That(requests.RestartCount, Is.Zero);
            Assert.That(requests.LeaveCount, Is.Zero);
        }

        // 실제 MatchRunner를 요청 쪽으로 쓰면 재시작 버튼이 패배한 판을 새 판으로 바꾸고, 그러면 화면이 사라진다.
        [Test]
        public void Press_RestartWithRunner_StartsNewMatchAndHidesScreen()
        {
            var runner = NewComponent<MatchRunner>("Match");
            runner.Restart();
            var lost = runner.Current;
            lost.Base.TakeDamage(new DamageInfo(lost.Base.MaxDurability, DamageKind.NormalAttack));
            var readout = MatchResultScreen.Read();
            Assume.That(readout.Kind, Is.EqualTo(MatchResultKind.Lost));

            Assert.That(readout.ShowRestart, Is.True);
            Assert.That(readout.ShowLeaveToMain, Is.False, "메인 화면 씬 이름이 비어 있다");
            Assert.That(MatchResultReadout.Press(MatchResultButton.Restart, readout, MatchViews.Requests), Is.True);

            Assert.That(runner.Current, Is.Not.SameAs(lost));
            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));
            Assert.That(MatchResultScreen.Read().Visible, Is.False);
        }

        // ---- 결과 화면 배치 ----

        private static readonly Vector2 PanelSize = new Vector2(720f, 380f);
        private static readonly Vector2 ButtonSize = new Vector2(260f, 80f);
        private const float ButtonGap = 32f;

        private static void AssertInside(Rect inner, Rect outer, string label)
        {
            Assert.That(inner.xMin, Is.GreaterThanOrEqualTo(outer.xMin - 1e-3f), label);
            Assert.That(inner.yMin, Is.GreaterThanOrEqualTo(outer.yMin - 1e-3f), label);
            Assert.That(inner.xMax, Is.LessThanOrEqualTo(outer.xMax + 1e-3f), label);
            Assert.That(inner.yMax, Is.LessThanOrEqualTo(outer.yMax + 1e-3f), label);
        }

        [TestCase(1920f, 1080f)]
        [TestCase(640f, 360f)]
        [TestCase(1280f, 720f)]
        [TestCase(3840f, 2160f)]
        [TestCase(800f, 600f)]
        [TestCase(1080f, 1920f)]
        [TestCase(320f, 240f)]
        [TestCase(200f, 1080f)]
        public void Arrange_StaysInsideScreenWithoutOverlap(float width, float height)
        {
            var screen = new Rect(0f, 0f, width, height);
            var both = MatchResultScreen.Arrange(width, height, PanelSize, ButtonSize, ButtonGap, true, true);
            var leaveOnly = MatchResultScreen.Arrange(width, height, PanelSize, ButtonSize, ButtonGap, false, true);

            foreach (var layout in new[] { both, leaveOnly })
            {
                AssertInside(layout.Panel, screen, "판");
                AssertInside(layout.Title, layout.Panel, "제목");
                AssertInside(layout.LeaveToMain, layout.Panel, "메인으로");
                Assert.That(layout.Title.Overlaps(layout.LeaveToMain), Is.False, "제목-메인으로");
                Assert.That(layout.LeaveToMain.width, Is.GreaterThan(0f));
            }

            AssertInside(both.Restart, both.Panel, "재시작");
            Assert.That(both.Title.Overlaps(both.Restart), Is.False, "제목-재시작");
            Assert.That(both.Restart.Overlaps(both.LeaveToMain), Is.False, "재시작-메인으로");
            Assert.That(both.Restart.xMax, Is.LessThan(both.LeaveToMain.xMin), "재시작이 왼쪽");
            Assert.That(leaveOnly.Restart.width, Is.Zero, "보이지 않는 버튼");
        }

        [Test]
        public void Arrange_At1080_CentersPanelAndButtons()
        {
            var layout = MatchResultScreen.Arrange(1920f, 1080f, PanelSize, ButtonSize, ButtonGap, true, true);
            var single = MatchResultScreen.Arrange(1920f, 1080f, PanelSize, ButtonSize, ButtonGap, false, true);
            var none = MatchResultScreen.Arrange(1920f, 1080f, PanelSize, ButtonSize, ButtonGap, false, false);

            Assert.That(layout.Panel, Is.EqualTo(new Rect(600f, 350f, 720f, 380f)));
            // 버튼 줄 폭 260 + 32 + 260 = 552, 가운데 960에 맞춘다. 판 아래에서 32 띄운다(730 - 32 - 80 = 618).
            Assert.That(layout.Restart, Is.EqualTo(new Rect(684f, 618f, 260f, 80f)));
            Assert.That(layout.LeaveToMain, Is.EqualTo(new Rect(976f, 618f, 260f, 80f)));
            Assert.That(layout.Title, Is.EqualTo(new Rect(600f, 350f, 720f, 268f)));
            Assert.That(single.LeaveToMain.center.x, Is.EqualTo(960f).Within(1e-3f));
            Assert.That(none.Title, Is.EqualTo(none.Panel));
        }

        // ---- 팀원 줄 ----

        [Test]
        public void Teammates_DefaultIsEmptyList_AndNullBecomesEmpty()
        {
            Assert.That(MatchViews.Teammates, Is.Not.Null);
            Assert.That(MatchViews.Teammates, Is.Empty);

            MatchViews.Teammates = new[] { new FakeTeammate("가", new FakeUnitView()) };
            MatchViews.Teammates = null;

            Assert.That(MatchViews.Teammates, Is.Empty);
        }

        [Test]
        public void ReadTeammates_Empty_ShowsNothing()
        {
            var results = new List<HudTeammate> { default };

            HudReadout.ReadTeammates(new ITeammateView[0], results);
            Assert.That(results, Is.Empty);

            HudReadout.ReadTeammates(null, results);
            Assert.That(results, Is.Empty);
        }

        [Test]
        public void ReadTeammates_Two_ReadsNameHealthAndDowned()
        {
            var results = new List<HudTeammate>();
            var teammates = new ITeammateView[]
            {
                new FakeTeammate("하나", new FakeUnitView { CurrentHealth = 180, MaxHealth = 250 }),
                new FakeTeammate("둘", new FakeUnitView { CurrentHealth = 0, MaxHealth = 250, State = UnitLifeState.Downed }),
            };

            HudReadout.ReadTeammates(teammates, results);

            Assert.That(results.Count, Is.EqualTo(2));
            Assert.That(results[0].Name, Is.EqualTo("하나"));
            Assert.That(results[0].Health.Current, Is.EqualTo(180));
            Assert.That(results[0].Health.Max, Is.EqualTo(250));
            Assert.That(results[0].Health.Ratio, Is.EqualTo(180f / 250f).Within(1e-5f));
            Assert.That(results[0].Downed, Is.False);
            Assert.That(results[1].Name, Is.EqualTo("둘"));
            Assert.That(results[1].Downed, Is.True);
        }

        [Test]
        public void ReadTeammates_RemovedOrMissing_AreSkipped_AndEmptyNameGetsDefault()
        {
            var results = new List<HudTeammate>();
            var teammates = new ITeammateView[]
            {
                new FakeTeammate("빠짐", new FakeUnitView { MaxHealth = 250, IsRemoved = true }),
                null,
                new FakeTeammate("유닛 없음", null),
                new FakeTeammate("", new FakeUnitView { CurrentHealth = 10, MaxHealth = 250 }),
            };

            HudReadout.ReadTeammates(teammates, results);

            Assert.That(results.Count, Is.EqualTo(1));
            Assert.That(results[0].Name, Is.EqualTo(HudTeammate.DefaultName));
        }

        [Test]
        public void ReadTeammates_FromMatchViews_FollowsListChanges()
        {
            var hud = NewComponent<MatchHud>("Hud");
            var first = new FakeTeammate("하나", new FakeUnitView { CurrentHealth = 100, MaxHealth = 250 });
            var second = new FakeTeammate("둘", new FakeUnitView { CurrentHealth = 200, MaxHealth = 250 });

            Assert.That(hud.ReadTeammates(), Is.Empty);

            MatchViews.Teammates = new ITeammateView[] { first, second };
            Assert.That(hud.ReadTeammates().Count, Is.EqualTo(2));

            // 접속이 끊겨 목록이 바뀌면 다음에 그릴 때 그대로 따른다.
            MatchViews.Teammates = new ITeammateView[] { second };
            var now = hud.ReadTeammates();
            Assert.That(now.Count, Is.EqualTo(1));
            Assert.That(now[0].Name, Is.EqualTo("둘"));
        }

        [Test]
        public void TeammateText_ShowsHealthOrDowned_AndReusesString()
        {
            var hud = NewComponent<MatchHud>("Hud");
            var unit = new FakeUnitView { CurrentHealth = 180, MaxHealth = 250 };
            var teammate = new FakeTeammate("하나", unit);

            var alive = hud.TeammateText(0, HudTeammate.From(teammate));
            Assert.That(alive, Is.EqualTo("하나  180 / 250"));
            Assert.That(hud.TeammateText(0, HudTeammate.From(teammate)), Is.SameAs(alive));

            unit.State = UnitLifeState.Downed;
            Assert.That(hud.TeammateText(0, HudTeammate.From(teammate)), Is.EqualTo("하나  " + MatchHud.DownedText));

            // 줄마다 따로 캐시한다.
            Assert.That(hud.TeammateText(1, HudTeammate.From(new FakeTeammate("둘", new FakeUnitView { MaxHealth = 250 }))),
                Is.EqualTo("둘  0 / 250"));
        }

        private static readonly Vector2 Margin = new Vector2(40f, 32f);
        private static readonly Vector2 PlayerSize = new Vector2(380f, 40f);
        private static readonly Vector2 BaseSize = new Vector2(640f, 40f);
        private static readonly Vector2 WaveSize = new Vector2(280f, 48f);
        private static readonly Vector2 RoundSize = new Vector2(280f, 48f);
        private static readonly Vector2 AnnouncementSize = new Vector2(720f, 150f);
        private static readonly Vector2 TeammateRowSize = new Vector2(380f, 36f);
        private static readonly Vector2 SlotSize = new Vector2(240f, 72f);

        [TestCase(1920f, 1080f)]
        [TestCase(640f, 360f)]
        [TestCase(1280f, 720f)]
        [TestCase(3840f, 2160f)]
        [TestCase(800f, 600f)]
        [TestCase(2560f, 1080f)]
        [TestCase(1080f, 1920f)]
        [TestCase(320f, 240f)]
        [TestCase(1080f, 1080f)]
        public void ArrangeTeammate_TwoRows_StayInsideWithoutOverlap(float width, float height)
        {
            var screen = new Rect(0f, 0f, width, height);
            var layout = MatchHud.Arrange(width, height, Margin, PlayerSize, BaseSize, WaveSize);
            var round = MatchHud.ArrangeRound(width, height, Margin, layout, RoundSize, AnnouncementSize);
            var slots = AbilityHud.Arrange(width, height, Margin, SlotSize, 8f);
            var rows = new[]
            {
                MatchHud.ArrangeTeammate(width, height, layout, TeammateRowSize, 0),
                MatchHud.ArrangeTeammate(width, height, layout, TeammateRowSize, 1),
            };

            var others = new List<Rect> { layout.Player, layout.Base, layout.Wave, round.Round, round.Announcement };
            others.AddRange(slots);
            for (var i = 0; i < rows.Length; i++)
            {
                AssertInside(rows[i], screen, $"팀원 {i}");
                Assert.That(rows[i].height, Is.GreaterThan(0f));
                foreach (var other in others)
                {
                    Assert.That(rows[i].Overlaps(other), Is.False, $"팀원 {i} - {other}");
                }
            }

            Assert.That(rows[0].Overlaps(rows[1]), Is.False, "팀원 줄끼리");
            Assert.That(rows[1].yMax, Is.LessThanOrEqualTo(rows[0].yMin), "둘째 줄이 위");
        }

        [Test]
        public void ArrangeTeammate_At1080_StacksAbovePlayerBar()
        {
            var layout = MatchHud.Arrange(1920f, 1080f, Margin, PlayerSize, BaseSize, WaveSize);

            var first = MatchHud.ArrangeTeammate(1920f, 1080f, layout, TeammateRowSize, 0);
            var second = MatchHud.ArrangeTeammate(1920f, 1080f, layout, TeammateRowSize, 1);

            Assert.That(first, Is.EqualTo(new Rect(40f, 1008f - 8f - 36f, 380f, 36f)));
            Assert.That(second, Is.EqualTo(new Rect(40f, first.yMin - 8f - 36f, 380f, 36f)));
        }

        // ---- 판이 끝났을 때 가리기 ----

        [TestCase(MatchState.Won)]
        [TestCase(MatchState.Lost)]
        public void Readout_MatchEnded_HidesRoundAnnouncement(MatchState state)
        {
            var starting = new FakeRoundView { Round = 1, RoundCount = 3, Section = RoundSection.Normal, NormalElapsed = 0.5f };
            var ending = new FakeRoundView { Round = 1, RoundCount = 3, Section = RoundSection.Transition };
            var ended = new FakeMatchView { State = state };
            var running = new FakeMatchView { State = MatchState.InProgress };

            Assert.That(HudReadout.From(null, null, null, starting, running).Round.Announcement,
                Is.EqualTo(HudRoundAnnouncement.Start));
            Assert.That(HudReadout.From(null, null, null, ending, running).Round.Announcement,
                Is.EqualTo(HudRoundAnnouncement.End));

            var hiddenStart = HudReadout.From(null, null, null, starting, ended).Round;
            var hiddenEnd = HudReadout.From(null, null, null, ending, ended).Round;
            Assert.That(hiddenStart.Announcement, Is.EqualTo(HudRoundAnnouncement.None));
            Assert.That(hiddenEnd.Announcement, Is.EqualTo(HudRoundAnnouncement.None));

            // 라운드 번호는 그대로 보인다.
            Assert.That(hiddenStart.Visible, Is.True);
            Assert.That(hiddenStart.Number, Is.EqualTo(1));
        }

        [Test]
        public void MatchHudRead_AfterLossDuringAnnouncement_HidesIt_AndRestartShowsAgain()
        {
            MatchViews.Rounds = new FakeRoundView { Round = 1, RoundCount = 3, Section = RoundSection.Normal };
            var match = new FakeMatchView { State = MatchState.InProgress };
            MatchViews.Match = match;
            var hud = NewComponent<MatchHud>("Hud");

            Assert.That(hud.Read().Round.Announcement, Is.EqualTo(HudRoundAnnouncement.Start));
            match.State = MatchState.Lost;
            Assert.That(hud.Read().Round.Announcement, Is.EqualTo(HudRoundAnnouncement.None));
            match.State = MatchState.InProgress;
            Assert.That(hud.Read().Round.Announcement, Is.EqualTo(HudRoundAnnouncement.Start));
        }

        [TestCase(MatchState.Won)]
        [TestCase(MatchState.Lost)]
        public void AbilityReadout_MatchEnded_NoSlotLooksReady(MatchState state)
        {
            var view = new FakeAbilitiesView
            {
                Skill1 = new AbilitySlotState("돌진", false, 0f, 1f, 0f, 8f, true),
                Skill2 = new AbilitySlotState("방울", true, 2f, 4f, 10f, 10f, false),
                Ultimate = new AbilitySlotState("불꽃", false, 0f, 4f, 0f, 0f, true),
                GaugeCurrent = 100,
                GaugeMax = 100,
            };

            var running = AbilityHudReadout.From(view, new FakeMatchView { State = MatchState.InProgress });
            Assert.That(running.Skill1.Phase, Is.EqualTo(AbilityHudPhase.Ready));
            Assert.That(running.Ultimate.Phase, Is.EqualTo(AbilityHudPhase.Ready));

            var ended = AbilityHudReadout.From(view, new FakeMatchView { State = state });
            foreach (var slot in new[] { ended.Skill1, ended.Skill2, ended.Ultimate })
            {
                Assert.That(slot.Visible, Is.True);
                Assert.That(slot.Phase, Is.EqualTo(AbilityHudPhase.Blocked), slot.Name);
                Assert.That(slot.Fill, Is.Zero, slot.Name);
                Assert.That(AbilityHud.StatusText(slot), Does.Not.Contain(AbilityHud.ReadyText), slot.Name);
            }

            Assert.That(ended.Ultimate.GaugePercent, Is.EqualTo(100));
        }

        [Test]
        public void AbilityHudRead_UsesMatchViewsMatch()
        {
            MatchViews.LocalAbilities = new FakeAbilitiesView
            {
                Skill1 = new AbilitySlotState("돌진", false, 0f, 1f, 0f, 8f, true),
            };
            var match = new FakeMatchView { State = MatchState.InProgress };
            MatchViews.Match = match;

            Assert.That(AbilityHud.Read().Skill1.Phase, Is.EqualTo(AbilityHudPhase.Ready));
            match.State = MatchState.Lost;
            Assert.That(AbilityHud.Read().Skill1.Phase, Is.EqualTo(AbilityHudPhase.Blocked));
        }

        // ---- 클릭: Input System 좌표 → GUI 좌표 → 버튼 ----

        [Test]
        public void ToGuiPoint_FlipsY()
        {
            Assert.That(MatchResultScreen.ToGuiPoint(new Vector2(100f, 0f), 1080f), Is.EqualTo(new Vector2(100f, 1080f)));
            Assert.That(MatchResultScreen.ToGuiPoint(new Vector2(960f, 1080f), 1080f), Is.EqualTo(new Vector2(960f, 0f)));
            Assert.That(MatchResultScreen.ToGuiPoint(new Vector2(5f, 400f), 1080f), Is.EqualTo(new Vector2(5f, 680f)));
        }

        [Test]
        public void HitTest_FindsVisibleButtonUnderPoint()
        {
            var requests = new FakeRequests { CanRestart = true, CanLeaveToMain = true };
            var lost = MatchResultReadout.From(new FakeMatchView { State = MatchState.Lost }, requests);
            var layout = MatchResultScreen.Arrange(1920f, 1080f, PanelSize, ButtonSize, ButtonGap, true, true);

            Assert.That(MatchResultScreen.HitTest(layout, lost, layout.Restart.center), Is.EqualTo(MatchResultButton.Restart));
            Assert.That(MatchResultScreen.HitTest(layout, lost, layout.LeaveToMain.center),
                Is.EqualTo(MatchResultButton.LeaveToMain));
            Assert.That(MatchResultScreen.HitTest(layout, lost, layout.Title.center), Is.Null, "제목");
            Assert.That(MatchResultScreen.HitTest(layout, lost, new Vector2(10f, 10f)), Is.Null, "판 바깥");

            // Input System 좌표(아래가 0)로 버튼 가운데를 누르면 GUI 좌표로 바꿔 맞춘다.
            var screenPoint = new Vector2(layout.Restart.center.x, 1080f - layout.Restart.center.y);
            Assert.That(MatchResultScreen.HitTest(layout, lost, MatchResultScreen.ToGuiPoint(screenPoint, 1080f)),
                Is.EqualTo(MatchResultButton.Restart));
        }

        [Test]
        public void HitTest_HiddenButtonIsNotHit()
        {
            var requests = new FakeRequests { CanRestart = true, CanLeaveToMain = true };
            var both = MatchResultScreen.Arrange(1920f, 1080f, PanelSize, ButtonSize, ButtonGap, true, true);
            requests.CanRestart = false;
            var leaveOnly = MatchResultReadout.From(new FakeMatchView { State = MatchState.Lost }, requests);

            // 그린 배치에 재시작 칸이 있어도 지금 값에 재시작이 없으면 맞추지 않는다.
            Assert.That(MatchResultScreen.HitTest(both, leaveOnly, both.Restart.center), Is.Null);
        }

        // ---- 같은 버튼 연타 막기 ----

        // 버튼마다 따로 기억한다. 사이에 다른 버튼을 눌러도 재시작이 1초 안에 두 번 나가지 않는다.
        [Test]
        public void PressGuard_OtherButtonInBetween_StillBlocksFirst()
        {
            var guard = new MatchResultPressGuard();

            guard.Sent(MatchResultButton.Restart, MatchState.Lost, 10f);
            Assert.That(guard.CanSend(MatchResultButton.LeaveToMain, MatchState.Lost, 10.2f), Is.True);
            guard.Sent(MatchResultButton.LeaveToMain, MatchState.Lost, 10.2f);

            Assert.That(guard.CanSend(MatchResultButton.Restart, MatchState.Lost, 10.4f), Is.False, "재시작은 아직 1초 안");
            Assert.That(guard.CanSend(MatchResultButton.LeaveToMain, MatchState.Lost, 10.4f), Is.False, "메인으로도 1초 안");
            Assert.That(guard.CanSend(MatchResultButton.Restart, MatchState.Lost, 11f), Is.True, "재시작은 1초가 지남");
            Assert.That(guard.CanSend(MatchResultButton.LeaveToMain, MatchState.Lost, 11f), Is.False, "메인으로는 아직 1초 안");
        }

        [Test]
        public void ScreenPress_RestartLeaveRestart_SendsRestartOnce()
        {
            var screen = NewComponent<MatchResultScreen>("Result");
            var requests = new FakeRequests { CanRestart = true, CanLeaveToMain = true };
            MatchViews.Match = new FakeMatchView { State = MatchState.Lost };
            MatchViews.Requests = requests;
            var readout = MatchResultScreen.Read();

            Assert.That(screen.Press(MatchResultButton.Restart, readout, 1f), Is.True);
            Assert.That(screen.Press(MatchResultButton.LeaveToMain, readout, 1.3f), Is.True);
            Assert.That(screen.Press(MatchResultButton.Restart, readout, 1.6f), Is.False);

            Assert.That(requests.RestartCount, Is.EqualTo(1));
            Assert.That(requests.LeaveCount, Is.EqualTo(1));
        }

        // ---- 화면이 뜨기 전 클릭 막기 ----

        private const float ClickDelay = 0.4f;

        // 패배가 정해진 프레임에 눌린 클릭(화면을 한 번도 그리기 전)은 받지 않는다.
        [Test]
        public void ClickGate_PressOnFirstVisibleFrame_IsIgnored()
        {
            var gate = new MatchResultClickGate();

            Assert.That(gate.Accept(false, 5f, ClickDelay, true), Is.False, "화면이 없으면 받지 않는다");
            Assert.That(gate.Accept(true, 5f, ClickDelay, true), Is.False, "보이기 시작한 프레임의 클릭");
            Assert.That(gate.Accept(true, 5.2f, ClickDelay, true), Is.False, "기다리는 동안의 클릭");
            Assert.That(gate.Accept(true, 5.5f, ClickDelay, true), Is.True, "기다린 뒤 새로 누른 클릭");
        }

        // 기다리기 전부터(또는 기다리는 동안) 누르고 있던 버튼은 떼고 다시 눌러야 받는다.
        [Test]
        public void ClickGate_ButtonHeldFromBefore_IsIgnoredUntilPressedAgain()
        {
            var gate = new MatchResultClickGate();

            gate.Accept(true, 5f, ClickDelay, true);
            for (var time = 5.1f; time < 6f; time += 0.1f)
            {
                Assert.That(gate.Accept(true, time, ClickDelay, false), Is.False, "누르고 있기만 한 프레임");
            }

            Assert.That(gate.Accept(true, 6f, ClickDelay, true), Is.True, "떼고 다시 누름");
        }

        [Test]
        public void ClickGate_HiddenThenShownAgain_WaitsAgain()
        {
            var gate = new MatchResultClickGate();
            gate.Accept(true, 5f, ClickDelay, false);
            Assert.That(gate.Accept(true, 6f, ClickDelay, true), Is.True);

            gate.Accept(false, 7f, ClickDelay, false);

            Assert.That(gate.Accept(true, 8f, ClickDelay, true), Is.False, "다시 보이기 시작한 프레임");
            Assert.That(gate.Accept(true, 8.5f, ClickDelay, true), Is.True);
        }

        [Test]
        public void ClickGate_ZeroDelay_AcceptsFirstFrame()
        {
            var gate = new MatchResultClickGate();

            Assert.That(gate.Accept(true, 5f, 0f, true), Is.True);
        }

        [Test]
        public void PressGuard_BlocksSameButtonUntilStateChangesOrCooldown()
        {
            var guard = new MatchResultPressGuard();

            Assert.That(guard.CanSend(MatchResultButton.Restart, MatchState.Lost, 10f), Is.True);
            guard.Sent(MatchResultButton.Restart, MatchState.Lost, 10f);

            Assert.That(guard.CanSend(MatchResultButton.Restart, MatchState.Lost, 10.5f), Is.False, "같은 버튼, 같은 상태, 1초 안");
            Assert.That(guard.CanSend(MatchResultButton.LeaveToMain, MatchState.Lost, 10.5f), Is.True, "다른 버튼");
            Assert.That(guard.CanSend(MatchResultButton.Restart, MatchState.InProgress, 10.5f), Is.True, "판 상태가 바뀜");
            Assert.That(guard.CanSend(MatchResultButton.Restart, MatchState.Lost, 10f + MatchResultPressGuard.Cooldown), Is.True,
                "1초가 지남");

            guard.Reset();
            Assert.That(guard.CanSend(MatchResultButton.Restart, MatchState.Lost, 10.1f), Is.True, "화면이 사라지면 지운다");
        }

        // 요청이 비동기라 답이 오기 전까지 CanRestart가 그대로여도 연타가 한 번만 간다.
        [Test]
        public void ScreenPress_RepeatedClicks_SendOncePerCooldown()
        {
            var screen = NewComponent<MatchResultScreen>("Result");
            var requests = new FakeRequests { CanRestart = true, CanLeaveToMain = true };
            var match = new FakeMatchView { State = MatchState.Lost };
            MatchViews.Match = match;
            MatchViews.Requests = requests;
            var readout = MatchResultScreen.Read();

            Assert.That(screen.Press(MatchResultButton.Restart, readout, 1f), Is.True);
            Assert.That(screen.Press(MatchResultButton.Restart, readout, 1.2f), Is.False);
            Assert.That(screen.Press(MatchResultButton.Restart, readout, 1.9f), Is.False);
            Assert.That(screen.Press(MatchResultButton.LeaveToMain, readout, 1.9f), Is.True);
            Assert.That(screen.Press(MatchResultButton.Restart, readout, 2.1f), Is.True);

            Assert.That(requests.RestartCount, Is.EqualTo(2));
            Assert.That(requests.LeaveCount, Is.EqualTo(1));
        }

        // ---- 커서 상태 기계 ----

        private static readonly CursorState Locked = new CursorState(CursorLockMode.Locked, false);

        [Test]
        public void CursorHold_ShownThenNewMatch_ClaimsFreesAndRestores()
        {
            var hold = new ResultCursorHold();
            var cursor = Locked;

            Assert.That(hold.Update(false, true, ref cursor), Is.False, "진행 중에는 만지지 않는다");
            Assert.That(CursorClaims.IsClaimed, Is.False);

            Assert.That(hold.Update(true, true, ref cursor), Is.True);
            Assert.That(cursor.LockState, Is.EqualTo(CursorLockMode.None));
            Assert.That(cursor.Visible, Is.True);
            Assert.That(CursorClaims.IsHeldBy(hold), Is.True, "떠 있는 동안 PlayerLook이 다시 잠그지 않게 쥔다");
            Assert.That(hold.Update(true, true, ref cursor), Is.False, "이미 풀려 있으면 다시 쓰지 않는다");

            Assert.That(hold.Update(false, true, ref cursor), Is.True);
            Assert.That(cursor.LockState, Is.EqualTo(CursorLockMode.Locked));
            Assert.That(cursor.Visible, Is.False);
            Assert.That(CursorClaims.IsClaimed, Is.False);
            Assert.That(hold.Holding, Is.False);
        }

        [Test]
        public void CursorHold_ShownWhileAlreadyFree_RestoresFree()
        {
            var hold = new ResultCursorHold();
            var cursor = CursorState.Free;

            hold.Update(true, true, ref cursor);
            hold.Update(false, true, ref cursor);

            Assert.That(cursor.LockState, Is.EqualTo(CursorLockMode.None), "Esc로 풀어 둔 상태였으면 풀린 채로 둔다");
        }

        [Test]
        public void CursorHold_DisableEnable_KeepsOriginalCursor()
        {
            var hold = new ResultCursorHold();
            var cursor = Locked;
            hold.Update(true, true, ref cursor);

            hold.Suspend();
            Assert.That(CursorClaims.IsClaimed, Is.False, "꺼진 동안은 쥐지 않는다");

            // 꺼진 동안 다른 쪽이 커서를 다시 잠갔다가, 다시 켜졌을 때 화면이 그대로면 다시 쥐고 푼다.
            cursor = Locked;
            Assert.That(hold.Update(true, true, ref cursor), Is.True);
            Assert.That(cursor.LockState, Is.EqualTo(CursorLockMode.None));
            Assert.That(CursorClaims.IsHeldBy(hold), Is.True);

            // 처음 기억한 커서(잠김)로 되돌린다. 풀린 커서를 다시 기억하지 않는다.
            hold.Update(false, true, ref cursor);
            Assert.That(cursor.LockState, Is.EqualTo(CursorLockMode.Locked));
        }

        [Test]
        public void CursorHold_DisabledThroughNewMatch_RestoresOnEnable()
        {
            var hold = new ResultCursorHold();
            var cursor = Locked;
            hold.Update(true, true, ref cursor);
            hold.Suspend();

            // 꺼진 사이 새 판이 시작됐다. 다시 켜진 첫 프레임에 기억한 커서로 되돌린다.
            Assert.That(hold.Update(false, true, ref cursor), Is.True);
            Assert.That(cursor.LockState, Is.EqualTo(CursorLockMode.Locked));
            Assert.That(hold.Holding, Is.False);
        }

        [Test]
        public void CursorHold_MatchGone_ForgetsWithoutTouchingCursor_ThenNewMatchIsUntouched()
        {
            var hold = new ResultCursorHold();
            var cursor = Locked;
            hold.Update(true, true, ref cursor);

            // 판이 없어졌다(메인으로, 연결 끊김). 커서는 다음 화면의 것이라 그대로 두고 기억을 버린다.
            Assert.That(hold.Update(false, false, ref cursor), Is.False);
            Assert.That(cursor.LockState, Is.EqualTo(CursorLockMode.None));
            Assert.That(CursorClaims.IsClaimed, Is.False);
            Assert.That(hold.Holding, Is.False);

            // 나중에 다른 판이 붙어도 낡은 잠금 상태를 적용하지 않는다.
            Assert.That(hold.Update(false, true, ref cursor), Is.False);
            Assert.That(cursor.LockState, Is.EqualTo(CursorLockMode.None));
        }

        [Test]
        public void CursorHold_DestroyedWhileShown_ReleasesClaim()
        {
            var hold = new ResultCursorHold();
            var cursor = Locked;
            hold.Update(true, true, ref cursor);

            hold.Dispose();

            Assert.That(CursorClaims.IsClaimed, Is.False);
            Assert.That(hold.Holding, Is.False);
        }

        [Test]
        public void CursorClaims_SameOwnerCountsOnce()
        {
            var owner = new object();
            var other = new object();

            CursorClaims.Acquire(owner);
            CursorClaims.Acquire(owner);
            CursorClaims.Acquire(other);
            CursorClaims.Release(owner);
            Assert.That(CursorClaims.IsClaimed, Is.True, "다른 쪽이 아직 쥐고 있다");

            CursorClaims.Release(other);
            Assert.That(CursorClaims.IsClaimed, Is.False);
            CursorClaims.Release(other);
            Assert.That(CursorClaims.IsClaimed, Is.False);
        }

        // ---- 가짜 뷰 ----

        private sealed class FakeMatchView : IMatchStateView
        {
            public MatchState State { get; set; }
            public bool IsEnded => State == MatchState.Won || State == MatchState.Lost;
        }

        private sealed class FakeRequests : IMatchRequests
        {
            public bool CanRestart { get; set; }
            public bool CanLeaveToMain { get; set; }
            public int RestartCount { get; private set; }
            public int LeaveCount { get; private set; }

            public void RequestRestart()
            {
                RestartCount++;
            }

            public void RequestLeaveToMain()
            {
                LeaveCount++;
            }
        }

        private sealed class FakeTeammate : ITeammateView
        {
            public FakeTeammate(string name, IUnitView unit)
            {
                Name = name;
                Unit = unit;
            }

            public string Name { get; }
            public IUnitView Unit { get; }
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
            public event Action Damaged { add { } remove { } }
            public event Action Downed { add { } remove { } }
            public event Action Revived { add { } remove { } }
        }

        private sealed class FakeRoundView : IRoundView
        {
            public int Round { get; set; }
            public int RoundCount { get; set; }
            public RoundSection Section { get; set; }
            public float NormalElapsed { get; set; }
        }

        private sealed class FakeAbilitiesView : IAbilitiesView
        {
            public AbilitySlotState Skill1 { get; set; }
            public AbilitySlotState Skill2 { get; set; }
            public AbilitySlotState Ultimate { get; set; }
            public int GaugeCurrent { get; set; }
            public int GaugeMax { get; set; }

            public AbilitySlotState Get(AbilitySlot slot)
            {
                switch (slot)
                {
                    case AbilitySlot.Skill1:
                        return Skill1;
                    case AbilitySlot.Skill2:
                        return Skill2;
                    default:
                        return Ultimate;
                }
            }
        }
    }
}
