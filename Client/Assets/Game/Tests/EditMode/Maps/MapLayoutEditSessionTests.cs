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

        [Test]
        public void FindObjectNames_PrefersLongerNames_AndRespectsWordEdges()
        {
            var names = new[] { "Wooden Crate 1", "Wooden Crate 1 (Large)", "Gift Box 1", "Gift Box 10", "1.5F" };

            Assert.That(MapLayoutValidator.FindObjectNames("Wooden Crate 1 (Large) (x 1~2)와 Wooden Crate 1 (x 3~4)가 겹친다.", names),
                Is.EqualTo(new[] { "Wooden Crate 1 (Large)", "Wooden Crate 1" }));
            Assert.That(MapLayoutValidator.FindObjectNames("Wooden Crate 1 (Large)의 높이", names),
                Is.EqualTo(new[] { "Wooden Crate 1 (Large)" }));
            Assert.That(MapLayoutValidator.FindObjectNames("Gift Box 10이 1.5F 경계에 걸친다.", names),
                Is.EqualTo(new[] { "Gift Box 10", "1.5F" }));
            Assert.That(MapLayoutValidator.FindObjectNames("Gift Box 1의 높이", names), Is.EqualTo(new[] { "Gift Box 1" }));
            Assert.That(MapLayoutValidator.FindObjectNames("입구 번호가 틀렸다.", names), Is.Empty);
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

        private static MapLayoutEditSession NewSession() => new MapLayoutEditSession(LoadingDockLayoutFile.LoadData());

        private static Prop Get(MapLayoutEditSession session, string name)
        {
            Assert.That(session.TryGetProp(name, out var prop), Is.True, name);
            return prop;
        }

        private static MapPropData Prop(MapLayoutData data, string name) => data.props.Single(prop => prop.name == name);
    }
}
