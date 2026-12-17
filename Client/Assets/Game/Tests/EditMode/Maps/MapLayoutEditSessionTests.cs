using System;
using System.Linq;
using Game.Maps.Editor;
using NUnit.Framework;

namespace Game.Maps.Tests
{
    /// <summary>
    /// 맵 편집 세션(#205): 고르기, 편집 명령, 검사 문제와 오브젝트 이름, 되돌리기·묶기, 저장할 글과 dirty.
    /// 하역장 배치 파일의 사본으로 시작한다(파일은 건드리지 않는다).
    /// </summary>
    public class MapLayoutEditSessionTests
    {
        private const float Tolerance = 1e-4f;
        private const string Crate2 = "Wooden Crate 2";

        [Test]
        public void Session_WorksOnACopy_AndStartsClean()
        {
            var data = LoadingDockLayoutFile.LoadData();
            var session = new MapLayoutEditSession(data);
            Prop(data, Crate2).area.minX = 0f;

            Assert.That(Get(session, Crate2).Area.MinX, Is.EqualTo(20.3f));
            Assert.That(session.IsDirty, Is.False);
            Assert.That(session.CanUndo, Is.False);
            Assert.That(session.CanRedo, Is.False);
            Assert.That(session.Problems, Is.Empty);

            // 사본을 고쳐도 세션은 그대로다.
            session.CopyData().props[0].height = 99f;
            Assert.That(session.Layout.Props[0].Height, Is.Not.EqualTo(99f));
        }

        [Test]
        public void Session_RefusesLayoutThatCannotBeBuilt()
        {
            var data = LoadingDockLayoutFile.LoadData();
            data.props[1].name = data.props[2].name;

            Assert.Throws<ArgumentException>(() => new MapLayoutEditSession(data));
        }

        [Test]
        public void Add_NamesAfterTheHighestNumber_AndSkipsNamesInUse()
        {
            var session = NewSession();

            var crate = session.AddProp(PropKind.WoodenCrate, 37f, 22f, 2f, 2f, 2.5f);

            Assert.That(crate, Is.EqualTo("Wooden Crate 8"));
            var added = Get(session, crate);
            Assert.That(added.Kind, Is.EqualTo(PropKind.WoodenCrate));
            Assert.That(added.Area, Is.EqualTo(new MapRect(36f, 21f, 38f, 23f)));
            Assert.That(added.Height, Is.EqualTo(2.5f));
            Assert.That(added.Rotation, Is.EqualTo(0f));
            Assert.That(session.AddProp(PropKind.GiftCrate, 40f, 22f, 1f, 1f, 1f), Is.EqualTo("Gift Box 8"));
            Assert.That(session.AddProp(PropKind.IcePillar, 2f, 30f, 1f, 1f, 3f), Is.EqualTo("Ice Pillar 5"));
            Assert.That(session.AddProp(PropKind.Conveyor, 40f, 26f, 1f, 1f, 0.15f), Is.EqualTo("Conveyor 1"));

            // 다른 종류의 오브젝트(난간)가 쓰는 이름도 건너뛴다.
            var data = LoadingDockLayoutFile.LoadData();
            data.railings.Single(railing => railing.name == "Railing y25").name = "Wooden Crate 8";
            Assert.That(new MapLayoutEditSession(data).AddProp(PropKind.WoodenCrate, 37f, 22f, 2f, 2f, 2f),
                Is.EqualTo("Wooden Crate 9"));
        }

        [Test]
        public void Add_RefusesBadValues_WithoutChangingAnything()
        {
            var session = NewSession();

            Assert.That(session.AddProp(PropKind.WoodenCrate, 37f, 22f, 0f, 2f, 2f), Is.Null);
            Assert.That(session.AddProp(PropKind.WoodenCrate, 37f, 22f, 2f, 2f, -1f), Is.Null);
            Assert.That(session.AddProp(PropKind.WoodenCrate, float.NaN, 22f, 2f, 2f, 2f), Is.Null);
            Assert.That(session.AddProp((PropKind)99, 37f, 22f, 2f, 2f, 2f), Is.Null);

            Assert.That(session.Revision, Is.EqualTo(0));
            Assert.That(session.CanUndo, Is.False);
            Assert.That(session.IsDirty, Is.False);
        }

        [Test]
        public void Snap_PutsEdgesAndSizesOnTheGrid_WithoutFloatNoise()
        {
            // float로 셈하면 Round(2.26 / 0.1) × 0.1 = 2.3000002가 된다.
            Assert.That(MapLayoutEditSession.Snap(2.26f, 0.1f), Is.EqualTo(2.3f));
            Assert.That(MapLayoutEditSession.Snap(2.26f, 0f), Is.EqualTo(2.26f));
            Assert.That(MapLayoutEditSession.Snap(-1.3f, 0.5f), Is.EqualTo(-1.5f));

            var session = NewSession();
            var name = session.AddProp(PropKind.WoodenCrate, 37.13f, 22.26f, 2.12f, 1.93f, 2f, 0.5f);

            // 크기 2.12 → 2, 1.93 → 2. 왼쪽 변 36.13 → 36, 위쪽 변 21.26 → 21.5.
            Assert.That(Get(session, name).Area, Is.EqualTo(new MapRect(36f, 21.5f, 38f, 23.5f)));
        }

