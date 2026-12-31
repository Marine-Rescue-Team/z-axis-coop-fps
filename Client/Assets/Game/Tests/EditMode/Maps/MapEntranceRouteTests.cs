using System;
using System.IO;
using System.Linq;
using Game.Maps.Editor;
using Game.Waves;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Maps.Tests
{
    /// <summary>
    /// 입구의 진입 경로(#362): 편집 명령과 되돌리기, 갈 수 없는 경로의 문제, 편집 창의 누르기·끌기·지우기, 빌더가 맵에 적는 점.
    /// 게임의 길(NavMesh)과 맞는지는 LoadingDockPrefabTests가, 적이 따라가는지는 RouteProgressTests와 GateAttackerDriverTests가 본다.
    /// </summary>
    public class MapEntranceRouteTests
    {
        // 고정 배치의 빈 바닥: 1.5F 가운데와 2F.
        private static readonly Vector2 OnFloor15 = new Vector2(2.7f, 30f);
        private static readonly Vector2 OnFloor2 = new Vector2(12f, 3f);

        private MapLayoutEditSession session;
        private MapEditorWindow window;
        private GameObject map;
        private string folder;

        [SetUp]
        public void SetUp()
        {
            session = new MapLayoutEditSession(MapTestLayout.LoadData());
        }

        [TearDown]
        public void TearDown()
        {
            if (window != null)
            {
                Object.DestroyImmediate(window);
            }

            if (map != null)
            {
                Object.DestroyImmediate(map);
            }

            if (folder != null && Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }

            folder = null;
        }

        // ---- 편집 명령 ----

        [Test]
        public void InsertMoveRemove_ChangeOnlyThatEntrance_AndUndoOneByOne()
        {
            var before = session.Text;
            Assert.That(session.InsertPathPoint(3, 0, 2.71f, 30.02f, 0.25f), Is.True);
            Assert.That(session.InsertPathPoint(3, 0, 20f, 30f), Is.True);
            Assert.That(PathOf(3), Is.EqualTo(new[] { new Vector2(20f, 30f), new Vector2(2.75f, 30f) }));
            Assert.That(PathOf(1), Is.Empty);
            Assert.That(PathOf(2), Is.Empty);

            Assert.That(session.MovePathPoint(3, 1, 3f, 31f), Is.True);
            Assert.That(PathOf(3)[1], Is.EqualTo(new Vector2(3f, 31f)));
            Assert.That(session.RemovePathPoint(3, 0), Is.True);
            Assert.That(PathOf(3), Is.EqualTo(new[] { new Vector2(3f, 31f) }));
            Assert.That(session.ClearPath(3), Is.True);
            Assert.That(PathOf(3), Is.Empty);
            Assert.That(session.UndoLabel, Is.EqualTo("입구 3 경로 비우기"));

            session.Undo();
            session.Undo();
            Assert.That(PathOf(3), Has.Count.EqualTo(2));
            session.Undo();
            session.Undo();
            session.Undo();
            Assert.That(session.Text, Is.EqualTo(before));
            Assert.That(session.IsDirty, Is.False);
        }

        [Test]
        public void WrongEntranceIndexOrValue_ChangesNothing()
        {
            Assert.That(session.InsertPathPoint(4, 0, 10f, 10f), Is.False);
            Assert.That(session.InsertPathPoint(1, 1, 10f, 10f), Is.False);
            Assert.That(session.InsertPathPoint(1, -1, 10f, 10f), Is.False);
            Assert.That(session.InsertPathPoint(1, 0, float.NaN, 10f), Is.False);
            Assert.That(session.InsertPathPoint(1, 0, 1e6f, 10f), Is.False);
            Assert.That(session.MovePathPoint(1, 0, 10f, 10f), Is.False);
            Assert.That(session.RemovePathPoint(1, 0), Is.False);
            Assert.That(session.ClearPath(4), Is.False);
            Assert.That(session.ClearPath(1), Is.True, "이미 비어 있으면 할 일이 없다");
            Assert.That(session.CanUndo, Is.False);
        }

        [Test]
        public void SavedText_KeepsThePath_AndOldFilesReadWithoutOne()
        {
            session.InsertPathPoint(3, 0, OnFloor15.x, OnFloor15.y);
            var text = session.CreateSaveText().Json;
            var read = MapLayoutJson.Parse(text);
            Assert.That(read.entrances[2].path.Single().x, Is.EqualTo(OnFloor15.x));
            Assert.That(read.entrances[2].path.Single().y, Is.EqualTo(OnFloor15.y));
            Assert.That(read.entrances[0].path, Is.Empty);

            // 버전 2 파일에는 경로가 없었다. 키가 있어도 쓰지 않는다.
            var old = MapLayoutJson.Parse(text.Replace("\"version\": 3,", "\"version\": 2,"));
            Assert.That(old.entrances.SelectMany(entrance => entrance.path), Is.Empty);

            var missing = text.Replace("\"path\"", "\"route\"");
            var error = Assert.Throws<FormatException>(() => MapLayoutJson.Parse(missing));
            Assert.That(error.Message, Does.Contain("entrances[0].path가 없다"));
        }

        [Test]
        public void EditingACopyOfTheData_DoesNotChangeTheSession()
        {
            session.InsertPathPoint(1, 0, 10f, 5f);
            session.CopyData().entrances[0].path[0].x = 20f;

            Assert.That(PathOf(1).Single(), Is.EqualTo(new Vector2(10f, 5f)));
            Assert.That(session.CopyData().entrances[0].path[0].x, Is.EqualTo(10f));
        }

        // ---- 길과 문제 ----

        [Test]
        public void Route_GoesThroughThePointsInOrder_AndEndsAtTheGate()
        {
            var shortest = session.Layout.Routes[2];
            session.InsertPathPoint(3, 0, OnFloor15.x, OnFloor15.y);
            var route = session.Layout.Routes[2];

            Assert.That(session.Problems, Is.Empty, string.Join("\n", session.Problems));
            Assert.That(shortest.IsComplete && route.IsComplete, Is.True);
            Assert.That(route.Legs, Has.Count.EqualTo(2));
            Assert.That(route.Legs[0].Last(), Is.EqualTo(OnFloor15));
            Assert.That(route.Legs[1].First(), Is.EqualTo(OnFloor15));
            Assert.That(route.Length, Is.GreaterThan(shortest.Length + 3f), "1.5F로 돌아가면 더 길다");
            var end = route.Legs[1].Last();
            Assert.That(end.x, Is.LessThanOrEqualTo(session.Layout.Gate.MaxX + 1.01f));
            Assert.That(session.Layout.FloorAt(end.x, end.y), Is.EqualTo(session.Layout.Floor2));
        }

        /// <summary>창은 끌 때마다 길을 다시 구한다. 끌기가 버벅이지 않을 만큼 빨라야 한다(넉넉한 상한, 실제 시간은 로그).</summary>
        [Test]
        public void Routes_AreFastEnoughToRecomputeWhileDragging()
        {
            session.InsertPathPoint(3, 0, OnFloor15.x, OnFloor15.y);
            Assert.That(session.Layout.Routes, Has.Count.EqualTo(3));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < 5; i++)
            {
                session.MovePathPoint(3, 0, OnFloor15.x, OnFloor15.y - i * 0.25f - 0.25f);
                Assert.That(session.Layout.Routes, Has.Count.EqualTo(3));
            }

            var each = watch.Elapsed.TotalMilliseconds / 5;
            Debug.Log($"진입 경로 다시 구하기 {each:0}ms");
            Assert.That(each, Is.LessThan(500));
        }

        [Test]
        public void PointWhereNobodyCanStand_IsAProblem_WithTheEntranceAndPoint()
        {
            session.InsertPathPoint(2, 0, OnFloor15.x, OnFloor15.y);
            var pillar = session.Layout.Props.First(prop => prop.Kind == PropKind.IcePillar).Area;
            session.InsertPathPoint(2, 1, pillar.CenterX, pillar.CenterY);

            var issue = session.Problems.Single();
            Assert.That(issue.Message, Does.Contain("입구 2의 경로 점 2").And.Contain("설 수 없다"));
            Assert.That((issue.Entrance, issue.PathPoint), Is.EqualTo((2, 1)));

            session.MovePathPoint(2, 1, OnFloor2.x, OnFloor2.y);
            Assert.That(session.Problems, Is.Empty);
        }

        [TestCase(-5f, 10f)]
        [TestCase(70f, 10f)]
        [TestCase(30f, 40f)]
        public void PointOutsideTheMap_IsAProblem(float x, float y)
        {
            session.InsertPathPoint(1, 0, x, y);
            Assert.That(session.Problems.Single().Message, Does.Contain("설 수 없다"));
        }

        /// <summary>길을 벽처럼 막으면 갈 수 없는 구간을 알리고, 치우면 사라진다.</summary>
        [Test]
        public void BlockedWay_IsAProblem_UntilItIsOpened()
        {
            session.InsertPathPoint(3, 0, OnFloor15.x, OnFloor15.y);
            var ramp = session.Layout.Ramps.Single(item => item.Name == "Stairs 1.5F-1F").Area;
            var wall = session.AddProp(PropKind.WoodenCrate, ramp.MaxX + 1.5f, ramp.CenterY, 1f, ramp.SizeY, 2f);
            var upper = session.Layout.Ramps.Single(item => item.Name == "Stairs 2F-1.5F").Area;
            var second = session.AddProp(PropKind.WoodenCrate, upper.CenterX, upper.MaxY + 1f, upper.SizeX, 1f, 2f);
            Assert.That(wall, Is.Not.Null);
            Assert.That(second, Is.Not.Null);

            var routes = session.Problems.Where(issue => issue.Entrance != 0).ToList();
            Assert.That(routes.Select(issue => issue.Message), Has.Some.Contains("나오는 자리에서 경로 점 1까지"));
            Assert.That(routes.Select(issue => issue.Message), Has.Some.Contains("경로 점 1에서 거점까지"));
            Assert.That(routes.Select(issue => issue.Entrance), Is.All.EqualTo(3));
            Assert.That(session.Layout.Routes[2].IsBroken(0) && session.Layout.Routes[2].IsBroken(1), Is.True);

            session.RemoveProp(wall);
            session.RemoveProp(second);
            Assert.That(session.Problems, Is.Empty);
        }

        [Test]
        public void SpawnInsideTheEntrance_IsNotAProblem()
        {
            var data = MapTestLayout.LoadData();
            data.entranceSpawnX = data.width;

            Assert.That(new MapLayout(data).Routes.All(route => route.IsComplete), Is.True);
        }

        [Test]
        public void HighConveyor_BlocksThePoint_LowOneDoesNot()
        {
            var data = MapTestLayout.LoadData();
            var belt = data.props.First(prop => prop.name == "Conveyor B");
            var point = new MapPointData { x = (belt.area.minX + belt.area.maxX) / 2f, y = (belt.area.minY + belt.area.maxY) / 2f };
            data.entrances[2].path = new[] { point };
            Assert.That(new MapLayout(data).Routes[2].BlockedPoints, Is.Empty);

            belt.height = 3f;
            Assert.That(new MapLayout(data).Routes[2].BlockedPoints, Is.EqualTo(new[] { 0 }));
        }

        [Test]
        public void HugeMap_IsRefusedBeforeRoutesAreComputed()
        {
            var data = MapTestLayout.LoadData();
            data.width = 10000f;

            Assert.That(MapLayoutValidator.StructureIssues(data).Any(issue => issue.Message.Contains("맵 크기")), Is.True);
        }

        [Test]
        public void InsertIndex_FollowsTheNearestLeg()
        {
            session.InsertPathPoint(3, 0, OnFloor15.x, OnFloor15.y);
            var route = session.Layout.Routes[2];

            Assert.That(route.InsertIndexAt(new Vector2(45f, 30f)), Is.EqualTo(0), "나오는 자리와 1.5F 사이");
            Assert.That(route.InsertIndexAt(new Vector2(3f, 18f)), Is.EqualTo(1), "1.5F와 거점 사이");
            var (index, plan) = route.MiddleOfLongestLeg();
            Assert.That(index, Is.EqualTo(0));
            session.InsertPathPoint(3, index, plan.x, plan.y);
            Assert.That(session.Problems, Is.Empty, "가운데에 놓은 점은 늘 길 위다");
        }

        // ---- 창 ----

        [Test]
        public void Window_ShiftClickAdds_DragMovesAsOneStep_DeleteRemoves()
        {
            OpenWindow();
            window.BeginPointer(new Vector2(40f, 30f), Vector2.zero, true);
            window.FinishPointer(new Vector2(40f, 30f), Vector2.zero);
            Assert.That(WindowPath(3), Is.Empty, "입구를 고르지 않으면 더하지 않고 알린다");
            Assert.That(window.LastNotification, Does.Contain("입구를 고르세요"));

            window.SelectRoute(3);
            window.BeginPointer(OnFloor15, Vector2.zero, true);
            window.FinishPointer(OnFloor15, Vector2.zero);
            Assert.That(WindowPath(3), Has.Count.EqualTo(1));
            Assert.That(window.SelectedPoint, Is.EqualTo((3, 0)));

            var start = WindowPath(3)[0];
            window.BeginPointer(start, Vector2.zero, false);
            window.ContinuePointer(new Vector2(3f, 28f), new Vector2(20f, 0f));
            window.ContinuePointer(new Vector2(3f, 27f), new Vector2(40f, 0f));
            window.FinishPointer(new Vector2(3f, 27f), new Vector2(40f, 0f));
            Assert.That(WindowPath(3).Single(), Is.EqualTo(new Vector2(3f, 27f)));
            Assert.That(window.Session.UndoLabel, Is.EqualTo("입구 3 경로 점 1 옮기기"));
            window.Session.Undo();
            Assert.That(WindowPath(3).Single(), Is.EqualTo(start), "끌기 한 번은 되돌리기 한 번");

            window.DeleteSelected();
            Assert.That(WindowPath(3), Is.Empty);
            Assert.That(window.SelectedPoint, Is.EqualTo((3, -1)));
        }

        [Test]
        public void Window_ClickOnAPoint_SelectsItInsteadOfTheProp_AndSelectingAPropDropsIt()
        {
            OpenWindow();
            window.SelectRoute(3);
            window.BeginPointer(OnFloor15, Vector2.zero, true);
            window.FinishPointer(OnFloor15, Vector2.zero);

            window.Select("Wooden Crate 2");
            Assert.That(window.SelectedPoint.Point, Is.EqualTo(-1));

            window.BeginPointer(WindowPath(3)[0], Vector2.zero, false);
            window.FinishPointer(WindowPath(3)[0], Vector2.zero);
            Assert.That(window.Selected, Is.Null);
            Assert.That(window.SelectedPoint, Is.EqualTo((3, 0)));
        }

        [Test]
        public void Window_ProblemOfARoute_SelectsThatPoint()
        {
            OpenWindow();
            window.Session.InsertPathPoint(2, 0, -5f, 10f);
            window.FocusIssue(window.Session.Problems.Single());
            Assert.That(window.SelectedPoint, Is.EqualTo((2, 0)));
        }

        // ---- 완료 조건: 저장하고 다시 만든 맵 ----

        [Test]
        public void SavedPath_IsWrittenOnTheEntranceOfTheRebuiltMap()
        {
            OpenWindow();
            window.Session.InsertPathPoint(3, 0, OnFloor15.x, OnFloor15.y);
            window.Session.InsertPathPoint(3, 1, OnFloor2.x, OnFloor2.y);
            Assert.That(window.SaveNow(), Is.True);

            var layout = LoadingDockLayoutFile.Load(Path.Combine(folder, "Layout.json"));
            var materials = new LoadingDockBuilder.MapMaterials((name, color) => null);
            map = LoadingDockBuilder.CreateMapObject(layout, materials, LoadingDockBuilder.MapModels.Load(), null, null);
            map.transform.position = new Vector3(100f, 5f, -20f);

            Assert.That(RouteOf(1), Is.Empty);
            Assert.That(RouteOf(2), Is.Empty);
            var points = RouteOf(3);
            var expected = new[]
            {
                map.transform.position + layout.ToUnity(OnFloor15.x, OnFloor15.y, layout.Floor15),
                map.transform.position + layout.ToUnity(OnFloor2.x, OnFloor2.y, layout.Floor2),
            };
            Assert.That(points, Has.Length.EqualTo(2));
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.That(Vector3.Distance(points[i], expected[i]), Is.LessThan(1e-3f), $"{points[i]} ≠ {expected[i]}");
            }
        }

        private Vector3[] RouteOf(int entrance)
        {
            return map.transform.Find($"{MapObjectNames.Entrances}/{MapObjectNames.Entrance(entrance)}")
                .GetComponent<EntranceRoute>().WorldPoints();
        }

        private System.Collections.Generic.IReadOnlyList<Vector2> PathOf(int entrance)
        {
            return session.Layout.Entrances.Single(item => item.Number == entrance).Path;
        }

        private System.Collections.Generic.IReadOnlyList<Vector2> WindowPath(int entrance)
        {
            return window.Session.Layout.Entrances.Single(item => item.Number == entrance).Path;
        }

        private void OpenWindow()
        {
            folder = Path.Combine(Path.GetTempPath(), "MapEntranceRouteTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "Layout.json");
            File.Copy(MapTestLayout.Path, path);
            window = ScriptableObject.CreateInstance<MapEditorWindow>();
            window.Ask = (message, ok, cancel, alt) => 0;
            window.UseLayoutFile(path);
            window.FrameAll();
        }
    }
}
