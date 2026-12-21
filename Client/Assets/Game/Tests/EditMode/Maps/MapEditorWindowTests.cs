using System;
using System.IO;
using System.Linq;
using Game.Maps.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Game.Maps.Tests
{
    /// <summary>
    /// 맵 편집 창(#205)의 화면과 상관없는 부분: 캔버스 좌표, 손잡이 잡기, 끌어서 정하는 크기·회전, 새 물체 기본 크기,
    /// 파일 저장·밖에서 바뀜 알아보기, 빌더의 창용 결과, 그리고 창과 같은 경로(세션 → 저장 → 파일 → 빌더의 맵 생성)로
    /// 상자를 옮기고 크기를 바꾸면 맵에 반영되는지. 실제 LoadingDock.json과 프리팹은 건드리지 않는다(임시 파일).
    /// </summary>
    public class MapEditorWindowTests
    {
        private const float Tolerance = 1e-4f;

        private string folder;
        private GameObject original;
        private GameObject changed;

        [SetUp]
        public void MakeFolder()
        {
            folder = Path.Combine(Path.GetTempPath(), "MapEditorWindowTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        [TearDown]
        public void CleanUp()
        {
            foreach (var map in new[] { original, changed })
            {
                if (map != null)
                {
                    Object.DestroyImmediate(map);
                }
            }

            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        // ---- 캔버스 좌표 ----

        [Test]
        public void View_CanvasAndPlanRoundTrip()
        {
            var view = new MapView(new Vector2(-2f, 3f), 20f);
            var canvas = view.ToCanvas(new Vector2(10f, 5f));
            Assert.That(canvas.x, Is.EqualTo(240f).Within(Tolerance));
            Assert.That(canvas.y, Is.EqualTo(40f).Within(Tolerance));
            var back = view.ToPlan(canvas);
            Assert.That(back.x, Is.EqualTo(10f).Within(Tolerance));
            Assert.That(back.y, Is.EqualTo(5f).Within(Tolerance));
        }

        [Test]
        public void View_ZoomKeepsThePointUnderTheCursor()
        {
            var view = new MapView(new Vector2(0f, 0f), 10f);
            var cursor = new Vector2(150f, 80f);
            var under = view.ToPlan(cursor);
            var zoomed = view.ZoomAround(cursor, 1.5f);
            Assert.That(zoomed.Zoom, Is.EqualTo(15f).Within(Tolerance));
            Assert.That((zoomed.ToPlan(cursor) - under).magnitude, Is.LessThan(Tolerance));
        }

        [Test]
        public void View_ZoomIsClamped()
        {
            var view = new MapView(Vector2.zero, 10f);
            Assert.That(view.ZoomAround(Vector2.zero, 1000f).Zoom, Is.EqualTo(MapView.MaxZoom));
            Assert.That(view.ZoomAround(Vector2.zero, 0.0001f).Zoom, Is.EqualTo(MapView.MinZoom));
        }

        [Test]
        public void View_PanMovesThePictureWithTheMouse()
        {
            var view = new MapView(new Vector2(5f, 5f), 10f);
            var plan = new Vector2(8f, 9f);
            var before = view.ToCanvas(plan);
            var after = view.Pan(new Vector2(30f, -20f)).ToCanvas(plan);
            Assert.That((after - before - new Vector2(30f, -20f)).magnitude, Is.LessThan(Tolerance));
        }

        [Test]
        public void View_FitShowsTheWholeAreaCentered()
        {
            var area = new MapRect(0f, 0f, 60f, 35f);
            var size = new Vector2(800f, 600f);
            var view = MapView.Fit(area, size, 20f);
            var min = view.ToCanvas(new Vector2(0f, 0f));
            var max = view.ToCanvas(new Vector2(60f, 35f));
            Assert.That(min.x, Is.GreaterThanOrEqualTo(20f - Tolerance));
            Assert.That(max.x, Is.LessThanOrEqualTo(780f + Tolerance));
            Assert.That(min.y, Is.GreaterThanOrEqualTo(20f - Tolerance));
            Assert.That(max.y, Is.LessThanOrEqualTo(580f + Tolerance));
            // 가로가 꽉 차고(60m가 760px) 가운데에 놓인다.
            Assert.That(max.x - min.x, Is.EqualTo(760f).Within(0.01f));
            Assert.That((min.y + max.y) * 0.5f, Is.EqualTo(300f).Within(0.01f));
        }

        // ---- 손잡이 ----

        [Test]
        public void HitGrip_FindsCornersEdgesBodyAndNothing()
        {
            var box = new MapFootprint(new MapRect(10f, 10f, 14f, 12f), 0f);
            const float zoom = 20f;
            Assert.That(MapCanvasMath.HitGrip(box, new Vector2(14.1f, 12.1f), zoom, true), Is.EqualTo(MapGrip.Resize(1, 1)));
            Assert.That(MapCanvasMath.HitGrip(box, new Vector2(10f, 11f), zoom, true), Is.EqualTo(MapGrip.Resize(-1, 0)));
            Assert.That(MapCanvasMath.HitGrip(box, new Vector2(12f, 10.05f), zoom, true), Is.EqualTo(MapGrip.Resize(0, -1)));
            Assert.That(MapCanvasMath.HitGrip(box, new Vector2(12.7f, 11.2f), zoom, true), Is.EqualTo(MapGrip.Body));
            Assert.That(MapCanvasMath.HitGrip(box, new Vector2(20f, 20f), zoom, true), Is.EqualTo(MapGrip.None));
        }

        [Test]
        public void HitGrip_RotateGripOnlyWhenTheKindCanTurn()
        {
            var box = new MapFootprint(new MapRect(10f, 10f, 14f, 12f), 0f);
            const float zoom = 20f;
            var grip = MapCanvasMath.RotateGripPlan(box, zoom);
            // 위쪽 변(y 10)에서 26px = 1.3m 위.
            Assert.That(grip.x, Is.EqualTo(12f).Within(Tolerance));
            Assert.That(grip.y, Is.EqualTo(10f - MapCanvasMath.RotateGripOffsetPixels / zoom).Within(Tolerance));
            Assert.That(MapCanvasMath.HitGrip(box, grip, zoom, true), Is.EqualTo(MapGrip.Rotate));
            Assert.That(MapCanvasMath.HitGrip(box, grip, zoom, false), Is.EqualTo(MapGrip.None));
        }

        [Test]
        public void HitGrip_FollowsTheRotation()
        {
            // 90도 돌리면 로컬 +x 변이 평면도 +y(아래) 쪽으로 간다.
            var box = new MapFootprint(new MapRect(10f, 10f, 14f, 12f), 90f);
            var local = box.ToPlan(box.HalfX, 0f);
            Assert.That(local.x, Is.EqualTo(12f).Within(Tolerance));
            Assert.That(local.y, Is.EqualTo(13f).Within(Tolerance));
            Assert.That(MapCanvasMath.HitGrip(box, local, 20f, true), Is.EqualTo(MapGrip.Resize(1, 0)));
        }

        [Test]
        public void ResizeGrip_RejectsTheCenter()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => MapGrip.Resize(0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => MapGrip.Resize(2, 0));
        }

        // ---- 끌어서 크기 ----

        [Test]
        public void ResizeTarget_RightEdgeKeepsTheLeftEdge()
        {
            var box = new MapFootprint(new MapRect(10f, 10f, 14f, 12f), 0f);
            var (sizeX, sizeY, anchorX, anchorY) =
                MapCanvasMath.ResizeTarget(box, MapGrip.Resize(1, 0), new Vector2(15.5f, 30f), 0.05f, false);
            Assert.That(sizeX, Is.EqualTo(5.5f).Within(Tolerance));
            Assert.That(sizeY, Is.EqualTo(2f).Within(Tolerance));
            Assert.That(anchorX, Is.EqualTo(MapResizeAnchor.Min));
            Assert.That(anchorY, Is.EqualTo(MapResizeAnchor.Center));
        }

        [Test]
        public void ResizeTarget_TopLeftCornerKeepsTheBottomRightCorner()
        {
            var box = new MapFootprint(new MapRect(10f, 10f, 14f, 12f), 0f);
            var (sizeX, sizeY, anchorX, anchorY) =
                MapCanvasMath.ResizeTarget(box, MapGrip.Resize(-1, -1), new Vector2(9f, 8f), 0.05f, false);
            Assert.That(sizeX, Is.EqualTo(5f).Within(Tolerance));
            Assert.That(sizeY, Is.EqualTo(4f).Within(Tolerance));
            Assert.That(anchorX, Is.EqualTo(MapResizeAnchor.Max));
            Assert.That(anchorY, Is.EqualTo(MapResizeAnchor.Max));
        }

        [Test]
        public void ResizeTarget_DraggingPastTheOppositeEdgeStopsAtTheMinimum()
        {
            var box = new MapFootprint(new MapRect(10f, 10f, 14f, 12f), 0f);
            var (sizeX, _, _, _) = MapCanvasMath.ResizeTarget(box, MapGrip.Resize(1, 0), new Vector2(5f, 11f), 0.25f, false);
            Assert.That(sizeX, Is.EqualTo(0.25f));
        }

        [Test]
        public void ResizeTarget_RoundPillarStaysSquare()
        {
            var pillar = new MapFootprint(new MapRect(10f, 10f, 12f, 12f), 0f);
            var (sizeX, sizeY, _, _) = MapCanvasMath.ResizeTarget(pillar, MapGrip.Resize(1, 0), new Vector2(13f, 11f), 0.05f, true);
            Assert.That(sizeX, Is.EqualTo(3f).Within(Tolerance));
            Assert.That(sizeY, Is.EqualTo(3f).Within(Tolerance));
        }

        [Test]
        public void ResizeTarget_RejectsBodyGrip()
        {
            var box = new MapFootprint(new MapRect(10f, 10f, 14f, 12f), 0f);
            Assert.Throws<ArgumentException>(() => MapCanvasMath.ResizeTarget(box, MapGrip.Body, Vector2.zero, 0.05f, false));
        }

        /// <summary>회전된 물체에서도 잡은 쪽의 반대 변이 제자리에 남는다: 계산한 크기를 세션의 ResizeProp에 그대로 넘겨 본다.</summary>
        [TestCase(30f)]
        [TestCase(90f)]
        [TestCase(225f)]
        public void ResizeTarget_OnTurnedProp_KeepsTheOppositeEdgeThroughTheSession(float rotation)
        {
            var session = new MapLayoutEditSession(MapTestLayout.LoadData());
            const string name = "Wooden Crate 2";
            Assert.That(session.RotateProp(name, rotation), Is.True);
            session.TryGetProp(name, out var before);
            var footprint = before.Footprint;
            var fixedEdge = footprint.ToPlan(-footprint.HalfX, 0f);

            // 로컬 +x 변 가운데를 바깥으로 0.8m 끈다.
            var mouse = footprint.ToPlan(footprint.HalfX + 0.8f, 0.3f);
            var (sizeX, sizeY, anchorX, anchorY) =
                MapCanvasMath.ResizeTarget(footprint, MapGrip.Resize(1, 0), mouse, MapLayoutValidator.MinPropSize, false);
            Assert.That(session.ResizeProp(name, sizeX, sizeY, anchorX, anchorY), Is.True);

            session.TryGetProp(name, out var after);
            Assert.That(after.Area.SizeX, Is.EqualTo(before.Area.SizeX + 0.8f).Within(1e-3f));
            Assert.That(after.Area.SizeY, Is.EqualTo(before.Area.SizeY).Within(1e-3f));
            var edgeAfter = after.Footprint.ToPlan(-after.Footprint.HalfX, 0f);
            Assert.That((edgeAfter - fixedEdge).magnitude, Is.LessThan(1e-3f), $"{rotation}도");
        }

        // ---- 끌어서 회전 ----

        [Test]
        public void RotationTowards_PointsTheGripAtTheMouse()
        {
            var center = new Vector2(10f, 10f);
            Assert.That(MapCanvasMath.RotationTowards(center, new Vector2(10f, 5f), 40f), Is.EqualTo(0f).Within(Tolerance));
            Assert.That(MapCanvasMath.RotationTowards(center, new Vector2(15f, 10f), 40f), Is.EqualTo(90f).Within(Tolerance));
            Assert.That(MapCanvasMath.RotationTowards(center, new Vector2(10f, 15f), 40f), Is.EqualTo(180f).Within(Tolerance));
            Assert.That(MapCanvasMath.RotationTowards(center, new Vector2(5f, 10f), 40f), Is.EqualTo(270f).Within(Tolerance));
            // 가운데 위면 그대로.
            Assert.That(MapCanvasMath.RotationTowards(center, center, 40f), Is.EqualTo(40f));
        }

        [Test]
        public void RotationTowards_MatchesTheRotateGripOfTheTurnedProp()
        {
            // 각도 r로 돌린 물체의 회전 손잡이를 가리키면 r이 나와야 손잡이가 마우스를 따라간다.
            foreach (var rotation in new[] { 0f, 15f, 100f, 200f, 315f })
            {
                var box = new MapFootprint(new MapRect(10f, 10f, 14f, 12f), rotation);
                var grip = MapCanvasMath.RotateGripPlan(box, 20f);
                var result = MapCanvasMath.RotationTowards(new Vector2(box.CenterX, box.CenterY), grip, -1f);
                Assert.That(Mathf.DeltaAngle(result, rotation), Is.EqualTo(0f).Within(1e-3f), $"{rotation}도");
            }
        }

        // ---- 같은 자리 다시 누르기 ----

        [Test]
        public void NextCandidate_CyclesAndStartsAtTheFirst()
        {
            var candidates = new[] { "A", "B", "C" };
            Assert.That(MapCanvasMath.NextCandidate(candidates, null), Is.EqualTo("A"));
            Assert.That(MapCanvasMath.NextCandidate(candidates, "A"), Is.EqualTo("B"));
            Assert.That(MapCanvasMath.NextCandidate(candidates, "C"), Is.EqualTo("A"));
            Assert.That(MapCanvasMath.NextCandidate(candidates, "Z"), Is.EqualTo("A"));
            Assert.That(MapCanvasMath.NextCandidate(Array.Empty<string>(), "A"), Is.Null);
        }

        // ---- 새 물체 기본 크기 ----

        [Test]
        public void PropDefaults_FollowTheFirstPropOfTheSameKind()
        {
            var layout = MapTestLayout.Load();
            var first = layout.Props.First(prop => prop.Kind == PropKind.GiftCrate);
            var (sizeX, sizeY, height) = MapPropDefaults.For(layout, PropKind.GiftCrate, 30f, 20f);
            Assert.That(sizeX, Is.EqualTo(first.Area.SizeX));
            Assert.That(sizeY, Is.EqualTo(first.Area.SizeY));
            Assert.That(height, Is.EqualTo(first.Height));
        }

        [Test]
        public void PropDefaults_GantryPillarReachesTheBeamsFromTheFloorBelow()
        {
            var layout = MapTestLayout.Load();
            foreach (var (x, y) in new[] { (5f, 30f), (30f, 18f) })
            {
                var (_, _, height) = MapPropDefaults.For(layout, PropKind.GantryPillar, x, y);
                Assert.That(height, Is.EqualTo(layout.GantryTop - layout.FloorAt(x, y)).Within(Tolerance), $"({x}, {y})");
            }
        }

        [Test]
        public void PropDefaults_WithoutThatKind_UseTheFallbackAndKeepPillarsSquare()
        {
            var data = MapTestLayout.LoadData();
            data.props = data.props.Where(prop => prop.kind != nameof(PropKind.IcePillar)).ToArray();
            var layout = new MapLayout(data);
            var (sizeX, sizeY, height) = MapPropDefaults.For(layout, PropKind.IcePillar, 30f, 20f);
            Assert.That(sizeX, Is.EqualTo(sizeY));
            Assert.That(sizeX, Is.GreaterThan(MapLayoutValidator.MinPropSize));
            Assert.That(height, Is.GreaterThan(MapLayoutValidator.MinPropSize));
        }

        [Test]
        public void PropDefaults_NewPropOfEachKindIsAcceptedByTheSession()
        {
            var session = new MapLayoutEditSession(MapTestLayout.LoadData());
            foreach (PropKind kind in Enum.GetValues(typeof(PropKind)))
            {
                var (sizeX, sizeY, height) = MapPropDefaults.For(session.Layout, kind, 30f, 30f);
                Assert.That(session.AddProp(kind, 30f, 30f, sizeX, sizeY, height), Is.Not.Null, kind.ToString());
            }
        }

        // ---- 파일 ----

        [Test]
        public void FileStore_SaveWritesTheSessionAndClearsDirty()
        {
            var path = CopyLayout();
            var store = new MapLayoutFileStore(path);
            var session = store.Open();
            Assert.That(session.MoveProp("Wooden Crate 2", 25f, 6f), Is.True);
            Assert.That(session.IsDirty, Is.True);

            var saved = store.Save(session);

            Assert.That(session.IsDirty, Is.False);
            Assert.That(File.ReadAllText(path), Is.EqualTo(saved.Json));
            Assert.That(store.ChangedOutside(), Is.False);
            var bytes = File.ReadAllBytes(path);
            Assert.That(bytes.Take(3), Is.Not.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF }), "BOM이 없어야 한다");
        }

        [Test]
        public void FileStore_UnchangedSaveKeepsTheFileByteForByte()
        {
            var path = CopyLayout();
            var before = File.ReadAllBytes(path);
            var store = new MapLayoutFileStore(path);
            store.Save(store.Open());
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
        }

        [Test]
        public void FileStore_SavesEvenWithProblemsAndReportsThem()
        {
            var path = CopyLayout();
            var store = new MapLayoutFileStore(path);
            var session = store.Open();
            session.TryGetProp("Gift Box 2", out var other);
            Assert.That(session.MoveProp("Gift Box 6", other.Area.CenterX, other.Area.CenterY), Is.True);

            var saved = store.Save(session);

            Assert.That(saved.Problems, Is.Not.Empty);
            Assert.That(saved.Problems.Any(issue => issue.ObjectNames.Contains("Gift Box 6")), Is.True);
            Assert.That(File.ReadAllText(path), Is.EqualTo(session.Text));
        }

        [Test]
        public void FileStore_NoticesOutsideChangesUntilAccepted()
        {
            var path = CopyLayout();
            var store = new MapLayoutFileStore(path);
            Assert.That(store.ChangedOutside(), Is.False, "아직 읽지 않았다");
            store.Open();
            Assert.That(store.ChangedOutside(), Is.False);

            File.WriteAllText(path, File.ReadAllText(path).Replace("\"Wooden Crate 2\"", "\"Wooden Crate 2b\""));
            Assert.That(store.ChangedOutside(), Is.True);
            store.AcceptOutsideChange();
            Assert.That(store.ChangedOutside(), Is.False);

            File.Delete(path);
            Assert.That(store.ChangedOutside(), Is.True, "지워진 것도 바뀐 것이다");
        }

        [Test]
        public void FileStore_OpenFailsClearlyForMissingOrBrokenFiles()
        {
            var missing = new MapLayoutFileStore(Path.Combine(folder, "none.json"));
            Assert.That(Assert.Throws<InvalidOperationException>(() => missing.Open()).Message, Does.Contain("없다"));

            var broken = Path.Combine(folder, "broken.json");
            File.WriteAllText(broken, "{ not json");
            var store = new MapLayoutFileStore(broken);
            Assert.That(Assert.Throws<InvalidOperationException>(() => store.Open()).Message, Does.Contain(broken));
            Assert.That(store.KnownText, Is.Null, "읽지 못한 글은 기준으로 삼지 않는다");
        }

        // ---- 빌더의 창용 결과 ----

        [Test]
        public void BuildForEditor_StopsWithProblemsBeforeWritingAnything()
        {
            var path = CopyLayout();
            var store = new MapLayoutFileStore(path);
            var session = store.Open();
            session.TryGetProp("Gift Box 2", out var other);
            session.MoveProp("Gift Box 6", other.Area.CenterX, other.Area.CenterY);
            store.Save(session);
            var watched = new[] { LoadingDockBuilder.MapPrefabPath, LoadingDockBuilder.ScenePath };
            var before = watched.Select(File.ReadAllBytes).ToArray();

            // 쓰기 전 단계만 부른다(실패 경로를 시험하다 실제 프리팹·씬을 덮어쓰지 않게).
            var result = LoadingDockBuilder.CheckForEditor(path, out var layout);

            Assert.That(layout, Is.Null);
            Assert.That(result.Status, Is.EqualTo(MapBuildStatus.Problems));
            Assert.That(result.Problems.Any(problem => problem.Contains("Gift Box 6")), Is.True, string.Join("\n", result.Problems));
            Assert.That(result.Message, Does.Contain(result.Problems.Count.ToString()));
            for (var i = 0; i < watched.Length; i++)
            {
                Assert.That(File.ReadAllBytes(watched[i]), Is.EqualTo(before[i]), watched[i]);
            }
        }

        [Test]
        public void BuildForEditor_ReportsAnUnreadableFileAsFailed()
        {
            var path = Path.Combine(folder, "broken.json");
            File.WriteAllText(path, "{ not json");
            var result = LoadingDockBuilder.CheckForEditor(path, out _);
            Assert.That(result.Status, Is.EqualTo(MapBuildStatus.Failed));
            Assert.That(result.Message, Does.Contain(path));

            var missing = LoadingDockBuilder.CheckForEditor(Path.Combine(folder, "none.json"), out _);
            Assert.That(missing.Status, Is.EqualTo(MapBuildStatus.Failed));

            // 잠겨 읽지 못하는 파일(IOException)도 예외가 아니라 결과다.
            var locked = CopyLayout();
            using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var lockedResult = LoadingDockBuilder.CheckForEditor(locked, out _);
                Assert.That(lockedResult.Status, Is.EqualTo(MapBuildStatus.Failed));
            }
        }

        [Test]
        public void BuildForEditor_GoodFilePassesTheCheckStage()
        {
            var result = LoadingDockBuilder.CheckForEditor(CopyLayout(), out var layout);
            Assert.That(result, Is.Null);
            Assert.That(layout, Is.Not.Null);
        }

        // ---- 완료 조건: 창과 같은 경로 ----

        /// <summary>
        /// 티켓 #205의 완료 조건: 상자 하나를 옮기고 크기를 바꿔 저장하면, 다시 만든 맵에 반영된다.
        /// 창이 쓰는 경로(파일 → 세션 → 저장 → 파일 → 빌더의 배치 읽기 → 맵 생성)를 임시 파일로 그대로 탄다.
        /// </summary>
        [Test]
        public void MoveAndResizeABox_SaveAndRebuild_TheMapShowsIt()
        {
            const string name = "Wooden Crate 2";
            var path = CopyLayout();
            var store = new MapLayoutFileStore(path);
            var session = store.Open();
            session.TryGetProp(name, out var before);

            // 창의 끌기처럼 묶음 하나로 옮기고, 오른쪽 변을 끌어 가로를 0.5m 늘린다(왼쪽 변 고정). 이웃과의 틈 규칙을 지키는 자리다.
            session.BeginGroup($"{name} 옮기기");
            Assert.That(session.MoveProp(name, before.Area.CenterX - 0.25f, before.Area.CenterY + 0.125f), Is.True);
            Assert.That(session.MoveProp(name, before.Area.CenterX - 0.5f, before.Area.CenterY + 0.25f), Is.True);
            session.EndGroup();
            session.TryGetProp(name, out var moved);
            var (sizeX, sizeY, anchorX, anchorY) = MapCanvasMath.ResizeTarget(moved.Footprint, MapGrip.Resize(1, 0),
                new Vector2(moved.Area.MaxX + 0.5f, moved.Area.CenterY), MapLayoutValidator.MinPropSize, false);
            Assert.That(session.ResizeProp(name, sizeX, sizeY, anchorX, anchorY), Is.True);
            Assert.That(session.Problems.Where(issue => issue.ObjectNames.Contains(name)), Is.Empty,
                string.Join("\n", session.Problems.Select(issue => issue.Message)));
            store.Save(session);

            var originalLayout = MapTestLayout.Load();
            var savedLayout = LoadingDockLayoutFile.Load(path);
            original = Create(originalLayout);
            changed = Create(savedLayout);

            var crateBefore = Find(original, $"{MapObjectNames.Crates}/{name}");
            var crateAfter = Find(changed, $"{MapObjectNames.Crates}/{name}");
            // 왼쪽으로 0.5m, 아래로 0.25m 옮긴 뒤 왼쪽 변을 두고 가로를 0.5m 늘려 가운데는 x로 −0.25m, 평면도 y로 +0.25m(유니티 Z로 −0.25m).
            Assert.That(crateAfter.localPosition.x - crateBefore.localPosition.x, Is.EqualTo(-0.25f).Within(1e-3f));
            Assert.That(crateAfter.localPosition.z - crateBefore.localPosition.z, Is.EqualTo(-0.25f).Within(1e-3f));
            Assert.That(crateAfter.localPosition.y, Is.EqualTo(crateBefore.localPosition.y).Within(Tolerance));
            Assert.That(crateAfter.localScale.x / crateBefore.localScale.x,
                Is.EqualTo((before.Area.SizeX + 0.5f) / before.Area.SizeX).Within(1e-3f));
            Assert.That(crateAfter.localScale.z, Is.EqualTo(crateBefore.localScale.z).Within(Tolerance));

            // 다른 상자는 그대로다.
            foreach (Transform other in original.transform.Find(MapObjectNames.Crates))
            {
                if (other.name != name)
                {
                    Assert.That(Find(changed, $"{MapObjectNames.Crates}/{other.name}").localPosition,
                        Is.EqualTo(other.localPosition), other.name);
                }
            }
        }

        private string CopyLayout()
        {
            var path = Path.Combine(folder, "LoadingDock.json");
            File.Copy(MapTestLayout.Path, path);
            return path;
        }

        private static GameObject Create(MapLayout layout)
        {
            var materials = new LoadingDockBuilder.MapMaterials((name, color) => null);
            var woodenCrate = AssetDatabase.LoadAssetAtPath<GameObject>(LoadingDockBuilder.WoodenCratePath);
            var giftCrate = AssetDatabase.LoadAssetAtPath<GameObject>(LoadingDockBuilder.GiftCratePath);
            return LoadingDockBuilder.CreateMapObject(layout, materials, woodenCrate, giftCrate, null, null);
        }

        private static Transform Find(GameObject map, string path)
        {
            var found = map.transform.Find(path);
            Assert.That(found, Is.Not.Null, path);
            return found;
        }
    }
}