        [Test]
        public void Move_KeepsSizeAndRotation_AndSnapsTheLeftTopEdges()
        {
            var session = NewSession();
            Assert.That(session.RotateProp(Crate2, 30f), Is.True);

            Assert.That(session.MoveProp(Crate2, 21.15f, 5f), Is.True);
            var moved = Get(session, Crate2);
            Assert.That(moved.Area, Is.EqualTo(new MapRect(19.8f, 3.7f, 22.5f, 6.3f)));
            Assert.That(moved.Rotation, Is.EqualTo(30f));

            Assert.That(session.MoveProp(Crate2, 21.15f, 5f, 0.5f), Is.True);
            Assert.That(Get(session, Crate2).Area, Is.EqualTo(new MapRect(20f, 3.5f, 22.7f, 6.1f)));

            Assert.That(session.MoveProp("No Such Crate", 1f, 1f), Is.False);
            Assert.That(session.MoveProp(Crate2, float.PositiveInfinity, 1f), Is.False);
        }

        [Test]
        public void Resize_KeepsTheAnchoredSideInPlace()
        {
            var session = NewSession();

            // 가운데 고정.
            Assert.That(session.ResizeProp(Crate2, 3.7f, 2.6f), Is.True);
            Assert.That(Get(session, Crate2).Area, Is.EqualTo(new MapRect(19.8f, 3.7f, 23.5f, 6.3f)));

            // 왼쪽 변(x Min)과 아래쪽 변(y Max) 고정.
            Assert.That(session.ResizeProp(Crate2, 3.2f, 3f, MapResizeAnchor.Min, MapResizeAnchor.Max), Is.True);
            Assert.That(Get(session, Crate2).Area, Is.EqualTo(new MapRect(19.8f, 3.3f, 23f, 6.3f)));

            // 격자 맞춤: 3.26 → 3.5.
            Assert.That(session.ResizeProp(Crate2, 3.26f, 3f, MapResizeAnchor.Min, MapResizeAnchor.Max, 0.5f), Is.True);
            Assert.That(Get(session, Crate2).Area.SizeX, Is.EqualTo(3.5f).Within(Tolerance));
            Assert.That(Get(session, Crate2).Area.MinX, Is.EqualTo(19.8f));

            Assert.That(session.ResizeProp(Crate2, 0f, 3f), Is.False);
            Assert.That(session.ResizeProp(Crate2, -1f, 3f), Is.False);
        }

        [Test]
        public void Resize_OfATurnedProp_FollowsItsOwnAxes()
        {
            var session = NewSession();
            Assert.That(session.RotateProp(Crate2, 90f), Is.True);
            var before = Get(session, Crate2).Footprint;
            var fixedSide = before.ToPlan(-before.HalfX, 0f);

            Assert.That(session.ResizeProp(Crate2, before.Area.SizeX + 1f, before.Area.SizeY, MapResizeAnchor.Min), Is.True);

            // 90도 돌린 물체의 로컬 x축은 평면도 +y다. 로컬 Min 변이 그대로이고 가운데가 +y로 0.5m 간다.
            var after = Get(session, Crate2).Footprint;
            var fixedAfter = after.ToPlan(-after.HalfX, 0f);
            Assert.That(fixedAfter.x, Is.EqualTo(fixedSide.x).Within(Tolerance));
            Assert.That(fixedAfter.y, Is.EqualTo(fixedSide.y).Within(Tolerance));
            Assert.That(after.CenterX, Is.EqualTo(before.CenterX).Within(Tolerance));
            Assert.That(after.CenterY - before.CenterY, Is.EqualTo(0.5f).Within(Tolerance));
        }

        [Test]
        public void Rotate_NormalizesAngles_AndRefusesPillars()
        {
            var session = NewSession();

            Assert.That(session.RotateProp(Crate2, -90f), Is.True);
            Assert.That(Get(session, Crate2).Rotation, Is.EqualTo(270f));
            Assert.That(session.RotateProp(Crate2, 725f), Is.True);
            Assert.That(Get(session, Crate2).Rotation, Is.EqualTo(5f));
            Assert.That(session.RotateProp(Crate2, 37f, 15f), Is.True);
            Assert.That(Get(session, Crate2).Rotation, Is.EqualTo(30f));
            Assert.That(session.RotateProp("Conveyor A", 10f), Is.True);

            var revision = session.Revision;
            Assert.That(session.RotateProp("Ice Pillar 1", 30f), Is.False);
            Assert.That(session.RotateProp("Gantry Pillar A North", 90f), Is.False);
            Assert.That(Get(session, "Ice Pillar 1").Rotation, Is.EqualTo(0f));
            Assert.That(session.Revision, Is.EqualTo(revision));
            Assert.That(session.RotateProp(Crate2, -1e-8f), Is.True);
            Assert.That(Get(session, Crate2).Rotation, Is.EqualTo(0f));
        }

