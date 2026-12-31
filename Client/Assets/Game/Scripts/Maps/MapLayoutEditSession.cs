using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Game.Maps
{
    /// <summary>맵의 층. 보이는 층을 고르는 데에도 쓰므로 여럿을 묶을 수 있다(예: Floor1 | Floor15).</summary>
    [Flags]
    public enum MapFloorLevels
    {
        None = 0,
        Floor1 = 1,
        Floor15 = 2,
        Floor2 = 4,
        All = Floor1 | Floor15 | Floor2,
    }

    /// <summary>크기를 바꿀 때 한 축에서 제자리에 두는 쪽. 물체의 돌리기 전 축 기준(0도면 Min은 왼쪽(x)·위쪽(y) 변).</summary>
    public enum MapResizeAnchor
    {
        Min = -1,
        Center = 0,
        Max = 1,
    }

    /// <summary>저장할 글(배치 파일 JSON)과 그 배치의 검사 문제. 문제가 있어도 글은 만들어진다(MapLayoutEditSession.CreateSaveText).</summary>
    public sealed class MapLayoutSaveText
    {
        public MapLayoutSaveText(string json, IReadOnlyList<MapLayoutIssue> problems)
        {
            Json = json;
            Problems = problems;
        }

        public string Json { get; }
        public IReadOnlyList<MapLayoutIssue> Problems { get; }
    }


    /// <summary>
    /// 맵 배치 편집(#205)의 화면 없는 핵심. 배치 데이터의 작업 사본을 들고 물체 고르기, 편집 명령, 검사, 되돌리기, 저장할 글을 맡는다.
    /// 화면(게임 안 편집 모드든 에디터 창이든)은 평면도 좌표로 이것을 부르고 Layout·Problems를 그린다.
    /// 편집 대상은 물체(props)와 입구의 진입 경로(#362)이고, 층·계단·난간·입구 자리·거점은 Layout으로 읽기만 한다.
    /// <para>
    /// 명령은 바꾸지 못하면(이름이 없음, 크기가 MinPropSize 미만, 좌표가 MaxCoordinate 밖, 돌릴 수 없는 종류, 수가 아님) 아무것도 바꾸지 않고
    /// false(추가·복제는 null)를 돌려준다. 새 상태(데이터, Layout, 글)를 모두 만든 뒤에 한 번에 바꿔 끼우므로, 만드는 도중 실패해도 세션은 그대로다.
    /// 그래서 명령 뒤에도 배치는 늘 MapLayout으로 만들 수 있다(구조 문제가 생기지 않는다). 겹침·틈 같은 배치 규칙 위반은 막지 않고
    /// Problems로 알린다: 편집 중에는 잠깐 규칙을 어기는 상태(옮기는 길에 다른 물체를 지나감)가 흔하기 때문이다.
    /// 결과가 지금과 같은 명령(격자 한 칸 안에서 움직인 드래그 등)은 글을 만들기 전에 걸러 아무 일도 하지 않고 true를 돌려준다.
    /// </para>
    /// <para>
    /// 되돌리기는 명령마다 배치 전체를 글(MapLayoutJson.ToJson)로 남긴다. 배치 파일은 작고(물체 수십 개), 글은 읽고 써도 값이 비트 단위로
    /// 같으므로(MapLayoutJson) 되돌린 배치가 정확히 그 전과 같다. 드래그처럼 이어진 변경은 BeginGroup·EndGroup으로 한 단위로 묶는다.
    /// </para>
    /// <para>
    /// 알림은 둘이다. Changed는 배치(Layout)가 바뀔 때 울린다(Revision이 는다). StateChanged는 IsDirty·CanUndo·CanRedo·UndoLabel·RedoLabel·
    /// IsGroupOpen이 바뀌었을 수 있을 때 울린다: 배치가 바뀔 때(Changed 다음)와, 배치는 그대로인 MarkSaved·BeginGroup·EndGroup·CancelGroup 뒤.
    /// 화면은 Changed로 맵을 다시 그리고 StateChanged로 버튼과 저장 표시를 고친다.
    /// </para>
    /// </summary>
    public sealed class MapLayoutEditSession
    {
        // 이보다 잘게 격자에 맞추는 것은 맞추지 않는 것으로 본다(decimal 셈이 넘치지 않게도 한다).
        private const float MinSnapStep = 1e-4f;

        // 크기 손잡이가 한 축만 끌 때, 다른 축에 넘겨받은 크기가 지금 크기와 이만큼 안이면 그 축은 바꾸지 않은 것으로 본다
        // (화면이 Area.SizeX처럼 float 뺄셈으로 구한 값을 넘기면 decimal 크기와 1e-6쯤 다를 수 있다).
        private const float SameSizeTolerance = 1e-4f;

        private readonly List<Step> undo = new List<Step>();
        private readonly List<Step> redo = new List<Step>();

        private MapLayoutData data;
        private string current;
        private string saved;
        private Group group;
        private List<MapLayoutIssue> issues;

        /// <summary>
        /// source의 사본으로 시작한다(source는 바꾸지 않는다). 시작한 상태를 저장된 상태로 본다.
        /// 읽을 수 있는 버전(MapLayoutJson.OldestReadableVersion~CurrentVersion)의 데이터를 Parse와 같은 규칙으로 지금 버전으로 올린다
        /// (버전 1의 회전은 0, 회전은 0 이상 360 미만으로 접는다). 글로 바꿨다 읽지 않고 값을 그대로 옮겨 검사하므로 NaN이 0으로 바뀌어 통과하지 않는다.
        /// 읽을 수 없는 버전이거나 MapLayout으로 만들 수 없는 배치(CheckStructure 문제)면 ArgumentException.
        /// </summary>
        public MapLayoutEditSession(MapLayoutData source)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (source.version < MapLayoutJson.OldestReadableVersion || source.version > MapLayoutJson.CurrentVersion)
            {
                throw new ArgumentException($"버전 {source.version}은 편집할 수 없다. 읽는 버전은 "
                    + $"{MapLayoutJson.OldestReadableVersion}~{MapLayoutJson.CurrentVersion}이다.", nameof(source));
            }

            var copy = source.DeepCopy();
            MapLayoutJson.Upgrade(copy, source.version);
            var problems = MapLayoutValidator.CheckStructure(copy);
            if (problems.Count > 0)
            {
                throw new ArgumentException("편집할 수 없는 배치다. 먼저 파일을 고친다.\n" + string.Join("\n", problems),
                    nameof(source));
            }

            data = copy;
            current = MapLayoutJson.ToJson(copy);
            Layout = new MapLayout(copy);
            saved = current;
        }

        /// <summary>배치가 바뀔 때마다(명령, 되돌리기, 다시 하기, 묶음 취소) 알린다.</summary>
        public event Action Changed;

        /// <summary>되돌리기·다시 하기·저장 표시·묶음 상태가 바뀌었을 수 있을 때 알린다(배치가 바뀔 때도 Changed 다음에 울린다).</summary>
        public event Action StateChanged;

        /// <summary>지금 배치(읽기 전용). 바뀔 때마다 새로 만든다.</summary>
        public MapLayout Layout { get; private set; }

        /// <summary>배치가 바뀔 때마다 1씩 는다. 화면이 다시 그릴지 정하는 데 쓴다.</summary>
        public int Revision { get; private set; }

        /// <summary>
        /// 지금 배치의 글(저장할 글과 같다). CreateSaveText와 달리 검사를 하지 않아 싸다.
        /// 화면이 스크립트 다시 불러오기 뒤 편집 중이던 배치를 되살릴 때 SavedText와 함께 남겨 둔다.
        /// </summary>
        public string Text => current;

        /// <summary>마지막으로 저장했다고 알린(MarkSaved) 글. 시작할 때는 시작한 배치의 글이다.</summary>
        public string SavedText => saved;

        /// <summary>마지막으로 저장한(MarkSaved) 배치와 지금 배치가 다르다. 되돌려서 같아지면 다시 false다.</summary>
        public bool IsDirty => current != saved;

        /// <summary>BeginGroup으로 연 묶음이 있다.</summary>
        public bool IsGroupOpen => group != null;

        public bool CanUndo => undo.Count > 0 || GroupMoved;
        public bool CanRedo => redo.Count > 0 && group == null;

        /// <summary>되돌릴 명령의 이름(예: "Wooden Crate 2 옮기기"). 없으면 null. 열린 묶음이 시작 상태와 다르면 그 묶음 이름이다.</summary>
        public string UndoLabel => GroupMoved ? group.Label : undo.LastOrDefault()?.Label;

        public string RedoLabel => group == null ? redo.LastOrDefault()?.Label : null;

        /// <summary>
        /// 지금 배치의 검사 문제(MapLayoutValidator.ValidateIssues)와 문제마다 걸린 오브젝트 이름. 바뀐 뒤 처음 물을 때 한 번 검사한다.
        /// 이미 만든 Layout으로 검사한다. 빌더만 보는 조건(맵 루트 이름, 개발 라운드의 입구)은 빌더가 빌드할 때 따로 본다.
        /// </summary>
        public IReadOnlyList<MapLayoutIssue> Problems => issues ?? (issues = MapLayoutValidator.ValidateIssues(Layout));

        /// <summary>그 물체가 걸린 문제들.</summary>
        public IReadOnlyList<MapLayoutIssue> ProblemsOf(string name)
        {
            return Problems.Where(issue => issue.ObjectNames.Contains(name)).ToList();
        }

        /// <summary>지금 배치의 사본. 고쳐도 세션에는 반영되지 않는다.</summary>
        public MapLayoutData CopyData()
        {
            return data.DeepCopy();
        }

        // 열린 묶음이 시작 상태와 다르다(되돌릴 것이 있다).
        private bool GroupMoved => group != null && current != group.Before;

        // ---- 고르기 ----

        public bool TryGetProp(string name, out Prop prop)
        {
            foreach (var item in Layout.Props)
            {
                if (item.Name == name)
                {
                    prop = item;
                    return true;
                }
            }

            prop = default;
            return false;
        }

        /// <summary>
        /// 평면도 점의 층. 그 자리 바닥 높이와 가장 가까운 층 높이(floor1, floor15, floor2)다.
        /// 계단 위면 경사면 높이에 가까운 층이 된다(계단 위 물체는 검사 문제이지만 편집 중에는 고를 수 있어야 한다).
        /// </summary>
        public MapFloorLevels LevelAt(float x, float y)
        {
            var height = Layout.FloorAt(x, y);
            var levels = new[]
            {
                (MapFloorLevels.Floor1, Layout.Floor1), (MapFloorLevels.Floor15, Layout.Floor15),
                (MapFloorLevels.Floor2, Layout.Floor2),
            };
            return levels.OrderBy(level => Mathf.Abs(level.Item2 - height)).First().Item1;
        }

        /// <summary>물체가 놓인 층(가운데 자리의 층, LevelAt). 이름이 없으면 None.</summary>
        public MapFloorLevels LevelOf(string name)
        {
            return TryGetProp(name, out var prop) ? LevelAt(prop.Area.CenterX, prop.Area.CenterY) : MapFloorLevels.None;
        }

        /// <summary>
        /// 평면도 점 (x, y)가 돌린 발자국 안(경계 포함)에 드는 물체들. visible에 든 층의 물체만 본다.
        /// 고를 차례: 1) 높은 층(위에서 내려다보면 위층이 위에 보인다), 2) 발자국이 작은 것(큰 물체에 덮인 작은 물체도 고를 수 있게),
        /// 3) 파일에서 뒤에 있는 것(나중에 그려 위에 보인다). 같은 자리를 다시 누를 때 다음 것을 고르는 데 쓴다.
        /// </summary>
        public IReadOnlyList<string> PropsAt(float x, float y, MapFloorLevels visible)
        {
            return Layout.Props
                .Select((prop, index) => (Prop: prop, Index: index))
                .Where(item => item.Prop.Footprint.Contains(x, y))
                .Select(item => (item.Prop, item.Index, Level: LevelAt(item.Prop.Area.CenterX, item.Prop.Area.CenterY)))
                .Where(item => (item.Level & visible) != 0)
                .OrderByDescending(item => item.Level)
                .ThenBy(item => item.Prop.Area.SizeX * item.Prop.Area.SizeY)
                .ThenByDescending(item => item.Index)
                .Select(item => item.Prop.Name)
                .ToList();
        }

        /// <summary>그 자리에서 고를 물체(PropsAt의 첫째). 없으면 null.</summary>
        public string PickProp(float x, float y, MapFloorLevels visible)
        {
            return PropsAt(x, y, visible).FirstOrDefault();
        }

        // ---- 편집 명령 ----

        /// <summary>
        /// 물체를 더한다. 가운데 (centerX, centerY), 돌리기 전 크기 sizeX × sizeY, 높이 height, 회전 0.
        /// 이름은 종류의 기본 이름 뒤에 그 이름으로 쓰인 가장 큰 번호 + 1을 붙인다(예: "Wooden Crate 8").
        /// 다른 오브젝트 이름이나 빌더가 짓는 이름(MapObjectNames)과 겹치면 번호를 올린다.
        /// snap이 0보다 크면 왼쪽·위쪽 변과 크기를 snap 격자에 맞춘다. 더한 물체 이름을 돌려주고, 값이 잘못되면 null.
        /// </summary>
        public string AddProp(PropKind kind, float centerX, float centerY, float sizeX, float sizeY, float height,
            float snap = 0f)
        {
            if (!Enum.IsDefined(typeof(PropKind), kind) || !Usable(centerX) || !Usable(centerY) || !Positive(sizeX)
                || !Positive(sizeY) || !UsableHeight(height) || !UsableStep(snap)
                || !TryPlace(centerX, centerY, (decimal)SnapSize(sizeX, snap), (decimal)SnapSize(sizeY, snap), snap,
                    out var area))
            {
                return null;
            }

            return Insert(new MapPropData { kind = kind.ToString(), area = area, height = height }, name => $"{name} 더하기");
        }

        /// <summary>
        /// 물체를 복제해 가운데 (centerX, centerY)에 놓는다. 종류·크기·높이·회전을 그대로 옮기고 이름은 AddProp처럼 새로 짓는다.
        /// snap은 MoveProp과 같다. 새 이름을 돌려주고, 이름이 없거나 값이 잘못되면 null.
        /// </summary>
        public string DuplicateProp(string name, float centerX, float centerY, float snap = 0f)
        {
            var prop = Find(name);
            if (prop == null || !Usable(centerX) || !Usable(centerY) || !UsableStep(snap)
                || !TryPlace(centerX, centerY, Size(prop.area.minX, prop.area.maxX), Size(prop.area.minY, prop.area.maxY),
                    snap, out var area))
            {
                return null;
            }

            var copy = prop.Copy();
            copy.area = area;
            return Insert(copy, newName => $"{name} 복제({newName})");
        }

        public bool RemoveProp(string name)
        {
            if (Find(name) == null)
            {
                return false;
            }

            return Apply($"{name} 지우기", target => target.props = target.props.Where(prop => prop?.name != name).ToArray());
        }

        /// <summary>
        /// 물체 가운데를 (centerX, centerY)로 옮긴다. 크기와 회전은 그대로다.
        /// snap이 0보다 크면 돌리기 전 사각형의 왼쪽·위쪽 변을 격자에 맞춘다(틈 규칙이 변 사이 거리라 변을 맞추는 편이 쓸모 있다).
        /// </summary>
        public bool MoveProp(string name, float centerX, float centerY, float snap = 0f)
        {
            var prop = Find(name);
            if (prop == null || !Usable(centerX) || !Usable(centerY) || !UsableStep(snap)
                || !TryPlace(centerX, centerY, Size(prop.area.minX, prop.area.maxX), Size(prop.area.minY, prop.area.maxY),
                    snap, out var area))
            {
                return false;
            }

            return SameArea(prop.area, area) || Apply($"{name} 옮기기", target => Find(target, name).area = area);
        }

        /// <summary>
        /// 돌리기 전 크기를 sizeX × sizeY로 바꾼다. anchorX·anchorY 쪽 변(물체의 돌리기 전 축 기준)이 제자리에 남는다:
        /// Center면 가운데 고정, Min이면 작은 쪽 변 고정(손잡이로 반대쪽 변을 끌 때). 돌린 물체도 물체 축을 따라 늘고 준다.
        /// snap이 0보다 크면 바뀐 축의 크기만 격자 간격의 배수(최소 한 칸)로 맞춘다. 지금 크기와 같은 축(SameSizeTolerance 안)은
        /// 그대로 둔다: 한 변만 끄는데 격자에 안 맞던 다른 축이 함께 바뀌면 안 되기 때문이다.
        /// </summary>
        public bool ResizeProp(string name, float sizeX, float sizeY, MapResizeAnchor anchorX = MapResizeAnchor.Center,
            MapResizeAnchor anchorY = MapResizeAnchor.Center, float snap = 0f)
        {
            var prop = Find(name);
            if (prop == null || !Positive(sizeX) || !Positive(sizeY) || !UsableStep(snap))
            {
                return false;
            }

            var oldX = Size(prop.area.minX, prop.area.maxX);
            var oldY = Size(prop.area.minY, prop.area.maxY);
            var newX = Mathf.Abs(sizeX - (float)oldX) <= SameSizeTolerance ? oldX : (decimal)SnapSize(sizeX, snap);
            var newY = Mathf.Abs(sizeY - (float)oldY) <= SameSizeTolerance ? oldY : (decimal)SnapSize(sizeY, snap);
            if (newX == oldX && newY == oldY)
            {
                return true;
            }

            // 고정점(로컬 anchor × 반 크기)이 그대로이려면 가운데가 로컬로 anchor × (옛 반 크기 − 새 반 크기)만큼 움직인다.
            var shiftX = (int)anchorX * (oldX - newX) / 2m;
            var shiftY = (int)anchorY * (oldY - newY) / 2m;
            var centerX = ((decimal)prop.area.minX + (decimal)prop.area.maxX) / 2m;
            var centerY = ((decimal)prop.area.minY + (decimal)prop.area.maxY) / 2m;
            var rotation = MapFootprint.NormalizeRotation(prop.rotation);

            // 90도의 배수는 decimal로 셈해 고정한 변이 소수 오차 없이(유효숫자 7자리) 제자리에 남는다.
            // 로컬 (a, b)는 0도 (a, b), 90도 (−b, a), 180도 (−a, −b), 270도 (b, −a)로 평면도에 놓인다(MapFootprint.ToPlan).
            if (rotation == 0f)
            {
                centerX += shiftX;
                centerY += shiftY;
            }
            else if (rotation == 90f)
            {
                centerX -= shiftY;
                centerY += shiftX;
            }
            else if (rotation == 180f)
            {
                centerX -= shiftX;
                centerY -= shiftY;
            }
            else if (rotation == 270f)
            {
                centerX += shiftY;
                centerY -= shiftX;
            }
            else
            {
                var footprint = new MapFootprint(new MapRect(prop.area.minX, prop.area.minY, prop.area.maxX, prop.area.maxY),
                    rotation);
                var moved = footprint.ToPlan((float)shiftX, (float)shiftY);
                centerX = (decimal)moved.x;
                centerY = (decimal)moved.y;
            }

            var area = Rect(centerX, centerY, newX, newY);
            return area != null && Apply($"{name} 크기 바꾸기", target => Find(target, name).area = area);
        }

        /// <summary>
        /// 회전을 degrees(도, Unity Y축 회전 방향)로 정한다. 0 이상 360 미만으로 접어 적는다.
        /// snapDegrees가 0보다 크면 그 배수로 맞춘다. 돌릴 수 없는 종류(MapLayoutValidator.CanRotate)는 0(360의 배수)으로만 정할 수 있다:
        /// 잘못 돌아 있는 얼음 기둥·갠트리 기둥을 바로 놓을 수 있어야 하기 때문이다.
        /// </summary>
        public bool RotateProp(string name, float degrees, float snapDegrees = 0f)
        {
            var prop = Find(name);
            if (prop == null || !Finite(degrees) || Mathf.Abs(degrees) > MapLayoutValidator.MaxRotation
                || !UsableStep(snapDegrees))
            {
                return false;
            }

            var rotation = MapFootprint.NormalizeRotation(Snap(degrees, snapDegrees));
            if (rotation != 0f && !MapLayoutValidator.CanRotate((PropKind)Enum.Parse(typeof(PropKind), prop.kind)))
            {
                return false;
            }

            return prop.rotation == rotation || Apply($"{name} 돌리기", target => Find(target, name).rotation = rotation);
        }

        public bool SetPropHeight(string name, float height)
        {
            var prop = Find(name);
            if (prop == null || !UsableHeight(height))
            {
                return false;
            }

            return prop.height == height || Apply($"{name} 높이 바꾸기", target => Find(target, name).height = height);
        }

        /// <summary>
        /// 이름을 바꾼다. 비었거나, 제어 문자(줄바꿈, 탭 등)가 들었거나, 다른 오브젝트(층·계단·난간·물체)가 쓰거나,
        /// 빌더가 짓는 이름과 겹치면(MapObjectNames.FindClash) 바꾸지 않고 error에 이유를 담는다. 맵 루트 이름과의 충돌은 빌더가 빌드할 때 본다.
        /// </summary>
        public bool RenameProp(string name, string newName, out string error)
        {
            error = null;
            if (Find(name) == null)
            {
                error = $"물체 '{name}'이 없다.";
                return false;
            }

            if (newName == name)
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(newName))
            {
                error = "이름이 비었다.";
                return false;
            }

            if (newName.Any(char.IsControl))
            {
                error = "이름에 제어 문자(줄바꿈, 탭 등)를 쓸 수 없다. 프리팹 오브젝트 이름과 검사 메시지가 깨진다.";
                return false;
            }

            if (MapLayoutValidator.ObjectNames(data).Contains(newName))
            {
                error = $"'{newName}'은 이미 다른 오브젝트의 이름이다.";
                return false;
            }

            var clash = MapObjectNames.FindClash(newName, RampNames());
            if (clash != null)
            {
                error = $"'{newName}': {clash}.";
                return false;
            }

            if (Apply($"{name} 이름 바꾸기", target => Find(target, name).name = newName))
            {
                return true;
            }

            error = "이 이름으로는 배치를 만들 수 없다.";
            return false;
        }

        // ---- 진입 경로 ----

        /// <summary>
        /// 입구(번호 entrance)의 진입 경로 index 자리에 점을 끼워 넣는다. index는 0부터 지금 점의 수까지.
        /// snap이 0보다 크면 x와 y를 격자에 맞춘다. 입구나 자리가 없거나 값이 잘못되면 false.
        /// </summary>
        public bool InsertPathPoint(int entrance, int index, float x, float y, float snap = 0f)
        {
            var path = FindPath(data, entrance);
            if (path == null || index < 0 || index > path.Length || !TryPoint(x, y, snap, out var point))
            {
                return false;
            }

            return Apply($"입구 {entrance} 경로 점 더하기", target => EditPath(target, entrance, points => points.Insert(index, point)));
        }

        /// <summary>경로 점을 옮긴다. snap은 InsertPathPoint와 같다.</summary>
        public bool MovePathPoint(int entrance, int index, float x, float y, float snap = 0f)
        {
            var path = FindPath(data, entrance);
            if (path == null || index < 0 || index >= path.Length || !TryPoint(x, y, snap, out var point))
            {
                return false;
            }

            return (path[index].x == point.x && path[index].y == point.y)
                || Apply($"입구 {entrance} 경로 점 {index + 1} 옮기기", target => EditPath(target, entrance, points => points[index] = point));
        }

        public bool RemovePathPoint(int entrance, int index)
        {
            var path = FindPath(data, entrance);
            return path != null && index >= 0 && index < path.Length
                && Apply($"입구 {entrance} 경로 점 {index + 1} 지우기", target => EditPath(target, entrance, points => points.RemoveAt(index)));
        }

        /// <summary>경로 점을 모두 지운다. 적은 가장 짧은 길로 간다.</summary>
        public bool ClearPath(int entrance)
        {
            return FindPath(data, entrance) != null
                && Apply($"입구 {entrance} 경로 비우기", target => EditPath(target, entrance, points => points.Clear()));
        }

        private static MapPointData[] FindPath(MapLayoutData source, int entrance)
        {
            var found = source.entrances.FirstOrDefault(item => item.number == entrance);
            return found == null ? null : found.path ?? Array.Empty<MapPointData>();
        }

        private static void EditPath(MapLayoutData target, int entrance, Action<List<MapPointData>> change)
        {
            var points = FindPath(target, entrance).ToList();
            change(points);
            target.entrances.First(item => item.number == entrance).path = points.ToArray();
        }

        private static bool TryPoint(float x, float y, float snap, out MapPointData point)
        {
            point = Usable(x) && Usable(y) && UsableStep(snap) ? new MapPointData { x = Snap(x, snap), y = Snap(y, snap) } : null;
            return point != null && Usable(point.x) && Usable(point.y);
        }

        /// <summary>
        /// 격자 맞춤: value를 step의 가장 가까운 배수로. step이 MinSnapStep(1e-4)보다 작거나 수가 아니면 그대로.
        /// decimal로 셈해 0.1 격자에서 2.3000002 같은 값이 파일에 적히지 않게 한다. decimal이 넘칠 만큼 큰 값도 그대로 둔다.
        /// </summary>
        public static float Snap(float value, float step)
        {
            if (!(step >= MinSnapStep) || !Finite(value) || !Finite(step) || !(Mathf.Abs(value) < 1e20f)
                || !(step < 1e20f))
            {
                return value;
            }

            var size = (decimal)step;
            return (float)(Math.Round((decimal)value / size, MidpointRounding.AwayFromZero) * size);
        }

        // ---- 묶기, 되돌리기 ----

        /// <summary>
        /// 이어진 변경(드래그로 옮기기·크기 바꾸기·돌리기)을 되돌리기 한 단위로 묶기 시작한다. EndGroup까지의 명령이 한 번에 되돌려진다.
        /// 묶음 안에서는 다시 하기를 쓰지 않는다. 이미 묶는 중이면(IsGroupOpen) InvalidOperationException.
        /// </summary>
        public void BeginGroup(string label)
        {
            if (group != null)
            {
                throw new InvalidOperationException($"이미 '{group.Label}' 묶음을 열었다. 먼저 EndGroup이나 CancelGroup을 부른다.");
            }

            group = new Group(label, current, redo.ToArray());
            NotifyState();
        }

        /// <summary>묶음을 닫는다. 묶음 안에서 배치가 바뀌었으면 되돌리기 한 단위로 남긴다. 열린 묶음이 없으면 아무것도 하지 않는다.</summary>
        public void EndGroup()
        {
            if (CloseGroup())
            {
                NotifyState();
            }
        }

        /// <summary>묶음을 닫고 묶음을 열기 전 배치로 돌아간다(드래그 중 취소). 다시 하기 목록도 되살린다.</summary>
        public void CancelGroup()
        {
            if (group == null)
            {
                return;
            }

            var before = group.Before;
            var keptRedo = group.Redo;
            group = null;
            redo.Clear();
            redo.AddRange(keptRedo);
            if (before != current)
            {
                Load(before);
                Notify();
            }
            else
            {
                NotifyState();
            }
        }

        /// <summary>
        /// 마지막 명령(또는 묶음)을 되돌린다. 되돌릴 것이 없으면 false.
        /// 열린 묶음이 시작 상태와 다르면 그 묶음을 되돌린다: 묶음을 닫아 시작 상태로 돌아가고, 다시 하기로 되살릴 수 있다.
        /// 열린 묶음이 비었거나 시작 상태로 돌아와 있으면 묶음을 닫고 그 앞의 명령을 되돌린다. 어느 쪽이든 Undo 뒤에는 묶음이 닫혀 있다.
        /// </summary>
        public bool Undo()
        {
            var closed = CloseGroup();
            if (undo.Count == 0)
            {
                if (closed)
                {
                    NotifyState();
                }

                return false;
            }

            var step = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            redo.Add(new Step(step.Label, current));
            Load(step.Before);
            Notify();
            return true;
        }

        public bool Redo()
        {
            if (group != null || redo.Count == 0)
            {
                return false;
            }

            var step = redo[redo.Count - 1];
            redo.RemoveAt(redo.Count - 1);
            undo.Add(new Step(step.Label, current));
            Load(step.Before);
            Notify();
            return true;
        }

        // ---- 저장 ----

        /// <summary>
        /// 저장할 글(MapLayoutJson.ToJson, 지금 버전)과 지금 배치의 검사 문제를 돌려준다.
        /// 문제가 있어도 글을 준다: 하던 편집을 잃지 않고 저장해 두었다가 이어 고칠 수 있어야 하고,
        /// 문제가 있는 배치는 빌더가 빌드 전 검사에서 멈추므로(LoadingDockBuilder.EnsureBuildable) 맵 프리팹으로 새어 나가지 않는다.
        /// 화면은 Problems가 비어 있지 않으면 저장하면서 경고를 보여 준다.
        /// 파일에 쓰는 일(경로)은 화면 형태마다 달라 부른 쪽이 하고, 쓴 뒤 MarkSaved를 부른다.
        /// </summary>
        public MapLayoutSaveText CreateSaveText()
        {
            return new MapLayoutSaveText(current, Problems);
        }

        /// <summary>
        /// json을 파일에 썼다고 알린다. 그 글과 지금 배치가 같으면 IsDirty가 false가 된다(StateChanged가 울린다).
        /// CreateSaveText 뒤 파일을 쓰는 사이에 편집이 있었으면 그 편집은 저장되지 않은 것으로 남는다.
        /// </summary>
        public void MarkSaved(string json)
        {
            saved = json ?? throw new ArgumentNullException(nameof(json));
            NotifyState();
        }

        // ---- 안쪽 ----

        private sealed class Step
        {
            public readonly string Label;
            public readonly string Before;

            public Step(string label, string before)
            {
                Label = label;
                Before = before;
            }
        }

        private sealed class Group
        {
            public readonly string Label;
            public readonly string Before;
            public readonly Step[] Redo;

            public Group(string label, string before, Step[] redo)
            {
                Label = label;
                Before = before;
                Redo = redo;
            }
        }

        /// <summary>
        /// 열린 묶음을 닫는다. 시작 상태와 다르면 되돌리기 한 단위로 남기고, 같으면(비었거나 제자리로 돌아온 드래그) 남길 것이 없으니
        /// 묶음이 지웠을 수 있는 다시 하기 목록을 되살린다. 닫았으면 true.
        /// </summary>
        private bool CloseGroup()
        {
            if (group == null)
            {
                return false;
            }

            if (current != group.Before)
            {
                undo.Add(new Step(group.Label, group.Before));
            }
            else
            {
                redo.Clear();
                redo.AddRange(group.Redo);
            }

            group = null;
            return true;
        }

        /// <summary>
        /// 배치를 바꾸고 되돌리기를 남긴다. 사본에 change를 하고 새 Layout과 글까지 모두 만든 뒤에 한 번에 바꿔 끼운다.
        /// 만드는 도중 실패하면(구조 문제 등) 아무것도 바꾸지 않고 false. 글이 지금과 같으면 아무것도 남기지 않고 true.
        /// </summary>
        private bool Apply(string label, Action<MapLayoutData> change)
        {
            MapLayoutData next;
            MapLayout layout;
            string after;
            try
            {
                next = data.DeepCopy();
                change(next);
                layout = new MapLayout(next);
                after = MapLayoutJson.ToJson(next);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is FormatException
                || exception is OverflowException || exception is InvalidOperationException)
            {
                return false;
            }

            if (after == current)
            {
                return true;
            }

            if (group == null)
            {
                undo.Add(new Step(label, current));
            }

            redo.Clear();
            data = next;
            current = after;
            Layout = layout;
            issues = null;
            Notify();
            return true;
        }

        /// <summary>물체를 끝에 더한다. 이름은 NewName으로 짓는다. 더한 이름, 실패하면 null.</summary>
        private string Insert(MapPropData prop, Func<string, string> label)
        {
            var name = NewName((PropKind)Enum.Parse(typeof(PropKind), prop.kind));
            prop.name = name;
            return Apply(label(name), target => target.props = (target.props ?? Array.Empty<MapPropData>()).Append(prop).ToArray())
                ? name
                : null;
        }

        /// <summary>되돌리기·다시 하기의 글을 지금 배치로 읽는다. 세션이 쓴 글이라 늘 읽힌다.</summary>
        private void Load(string json)
        {
            data = MapLayoutJson.Parse(json);
            current = json;
            Layout = new MapLayout(data);
            issues = null;
        }

        private void Notify()
        {
            Revision++;
            Changed?.Invoke();
            NotifyState();
        }

        private void NotifyState()
        {
            StateChanged?.Invoke();
        }

        private MapPropData Find(string name)
        {
            return Find(data, name);
        }

        private static MapPropData Find(MapLayoutData target, string name)
        {
            return name == null ? null : target.props?.FirstOrDefault(prop => prop != null && prop.name == name);
        }

        private string[] RampNames()
        {
            return (data.ramps ?? Array.Empty<MapRampData>()).Where(ramp => ramp != null).Select(ramp => ramp.name)
                .ToArray();
        }

        /// <summary>
        /// 기본 이름 + 번호. 번호는 그 기본 이름으로 쓰인 가장 큰 양의 번호 + 1이다. 부호나 기호가 붙은 것("Wooden Crate -5")과
        /// int로 읽히지 않는 것은 번호로 보지 않고, 가장 큰 번호가 int.MaxValue면 1부터 빈 번호를 찾는다(늘 양수가 나온다).
        /// </summary>
        private string NewName(PropKind kind)
        {
            var stem = BaseName(kind) + " ";
            var names = new HashSet<string>(MapLayoutValidator.ObjectNames(data));
            var largest = names.Where(name => name.StartsWith(stem, StringComparison.Ordinal))
                .Select(name => int.TryParse(name.Substring(stem.Length), NumberStyles.None, CultureInfo.InvariantCulture,
                    out var value) ? value : 0)
                .DefaultIfEmpty(0).Max();
            var number = largest < int.MaxValue ? largest + 1 : 1;
            var ramps = RampNames();
            while (names.Contains(stem + number) || MapObjectNames.FindClash(stem + number, ramps) != null)
            {
                number++;
            }

            return stem + number;
        }

        // 파일에 이미 쓰는 이름의 앞부분과 같게 짓는다.
        private static string BaseName(PropKind kind)
        {
            switch (kind)
            {
                case PropKind.WoodenCrate:
                    return "Wooden Crate";
                case PropKind.GiftCrate:
                    return "Gift Box";
                case PropKind.IcePillar:
                    return "Ice Pillar";
                case PropKind.GantryPillar:
                    return "Gantry Pillar";
                case PropKind.Conveyor:
                    return "Conveyor";
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            }
        }

        /// <summary>가운데와 크기(그대로 쓴다)로 사각형을 만든다. snap이 있으면 왼쪽·위쪽 변을 격자에 맞춘다.</summary>
        private static bool TryPlace(float centerX, float centerY, decimal sizeX, decimal sizeY, float snap,
            out MapRectData area)
        {
            var cx = (decimal)centerX;
            var cy = (decimal)centerY;
            if (snap >= MinSnapStep)
            {
                cx = (decimal)Snap((float)(cx - sizeX / 2m), snap) + sizeX / 2m;
                cy = (decimal)Snap((float)(cy - sizeY / 2m), snap) + sizeY / 2m;
            }

            area = Rect(cx, cy, sizeX, sizeY);
            return area != null;
        }

        /// <summary>
        /// 가운데와 크기로 사각형. 변은 decimal로 셈한다: float는 decimal로 바꿀 때 유효숫자 7자리로 맞춰지므로
        /// 21.65 − 1.35가 20.3으로 깔끔하게 떨어져 파일에 적히는 수가 흔들리지 않는다.
        /// 구조 검사를 통과하지 못할 사각형(가로·세로가 MinPropSize 미만, 좌표가 MaxCoordinate 밖)이면 null.
        /// </summary>
        private static MapRectData Rect(decimal centerX, decimal centerY, decimal sizeX, decimal sizeY)
        {
            var minX = (float)(centerX - sizeX / 2m);
            var maxX = (float)(centerX + sizeX / 2m);
            var minY = (float)(centerY - sizeY / 2m);
            var maxY = (float)(centerY + sizeY / 2m);
            var inRange = new[] { minX, minY, maxX, maxY }.All(value => Mathf.Abs(value) <= MapLayoutValidator.MaxCoordinate);
            var minSize = (decimal)MapLayoutValidator.MinPropSize;
            return inRange && sizeX >= minSize && sizeY >= minSize && maxX > minX && maxY > minY
                ? new MapRectData(minX, minY, maxX, maxY)
                : null;
        }

        private static bool SameArea(MapRectData a, MapRectData b)
        {
            return a.minX == b.minX && a.minY == b.minY && a.maxX == b.maxX && a.maxY == b.maxY;
        }

        private static decimal Size(float min, float max)
        {
            return (decimal)max - (decimal)min;
        }

        // 격자에 맞춘 크기는 적어도 한 칸이다(0이 되면 빈 사각형).
        private static float SnapSize(float size, float snap)
        {
            return snap >= MinSnapStep ? Mathf.Max(Snap(size, snap), snap) : size;
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        // 좌표로 쓸 수 있는 수: 유한하고 절댓값이 MaxCoordinate 이하.
        private static bool Usable(float value)
        {
            return Finite(value) && Mathf.Abs(value) <= MapLayoutValidator.MaxCoordinate;
        }

        private static bool Positive(float value)
        {
            return Usable(value) && value > 0f;
        }

        private static bool UsableHeight(float value)
        {
            return Positive(value) && value >= MapLayoutValidator.MinPropSize;
        }

        // 격자 간격: MinSnapStep보다 작은 수(0, 음수)는 맞추지 않는 것으로 받는다. NaN·무한대·좌표 범위를 넘는 간격은 받지 않는다.
        private static bool UsableStep(float value)
        {
            return Usable(value);
        }
    }
}