        [Test]
        public void Height_Remove_AndRename()
        {
            var session = NewSession();

            Assert.That(session.SetPropHeight(Crate2, 3f), Is.True);
            Assert.That(Get(session, Crate2).Height, Is.EqualTo(3f));
            Assert.That(session.SetPropHeight(Crate2, 0f), Is.False);

            string error;
            Assert.That(session.RenameProp(Crate2, "Gift Box 1", out error), Is.False);
            Assert.That(error, Does.Contain("이미"));
            Assert.That(session.RenameProp(Crate2, "1.5F", out error), Is.False);
            Assert.That(session.RenameProp(Crate2, MapObjectNames.RevivePoint, out error), Is.False);
            Assert.That(error, Does.Contain("빌더"));
            Assert.That(session.RenameProp(Crate2, "Center Stairs 2F-1F Step 01", out error), Is.False);
            Assert.That(error, Does.Contain("계단"));
            Assert.That(session.RenameProp(Crate2, "Crate/2", out error), Is.False);
            Assert.That(session.RenameProp(Crate2, " ", out error), Is.False);
            Assert.That(session.RenameProp("No Such Crate", "X", out error), Is.False);

            Assert.That(session.RenameProp(Crate2, "Dock Crate", out error), Is.True, error);
            Assert.That(session.TryGetProp(Crate2, out _), Is.False);
            Assert.That(Get(session, "Dock Crate").Height, Is.EqualTo(3f));

            Assert.That(session.RemoveProp("Dock Crate"), Is.True);
            Assert.That(session.TryGetProp("Dock Crate", out _), Is.False);
            Assert.That(session.RemoveProp("Dock Crate"), Is.False);
            Assert.That(session.Layout.Props, Has.Count.EqualTo(23));
        }

        [Test]
        public void Problems_NameTheObjectsInvolved_AndFollowUndo()
        {
            var session = NewSession();
            var target = Get(session, "Gift Box 6").Area;

            session.MoveProp("Gift Box 2", target.CenterX, target.CenterY);

            var overlap = session.Problems.FirstOrDefault(issue => issue.Message.Contains("겹친다")
                && issue.ObjectNames.Contains("Gift Box 2") && issue.ObjectNames.Contains("Gift Box 6"));
            Assert.That(overlap, Is.Not.Null, string.Join("\n", session.Problems));
            Assert.That(session.ProblemsOf("Gift Box 2"), Is.Not.Empty);
            Assert.That(session.ProblemsOf("Wooden Crate 7"), Is.Empty);

            session.Undo();
            Assert.That(session.Problems, Is.Empty);
        }

        /// <summary>
        /// 문제의 오브젝트 이름은 검증기가 문제를 만들 때 붙인다. 이름이 메시지 글자("x", "틈")와 같아도 상관없는 문제에 붙지 않는다.
        /// </summary>
        [Test]
        public void Problems_DoNotAttachNamesThatOnlyAppearAsWordsInTheMessage()
        {
            var session = NewSession();
            Assert.That(session.RenameProp("Wooden Crate 7", "x", out var error), Is.True, error);
            Assert.That(session.RenameProp("Gift Box 1", "틈", out error), Is.True, error);

            // Gift Box 6(x 41.1~43.6)의 오른쪽에 1.2m 띄워 놓는다: 배불뚝이가 못 지나가는 틈.
            Assert.That(session.MoveProp("Gift Box 2", 45.95f, 26.4f), Is.True);

            var gap = session.Problems.FirstOrDefault(issue => issue.Message.Contains("틈 1.20m"));
            Assert.That(gap, Is.Not.Null, string.Join("\n", session.Problems));
            Assert.That(gap.Message, Does.Contain("(x "));
            Assert.That(gap.ObjectNames, Is.EquivalentTo(new[] { "Gift Box 2", "Gift Box 6" }));
            Assert.That(session.ProblemsOf("x"), Is.Empty);
            Assert.That(session.ProblemsOf("틈"), Is.Empty);
        }

        [Test]
        public void Problems_NameFloorsAndRampsToo_ButNotUnnamedThings()
        {
            var session = NewSession();
            Assert.That(session.MoveProp("Gift Box 2", 26f, 17f), Is.True);

            var onRamp = session.Problems.First(issue => issue.Message.Contains("Gift Box 2") && issue.Message.Contains("계단"));
            Assert.That(onRamp.ObjectNames, Does.Contain("Center Stairs 2F-1F"));

            // 거점은 파일에 이름이 없어 물체 이름만 붙는다.
            var gate = session.Layout.Gate;
            Assert.That(session.MoveProp("Gift Box 2", gate.CenterX, gate.CenterY), Is.True);
            var onGate = session.Problems.First(issue => issue.Message.Contains("Gift Box 2")
                && issue.Message.Contains("거점") && issue.Message.Contains("겹친다"));
            Assert.That(onGate.ObjectNames, Is.EqualTo(new[] { "Gift Box 2" }));
        }

        [Test]
        public void UndoRedo_StepByStep()
        {
            var session = NewSession();
            var original = Get(session, Crate2);
            Assert.That(session.Undo(), Is.False);

            session.MoveProp(Crate2, 21.15f, 5f);
            session.ResizeProp(Crate2, 3f, 3f);
            session.RotateProp(Crate2, 30f);
            var final = Get(session, Crate2);
            Assert.That(session.UndoLabel, Is.EqualTo("Wooden Crate 2 돌리기"));

            Assert.That(session.Undo(), Is.True);
            Assert.That(Get(session, Crate2).Rotation, Is.EqualTo(0f));
            Assert.That(session.RedoLabel, Is.EqualTo("Wooden Crate 2 돌리기"));
            session.Undo();
            session.Undo();
            Assert.That(Get(session, Crate2), Is.EqualTo(original));
            Assert.That(session.CanUndo, Is.False);

            Assert.That(session.Redo(), Is.True);
            session.Redo();
            session.Redo();
            Assert.That(Get(session, Crate2), Is.EqualTo(final));
            Assert.That(session.Redo(), Is.False);

            // 되돌린 뒤 새 명령을 하면 다시 하기는 사라진다.
            session.Undo();
            session.SetPropHeight(Crate2, 4f);
            Assert.That(session.CanRedo, Is.False);

            // 아무것도 바꾸지 않은 명령은 되돌리기에 남지 않는다.
            var label = session.UndoLabel;
            Assert.That(session.SetPropHeight(Crate2, 4f), Is.True);
            Assert.That(session.UndoLabel, Is.EqualTo(label));
        }

        [Test]
        public void Group_MakesADragOneUndoStep()
        {
            var session = NewSession();
            var original = Get(session, Crate2);

            session.BeginGroup("상자 끌기");
            for (var i = 1; i <= 5; i++)
            {
                session.MoveProp(Crate2, 21.65f - 0.1f * i, 5f);
            }

            Assert.That(session.UndoLabel, Is.EqualTo("상자 끌기"));
            Assert.Throws<InvalidOperationException>(() => session.BeginGroup("다른 묶음"));
            session.EndGroup();
            var dragged = Get(session, Crate2);
            Assert.That(dragged.Area.CenterX, Is.EqualTo(21.15f).Within(Tolerance));

            Assert.That(session.Undo(), Is.True);
            Assert.That(Get(session, Crate2), Is.EqualTo(original));
            Assert.That(session.CanUndo, Is.False);
            Assert.That(session.Redo(), Is.True);
            Assert.That(Get(session, Crate2), Is.EqualTo(dragged));

            // 바뀐 것이 없는 묶음은 남지 않는다.
            session.BeginGroup("빈 묶음");
            session.EndGroup();
            Assert.That(session.UndoLabel, Is.EqualTo("상자 끌기"));
        }

        [Test]
        public void Group_ThatEndsWhereItStarted_LeavesNoStep_AndKeepsRedo()
        {
            var session = NewSession();
            session.SetPropHeight(Crate2, 3f);
            session.Undo();
            Assert.That(session.CanRedo, Is.True);

            session.BeginGroup("높이 끌기");
            session.SetPropHeight(Crate2, 4f);
            Assert.That(session.CanRedo, Is.False);
            session.SetPropHeight(Crate2, 2.5f);
            session.EndGroup();

            Assert.That(session.CanUndo, Is.False);
            Assert.That(session.CanRedo, Is.True);
            Assert.That(session.IsDirty, Is.False);
        }

        [Test]
        public void CancelGroup_RestoresTheStart_AndUndoClosesAnOpenGroup()
        {
            var session = NewSession();
            var original = Get(session, Crate2);

            session.BeginGroup("상자 끌기");
            session.MoveProp(Crate2, 30f, 5f);
            session.CancelGroup();
            Assert.That(Get(session, Crate2), Is.EqualTo(original));
            Assert.That(session.CanUndo, Is.False);

            session.BeginGroup("상자 끌기");
            session.MoveProp(Crate2, 30f, 5f);
            Assert.That(session.Undo(), Is.True);
            Assert.That(Get(session, Crate2), Is.EqualTo(original));
            Assert.That(session.RedoLabel, Is.EqualTo("상자 끌기"));
        }

        [Test]
        public void Dirty_FollowsTheSavedText()
        {
            var session = NewSession();
            Assert.That(session.IsDirty, Is.False);

            session.MoveProp(Crate2, 21.15f, 5f);
            Assert.That(session.IsDirty, Is.True);
            session.Undo();
            Assert.That(session.IsDirty, Is.False);
            session.Redo();
            Assert.That(session.IsDirty, Is.True);

            var text = session.CreateSaveText();
            session.MarkSaved(text.Json);
            Assert.That(session.IsDirty, Is.False);
            Assert.That(Prop(MapLayoutJson.Parse(text.Json), Crate2).area.minX, Is.EqualTo(19.8f));

            // 저장한 것은 옮긴 뒤의 배치다. 되돌리면 저장한 것과 달라진다.
            session.Undo();
            Assert.That(session.IsDirty, Is.True);
        }

        [Test]
        public void SaveText_IsGivenEvenWithProblems_TogetherWithTheProblems()
        {
            var session = NewSession();
            var target = Get(session, "Gift Box 6").Area;
            session.MoveProp("Gift Box 2", target.CenterX, target.CenterY);

            var text = session.CreateSaveText();

            Assert.That(text.Problems, Is.Not.Empty);
            Assert.That(text.Problems.Any(issue => issue.ObjectNames.Contains("Gift Box 2")), Is.True);
            var saved = MapLayoutJson.Parse(text.Json);
            Assert.That(saved.version, Is.EqualTo(MapLayoutJson.CurrentVersion));
            var moved = Prop(saved, "Gift Box 2").area;
            Assert.That((moved.minX + moved.maxX) * 0.5f, Is.EqualTo(target.CenterX).Within(Tolerance));
            Assert.That((moved.minY + moved.maxY) * 0.5f, Is.EqualTo(target.CenterY).Within(Tolerance));
        }

        [Test]
        public void Pick_UsesTheTurnedFootprint_TheVisibleFloors_AndTheSmallestFirst()
        {
            var session = NewSession();

            Assert.That(session.PickProp(21.65f, 5f, MapFloorLevels.All), Is.EqualTo(Crate2));
            Assert.That(session.PickProp(21.65f, 5f, MapFloorLevels.Floor2), Is.EqualTo(Crate2));
            Assert.That(session.PickProp(21.65f, 5f, MapFloorLevels.Floor1 | MapFloorLevels.Floor15), Is.Null);
            Assert.That(session.PickProp(1f, 1f, MapFloorLevels.All), Is.Null);

            // 큰 상자 안의 작은 상자는 작은 것이 먼저다.
            var small = session.AddProp(PropKind.GiftCrate, 21.65f, 5f, 0.5f, 0.5f, 1f);
            Assert.That(session.PropsAt(21.65f, 5f, MapFloorLevels.All), Is.EqualTo(new[] { small, Crate2 }));

            // 돌린 발자국 기준: 감싸는 사각형 모퉁이는 고르지 않는다.
            var turned = session.AddProp(PropKind.WoodenCrate, 37f, 22f, 2f, 2f, 2f);
            session.RotateProp(turned, 45f);
            Assert.That(session.PickProp(37.9f, 21.1f, MapFloorLevels.All), Is.Null);
            Assert.That(session.PickProp(38.3f, 22f, MapFloorLevels.All), Is.EqualTo(turned));

            // 크기가 같으면 파일에서 뒤에 있는 것(위에 그려진 것)이 먼저다.
            var later = session.AddProp(PropKind.WoodenCrate, 37.5f, 22f, 2f, 2f, 2f);
            Assert.That(session.PropsAt(37.8f, 22f, MapFloorLevels.All), Is.EqualTo(new[] { later, turned }));
        }

        [Test]
        public void Levels_AreFoundFromTheFloorUnderTheProp()
        {
            var session = NewSession();
            var onLanding = session.AddProp(PropKind.GiftCrate, 2.5f, 30f, 1f, 1f, 1f);

            Assert.That(session.LevelOf(Crate2), Is.EqualTo(MapFloorLevels.Floor2));
            Assert.That(session.LevelOf("Wooden Crate 7"), Is.EqualTo(MapFloorLevels.Floor1));
            Assert.That(session.LevelOf(onLanding), Is.EqualTo(MapFloorLevels.Floor15));
            Assert.That(session.LevelOf("No Such Crate"), Is.EqualTo(MapFloorLevels.None));
            Assert.That(session.PickProp(2.5f, 30f, MapFloorLevels.Floor15), Is.EqualTo(onLanding));
            Assert.That(session.PickProp(2.5f, 30f, MapFloorLevels.Floor1 | MapFloorLevels.Floor2), Is.Null);
        }

        [Test]
        public void Changed_IsRaisedOncePerChange()
        {
            var session = NewSession();
            var raised = 0;
            session.Changed += () => raised++;

            session.MoveProp(Crate2, 21.15f, 5f);
            session.MoveProp("No Such Crate", 1f, 1f);
            session.Undo();
            session.Redo();

            Assert.That(raised, Is.EqualTo(3));
            Assert.That(session.Revision, Is.EqualTo(3));
        }

        [Test]
        public void Undo_InsideAGroup_UndoesTheGroup_ClosesIt_AndLaterCommandsAreTheirOwnSteps()
        {
            var session = NewSession();
            var original = Get(session, Crate2);

            session.BeginGroup("상자 끌기");
            session.MoveProp(Crate2, 30f, 5f);
            Assert.That(session.IsGroupOpen, Is.True);
            Assert.That(session.UndoLabel, Is.EqualTo("상자 끌기"));

            Assert.That(session.Undo(), Is.True);
            Assert.That(session.IsGroupOpen, Is.False);
            Assert.That(Get(session, Crate2), Is.EqualTo(original));
            Assert.That(session.RedoLabel, Is.EqualTo("상자 끌기"));

            // 묶음이 닫혔으므로 이어지는 명령은 각각 한 단위이고, 새 묶음도 열 수 있다.
            session.MoveProp(Crate2, 31f, 5f);
            session.SetPropHeight(Crate2, 3f);
            Assert.That(session.UndoLabel, Is.EqualTo("Wooden Crate 2 높이 바꾸기"));
            Assert.That(session.Undo(), Is.True);
            Assert.That(session.UndoLabel, Is.EqualTo("Wooden Crate 2 옮기기"));
            Assert.DoesNotThrow(() => session.BeginGroup("다음 끌기"));
        }

        [Test]
        public void Undo_InsideAGroupThatReturnedToItsStart_UndoesThePreviousCommand()
        {
            var session = NewSession();
            session.SetPropHeight(Crate2, 3f);

            session.BeginGroup("상자 끌기");
            session.MoveProp(Crate2, 30f, 5f);
            session.MoveProp(Crate2, 21.65f, 5f);

            // 묶음이 제자리로 돌아왔으니 되돌릴 것은 그 앞의 높이 바꾸기다. 표시와 동작이 같아야 한다.
            Assert.That(session.CanUndo, Is.True);
            Assert.That(session.UndoLabel, Is.EqualTo("Wooden Crate 2 높이 바꾸기"));
            Assert.That(session.Undo(), Is.True);
            Assert.That(Get(session, Crate2).Height, Is.EqualTo(2.5f));
            Assert.That(session.IsGroupOpen, Is.False);
            Assert.That(session.RedoLabel, Is.EqualTo("Wooden Crate 2 높이 바꾸기"));
        }

        [Test]
        public void Undo_OfAnEmptyGroup_ClosesIt_AndUndoesThePreviousCommandIfAny()
        {
            var session = NewSession();

            session.BeginGroup("빈 묶음");
            Assert.That(session.CanUndo, Is.False);
            Assert.That(session.UndoLabel, Is.Null);
            Assert.That(session.Undo(), Is.False);
            Assert.That(session.IsGroupOpen, Is.False);

            session.SetPropHeight(Crate2, 3f);
            session.BeginGroup("빈 묶음");
            Assert.That(session.UndoLabel, Is.EqualTo("Wooden Crate 2 높이 바꾸기"));
            Assert.That(session.Undo(), Is.True);
            Assert.That(Get(session, Crate2).Height, Is.EqualTo(2.5f));
            Assert.That(session.IsGroupOpen, Is.False);
        }

        [Test]
        public void StateChanged_IsRaisedForSaveAndGroups_WithoutChangingTheLayout()
        {
            var session = NewSession();
            session.MoveProp(Crate2, 21.15f, 5f);
            var state = 0;
            var layout = 0;
            session.StateChanged += () => state++;
            session.Changed += () => layout++;

            session.MarkSaved(session.CreateSaveText().Json);
            Assert.That(session.IsDirty, Is.False);
            Assert.That(state, Is.EqualTo(1));

            session.BeginGroup("묶음");
            Assert.That(session.CanRedo, Is.False);
            session.EndGroup();
            session.BeginGroup("묶음");
            session.CancelGroup();
            Assert.That(state, Is.EqualTo(5));
            Assert.That(layout, Is.EqualTo(0));

            // 배치가 바뀌면 둘 다 울린다.
            session.SetPropHeight(Crate2, 3f);
            Assert.That(layout, Is.EqualTo(1));
            Assert.That(state, Is.EqualTo(6));
        }

        [Test]
        public void Constructor_UpgradesVersion1_ChecksTheSource_AndDoesNotLaunderNaN()
        {
            var old = LoadingDockLayoutFile.LoadData();
            old.version = 1;
            Prop(old, Crate2).rotation = 30f;
            var session = new MapLayoutEditSession(old);
            Assert.That(Get(session, Crate2).Rotation, Is.EqualTo(0f));
            Assert.That(Prop(old, Crate2).rotation, Is.EqualTo(30f));
            Assert.That(MapLayoutJson.Parse(session.CreateSaveText().Json).version, Is.EqualTo(MapLayoutJson.CurrentVersion));

            var future = LoadingDockLayoutFile.LoadData();
            future.version = MapLayoutJson.CurrentVersion + 1;
            Assert.Throws<ArgumentException>(() => new MapLayoutEditSession(future));

            foreach (var change in new Action<MapPropData>[]
                     {
                         prop => prop.rotation = float.NaN, prop => prop.height = float.NaN,
                         prop => prop.area.maxX = float.PositiveInfinity, prop => prop.rotation = 40000f,
                     })
            {
                var data = LoadingDockLayoutFile.LoadData();
                change(Prop(data, Crate2));
                Assert.Throws<ArgumentException>(() => new MapLayoutEditSession(data));
            }

            var turned = LoadingDockLayoutFile.LoadData();
            Prop(turned, Crate2).rotation = -90f;
            Assert.That(Get(new MapLayoutEditSession(turned), Crate2).Rotation, Is.EqualTo(270f));
        }

        [Test]
        public void Commands_RefuseTooThinPropsAndFarCoordinates()
        {
            var session = NewSession();
            var min = MapLayoutValidator.MinPropSize;

            Assert.That(session.AddProp(PropKind.WoodenCrate, 37f, 22f, min * 0.8f, 2f, 2f), Is.Null);
            Assert.That(session.AddProp(PropKind.WoodenCrate, 37f, 22f, 2f, 2f, min * 0.8f), Is.Null);
            Assert.That(session.AddProp(PropKind.WoodenCrate, 37f, 22f, 2f, 2f, 2f, float.NaN), Is.Null);
            Assert.That(session.ResizeProp(Crate2, min * 0.8f, 2f), Is.False);
            Assert.That(session.SetPropHeight(Crate2, min * 0.8f), Is.False);
            Assert.That(session.MoveProp(Crate2, MapLayoutValidator.MaxCoordinate * 2f, 5f), Is.False);
            Assert.That(session.MoveProp(Crate2, 1e30f, 5f, 0.5f), Is.False);
            Assert.That(session.RotateProp(Crate2, 1e10f), Is.False);
            Assert.That(session.Revision, Is.EqualTo(0));

            // 하한 크기는 된다.
            Assert.That(session.AddProp(PropKind.GiftCrate, 37f, 22f, min, min, min), Is.Not.Null);
        }

        [Test]
        public void Snap_IgnoresTinyStepsAndHugeValues()
        {
            Assert.That(MapLayoutEditSession.Snap(2.26f, 1e-5f), Is.EqualTo(2.26f));
            Assert.That(MapLayoutEditSession.Snap(1e30f, 0.1f), Is.EqualTo(1e30f));
            Assert.That(MapLayoutEditSession.Snap(5f, float.PositiveInfinity), Is.EqualTo(5f));
            Assert.That(MapLayoutEditSession.Snap(-1e-8f, 15f), Is.EqualTo(0f));

            var session = NewSession();
            var name = session.AddProp(PropKind.WoodenCrate, 37.13f, 22.26f, 2.12f, 1.93f, 2f, 1e-5f);
            Assert.That(Get(session, name).Area.SizeX, Is.EqualTo(2.12f).Within(Tolerance));
        }

        [Test]
        public void Resize_SnapsOnlyTheAxesThatChange()
        {
            var session = NewSession();
            var before = Get(session, Crate2).Area;

            // 가로만 끈다. 세로(2.6)는 0.5 격자에 맞지 않지만 그대로 남는다. 화면이 float 뺄셈으로 구한 크기를 넘겨도 같다.
            Assert.That(session.ResizeProp(Crate2, 3.26f, before.SizeY, MapResizeAnchor.Min, MapResizeAnchor.Center, 0.5f), Is.True);
            var after = Get(session, Crate2).Area;
            Assert.That(after.MinX, Is.EqualTo(before.MinX));
            Assert.That(after.SizeX, Is.EqualTo(3.5f).Within(Tolerance));
            Assert.That(after.MinY, Is.EqualTo(before.MinY));
            Assert.That(after.MaxY, Is.EqualTo(before.MaxY));

            // 아무 축도 바뀌지 않으면 되돌리기에 남지 않는다.
            var label = session.UndoLabel;
            var revision = session.Revision;
            Assert.That(session.ResizeProp(Crate2, after.SizeX, after.SizeY, snap: 0.5f), Is.True);
            Assert.That(session.Revision, Is.EqualTo(revision));
            Assert.That(session.UndoLabel, Is.EqualTo(label));
        }

        [Test]
        public void Resize_OfATurnedProp_KeepsTheAnchoredSide_At30And180Degrees()
        {
            foreach (var (rotation, anchorX, anchorY) in new[]
                     {
                         (30f, MapResizeAnchor.Center, MapResizeAnchor.Max), (30f, MapResizeAnchor.Min, MapResizeAnchor.Min),
                         (180f, MapResizeAnchor.Min, MapResizeAnchor.Center), (180f, MapResizeAnchor.Center, MapResizeAnchor.Max),
                         (270f, MapResizeAnchor.Max, MapResizeAnchor.Min),
                     })
            {
                var session = NewSession();
                Assert.That(session.RotateProp(Crate2, rotation), Is.True);
                var before = Get(session, Crate2).Footprint;
                var fixedBefore = before.ToPlan((int)anchorX * before.HalfX, (int)anchorY * before.HalfY);

                Assert.That(session.ResizeProp(Crate2, before.Area.SizeX + 1f, before.Area.SizeY + 0.6f, anchorX, anchorY), Is.True);

                var after = Get(session, Crate2).Footprint;
                var fixedAfter = after.ToPlan((int)anchorX * after.HalfX, (int)anchorY * after.HalfY);
                var label = $"{rotation}도, {anchorX}, {anchorY}";
                Assert.That(fixedAfter.x, Is.EqualTo(fixedBefore.x).Within(Tolerance), label);
                Assert.That(fixedAfter.y, Is.EqualTo(fixedBefore.y).Within(Tolerance), label);
                Assert.That(after.Rotation, Is.EqualTo(rotation), label);

                // 가운데는 물체 축을 따라 (anchor × 늘어난 반 크기)의 반대쪽으로 간다.
                var expected = before.ToPlan(-(int)anchorX * 0.5f, -(int)anchorY * 0.3f);
                Assert.That(after.CenterX, Is.EqualTo(expected.x).Within(Tolerance), label);
                Assert.That(after.CenterY, Is.EqualTo(expected.y).Within(Tolerance), label);
            }
        }

        [Test]
        public void Rotate_ToZero_IsAllowedForEveryKind_SoAWrongTurnCanBeFixed()
        {
            var data = LoadingDockLayoutFile.LoadData();
            Prop(data, "Ice Pillar 1").rotation = 30f;
            var session = new MapLayoutEditSession(data);
            Assert.That(session.ProblemsOf("Ice Pillar 1"), Is.Not.Empty);

            Assert.That(session.RotateProp("Ice Pillar 1", 45f), Is.False);
            Assert.That(session.RotateProp("Ice Pillar 1", 360f), Is.True);
            Assert.That(Get(session, "Ice Pillar 1").Rotation, Is.EqualTo(0f));
            Assert.That(session.Problems, Is.Empty);
            Assert.That(session.RotateProp("Gantry Pillar A North", 0f), Is.True);
        }

        [Test]
        public void Rename_RefusesControlCharacters()
        {
            var session = NewSession();

            Assert.That(session.RenameProp(Crate2, "Crate\n2", out var error), Is.False);
            Assert.That(error, Does.Contain("제어 문자"));
            Assert.That(session.RenameProp(Crate2, "Crate\t2", out _), Is.False);
            Assert.That(session.Revision, Is.EqualTo(0));
            Assert.That(session.TryGetProp(Crate2, out _), Is.True);
        }

        [Test]
        public void NewNames_AreAlwaysPositive_EvenWithNegativeOrHugeNumbersInUse()
        {
            var session = NewSession();
            Assert.That(session.RenameProp("Wooden Crate 7", "Wooden Crate -5", out var error), Is.True, error);
            Assert.That(session.AddProp(PropKind.WoodenCrate, 37f, 22f, 2f, 2f, 2f), Is.EqualTo("Wooden Crate 7"));

            Assert.That(session.RenameProp("Wooden Crate 6", $"Wooden Crate {int.MaxValue}", out error), Is.True, error);
            var name = session.AddProp(PropKind.WoodenCrate, 37f, 26f, 1f, 1f, 1f);
            Assert.That(name, Does.Match(@"^Wooden Crate [1-9][0-9]*$"));
            Assert.That(name, Is.Not.EqualTo($"Wooden Crate {int.MaxValue}"));
            Assert.That(session.Layout.Props.Count(prop => prop.Name == name), Is.EqualTo(1));
        }

        [Test]
        public void Duplicate_CopiesKindSizeHeightAndRotation_UnderANewName()
        {
            var session = NewSession();
            session.RotateProp(Crate2, 30f);
            session.SetPropHeight(Crate2, 3f);
            var source = Get(session, Crate2);

            var copy = session.DuplicateProp(Crate2, 38f, 21f);

            Assert.That(copy, Is.EqualTo("Wooden Crate 8"));
            var made = Get(session, copy);
            Assert.That(made.Kind, Is.EqualTo(source.Kind));
            Assert.That(made.Rotation, Is.EqualTo(30f));
            Assert.That(made.Height, Is.EqualTo(3f));
            Assert.That(made.Area.SizeX, Is.EqualTo(source.Area.SizeX).Within(Tolerance));
            Assert.That(made.Area.SizeY, Is.EqualTo(source.Area.SizeY).Within(Tolerance));
            Assert.That(made.Area.CenterX, Is.EqualTo(38f).Within(Tolerance));
            Assert.That(made.Area.CenterY, Is.EqualTo(21f).Within(Tolerance));
            Assert.That(Get(session, Crate2), Is.EqualTo(source));
            Assert.That(session.UndoLabel, Does.Contain("복제"));

            Assert.That(session.DuplicateProp("No Such Crate", 1f, 1f), Is.Null);
            session.Undo();
            Assert.That(session.TryGetProp(copy, out _), Is.False);
        }

        [Test]
        public void SameResult_IsFilteredBeforeAnythingIsRecorded()
        {
            var session = NewSession();
            session.BeginGroup("격자 끌기");
            var changed = 0;
            session.Changed += () => changed++;

            // 0.5 격자에서 한 칸 안의 움직임은 결과가 같다.
            session.MoveProp(Crate2, 21.65f, 5f, 0.5f);
            var first = changed;
            session.MoveProp(Crate2, 21.7f, 4.9f, 0.5f);
            session.MoveProp(Crate2, 21.6f, 4.85f, 0.5f);

            Assert.That(changed, Is.EqualTo(first));
            session.EndGroup();
        }

        [Test]
        public void Layout_ToPlan_IsTheInverseOfToUnity()
        {
            var layout = NewSession().Layout;
            var plan = layout.ToPlan(layout.ToUnity(12.5f, 7.25f, 6.3f));

            Assert.That(plan.x, Is.EqualTo(12.5f).Within(Tolerance));
            Assert.That(plan.y, Is.EqualTo(7.25f).Within(Tolerance));

            var footprint = new MapFootprint(new MapRect(10f, 20f, 14f, 21f), 30f);
            var local = footprint.ToLocal(footprint.ToPlan(1.5f, -0.25f).x, footprint.ToPlan(1.5f, -0.25f).y);
            Assert.That(local.x, Is.EqualTo(1.5f).Within(Tolerance));
            Assert.That(local.y, Is.EqualTo(-0.25f).Within(Tolerance));
        }

        private static MapLayoutEditSession NewSession() => new MapLayoutEditSession(LoadingDockLayoutFile.LoadData());

        private static Prop Get(MapLayoutEditSession session, string name)
        {
            Assert.That(session.TryGetProp(name, out var prop), Is.True, name);
            return prop;
        }

        private static MapPropData Prop(MapLayoutData data, string name) => data.props.Single(prop => prop.name == name);
    }
}
