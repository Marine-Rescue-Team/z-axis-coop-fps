using System;
using System.Collections.Generic;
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

    /// <summary>검사 문제 하나와 그 메시지에 나온 배치 오브젝트 이름들(MapLayoutValidator.FindObjectNames).</summary>
    public sealed class MapLayoutIssue
    {
        public MapLayoutIssue(string message, IReadOnlyList<string> objectNames)
        {
            Message = message;
            ObjectNames = objectNames;
        }

        public string Message { get; }
        public IReadOnlyList<string> ObjectNames { get; }

        public override string ToString() => Message;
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
    /// 편집 대상은 물체(props)뿐이고, 층·계단·난간·입구·거점은 Layout으로 읽기만 한다.
    /// <para>
    /// 명령은 바꾸지 못하면(이름이 없음, 크기가 0 이하, 돌릴 수 없는 종류, 수가 아님) 아무것도 바꾸지 않고 false(추가는 null)를 돌려준다.
    /// 그래서 명령 뒤에도 배치는 늘 MapLayout으로 만들 수 있다(구조 문제가 생기지 않는다). 겹침·틈 같은 배치 규칙 위반은 막지 않고
    /// Problems로 알린다: 편집 중에는 잠깐 규칙을 어기는 상태(옮기는 길에 다른 물체를 지나감)가 흔하기 때문이다.
    /// </para>
    /// <para>
    /// 되돌리기는 명령마다 배치 전체를 글(MapLayoutJson.ToJson)로 남긴다. 배치 파일은 작고(물체 수십 개), 글은 읽고 써도 값이 비트 단위로
    /// 같으므로(MapLayoutJson) 되돌린 배치가 정확히 그 전과 같다. 드래그처럼 이어진 변경은 BeginGroup·EndGroup으로 한 단위로 묶는다.
    /// </para>
    /// </summary>
    public sealed class MapLayoutEditSession
    {
        // 수를 decimal로 다룰 때 넘치지 않을 만큼(맵은 수십 m다).
        private const float MaxCoordinate = 1e6f;

        private readonly List<Step> undo = new List<Step>();
        private readonly List<Step> redo = new List<Step>();

        private MapLayoutData data;
        private string current;
        private string saved;
        private Group group;
        private List<MapLayoutIssue> issues;

        /// <summary>
        /// source의 사본으로 시작한다(source는 바꾸지 않는다). 시작한 상태를 저장된 상태로 본다.
        /// MapLayout으로 만들 수 없는 배치(빈 영역, 모르는 종류, 이름 중복 등 CheckStructure 문제)면 ArgumentException.
        /// </summary>
        public MapLayoutEditSession(MapLayoutData source)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            // 지금 버전의 글로 바꿔 시작한다(옛 버전 데이터도 지금 형식으로 올라온다).
            var json = MapLayoutJson.ToJson(source);
            var problems = MapLayoutValidator.CheckStructure(MapLayoutJson.Parse(json));
            if (problems.Count > 0)
            {
                throw new ArgumentException("편집할 수 없는 배치다. 먼저 파일을 고친다.\n" + string.Join("\n", problems),
                    nameof(source));
            }

            Load(json);
            saved = current;
        }

        /// <summary>배치가 바뀔 때마다(명령, 되돌리기, 다시 하기, 묶음 취소) 알린다.</summary>
        public event Action Changed;

        /// <summary>지금 배치(읽기 전용). 바뀔 때마다 새로 만든다.</summary>
        public MapLayout Layout { get; private set; }

        /// <summary>배치가 바뀔 때마다 1씩 는다. 화면이 다시 그릴지 정하는 데 쓴다.</summary>
        public int Revision { get; private set; }

        /// <summary>마지막으로 저장한(MarkSaved) 배치와 지금 배치가 다르다. 되돌려서 같아지면 다시 false다.</summary>
        public bool IsDirty => current != saved;

        public bool CanUndo => undo.Count > 0 || (group != null && group.Changed);
        public bool CanRedo => redo.Count > 0 && group == null;

        /// <summary>되돌릴 명령의 이름(예: "Wooden Crate 2 옮기기"). 없으면 null.</summary>
        public string UndoLabel => group != null && group.Changed ? group.Label : undo.LastOrDefault()?.Label;

        public string RedoLabel => group == null ? redo.LastOrDefault()?.Label : null;

        /// <summary>
        /// 지금 배치의 검사 문제(MapLayoutValidator.Validate)와 문제마다 나온 오브젝트 이름. 바뀐 뒤 처음 물을 때 한 번 검사한다.
        /// 빌더만 보는 조건(맵 루트 이름, 개발 라운드의 입구)은 빌더가 빌드할 때 따로 본다.
        /// </summary>
        public IReadOnlyList<MapLayoutIssue> Problems
        {
            get
            {
                if (issues == null)
                {
                    var names = MapLayoutValidator.ObjectNames(data).ToArray();
                    issues = MapLayoutValidator.Validate(data)
                        .Select(message => new MapLayoutIssue(message, MapLayoutValidator.FindObjectNames(message, names)))
                        .ToList();
                }

                return issues;
            }
        }

        /// <summary>그 물체 이름이 나온 문제들.</summary>
        public IReadOnlyList<MapLayoutIssue> ProblemsOf(string name)
        {
            return Problems.Where(issue => issue.ObjectNames.Contains(name)).ToList();
        }

        /// <summary>지금 배치의 사본. 고쳐도 세션에는 반영되지 않는다.</summary>
        public MapLayoutData CopyData()
        {
            return MapLayoutJson.Parse(current);
        }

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
                || !Positive(sizeY) || !Positive(height) || !Usable(snap)
                || !TryPlace(centerX, centerY, (decimal)SnapSize(sizeX, snap), (decimal)SnapSize(sizeY, snap), snap,
                    out var area))
            {
                return null;
            }

            var name = NewName(kind);
            Apply($"{name} 더하기", target =>
            {
                var prop = new MapPropData { name = name, kind = kind.ToString(), area = area, height = height };
                target.props = (target.props ?? Array.Empty<MapPropData>()).Append(prop).ToArray();
            });
            return name;
        }

        public bool RemoveProp(string name)
        {
            if (Find(name) == null)
            {
                return false;
            }

            Apply($"{name} 지우기", target => target.props = target.props.Where(prop => prop.name != name).ToArray());
            return true;
        }

        /// <summary>
        /// 물체 가운데를 (centerX, centerY)로 옮긴다. 크기와 회전은 그대로다.
        /// snap이 0보다 크면 돌리기 전 사각형의 왼쪽·위쪽 변을 격자에 맞춘다(틈 규칙이 변 사이 거리라 변을 맞추는 편이 쓸모 있다).
        /// </summary>
        public bool MoveProp(string name, float centerX, float centerY, float snap = 0f)
        {
            var prop = Find(name);
            if (prop == null || !Usable(centerX) || !Usable(centerY) || !Usable(snap)
                || !TryPlace(centerX, centerY, Size(prop.area.minX, prop.area.maxX), Size(prop.area.minY, prop.area.maxY),
                    snap, out var area))
            {
                return false;
            }

            Apply($"{name} 옮기기", target => Find(target, name).area = area);
            return true;
        }

        /// <summary>
        /// 돌리기 전 크기를 sizeX × sizeY로 바꾼다. anchorX·anchorY 쪽 변(물체의 돌리기 전 축 기준)이 제자리에 남는다:
        /// Center면 가운데 고정, Min이면 작은 쪽 변 고정(손잡이로 반대쪽 변을 끌 때). 돌린 물체도 물체 축을 따라 늘고 준다.
        /// snap이 0보다 크면 크기를 격자 간격의 배수(최소 한 칸)로 맞춘다.
        /// </summary>
        public bool ResizeProp(string name, float sizeX, float sizeY, MapResizeAnchor anchorX = MapResizeAnchor.Center,
            MapResizeAnchor anchorY = MapResizeAnchor.Center, float snap = 0f)
        {
            var prop = Find(name);
            if (prop == null || !Positive(sizeX) || !Positive(sizeY) || !Usable(snap))
            {
                return false;
            }

            var newX = (decimal)SnapSize(sizeX, snap);
            var newY = (decimal)SnapSize(sizeY, snap);
            var oldX = Size(prop.area.minX, prop.area.maxX);
            var oldY = Size(prop.area.minY, prop.area.maxY);

            // 고정점(로컬 anchor × 반 크기)이 그대로이려면 가운데가 로컬로 anchor × (옛 반 크기 − 새 반 크기)만큼 움직인다.
            var shiftX = (int)anchorX * (oldX - newX) / 2m;
            var shiftY = (int)anchorY * (oldY - newY) / 2m;
            var centerX = ((decimal)prop.area.minX + (decimal)prop.area.maxX) / 2m;
            var centerY = ((decimal)prop.area.minY + (decimal)prop.area.maxY) / 2m;
            if (Mathf.Repeat(prop.rotation, 360f) == 0f)
            {
                // 돌리지 않은 물체는 decimal로 셈해 고정한 변이 소수 오차 없이(유효숫자 7자리) 제자리에 남는다.
                centerX += shiftX;
                centerY += shiftY;
            }
            else
            {
                var footprint = new MapFootprint(new MapRect(prop.area.minX, prop.area.minY, prop.area.maxX, prop.area.maxY),
                    prop.rotation);
                var moved = footprint.ToPlan((float)shiftX, (float)shiftY);
                centerX = (decimal)moved.x;
                centerY = (decimal)moved.y;
            }

            var area = Rect(centerX, centerY, newX, newY);
            if (area == null)
            {
                return false;
            }

            Apply($"{name} 크기 바꾸기", target => Find(target, name).area = area);
            return true;
        }

        /// <summary>
        /// 회전을 degrees(도, Unity Y축 회전 방향)로 정한다. 0 이상 360 미만으로 맞춰 적는다.
        /// snapDegrees가 0보다 크면 그 배수로 맞춘다. 돌릴 수 없는 종류(MapLayoutValidator.CanRotate)면 false.
        /// </summary>
        public bool RotateProp(string name, float degrees, float snapDegrees = 0f)
        {
            var prop = Find(name);
            if (prop == null || !Usable(degrees) || !Usable(snapDegrees)
                || !MapLayoutValidator.CanRotate((PropKind)Enum.Parse(typeof(PropKind), prop.kind)))
            {
                return false;
            }

            // + 0f는 −0을 0으로 바꾼다(파일에 "-0"이 적히지 않게).
            var rotation = Mathf.Repeat(Snap(degrees, snapDegrees), 360f) + 0f;
            Apply($"{name} 돌리기", target => Find(target, name).rotation = rotation);
            return true;
        }

        public bool SetPropHeight(string name, float height)
        {
            if (Find(name) == null || !Positive(height))
            {
                return false;
            }

            Apply($"{name} 높이 바꾸기", target => Find(target, name).height = height);
            return true;
        }

        /// <summary>
        /// 이름을 바꾼다. 비었거나, 다른 오브젝트(층·계단·난간·물체)가 쓰거나, 빌더가 짓는 이름과 겹치면(MapObjectNames.FindClash)
        /// 바꾸지 않고 error에 이유를 담는다. 맵 루트 이름과의 충돌은 빌더가 빌드할 때 본다.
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

            Apply($"{name} 이름 바꾸기", target => Find(target, name).name = newName);
            return true;
        }

        /// <summary>
        /// 격자 맞춤: value를 step의 가장 가까운 배수로. step이 0 이하면 그대로.
        /// decimal로 셈해 0.1 격자에서 2.3000002 같은 값이 파일에 적히지 않게 한다.
        /// </summary>
        public static float Snap(float value, float step)
        {
            if (!(step > 0f) || !Usable(value) || !Usable(step))
            {
                return value;
            }

            var size = (decimal)step;
            return (float)(Math.Round((decimal)value / size, MidpointRounding.AwayFromZero) * size);
        }

        // ---- 묶기, 되돌리기 ----

        /// <summary>
        /// 이어진 변경(드래그로 옮기기·크기 바꾸기·돌리기)을 되돌리기 한 단위로 묶기 시작한다. EndGroup까지의 명령이 한 번에 되돌려진다.
        /// 묶음 안에서는 다시 하기 목록을 쓰지 않는다. 이미 묶는 중이면 InvalidOperationException.
        /// </summary>
        public void BeginGroup(string label)
        {
            if (group != null)
            {
                throw new InvalidOperationException($"이미 '{group.Label}' 묶음을 열었다. 먼저 EndGroup이나 CancelGroup을 부른다.");
            }

            group = new Group(label, current, redo.ToArray());
        }

        /// <summary>묶음을 닫는다. 묶음 안에서 배치가 바뀌었으면 되돌리기 한 단위로 남긴다. 열린 묶음이 없으면 아무것도 하지 않는다.</summary>
        public void EndGroup()
        {
            if (group == null)
            {
                return;
            }

            if (current != group.Before)
            {
                undo.Add(new Step(group.Label, group.Before));
            }
            else if (group.Changed)
            {
                // 바꿨다가 제자리로 돌아온 드래그: 남길 것이 없고, 지웠던 다시 하기 목록을 되살린다.
                redo.Clear();
                redo.AddRange(group.Redo);
            }

            group = null;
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
        }

        /// <summary>마지막 명령(또는 묶음)을 되돌린다. 열린 묶음이 있으면 먼저 닫는다. 되돌릴 것이 없으면 false.</summary>
        public bool Undo()
        {
            EndGroup();
            if (undo.Count == 0)
            {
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
        /// json을 파일에 썼다고 알린다. 그 글과 지금 배치가 같으면 IsDirty가 false가 된다.
        /// CreateSaveText 뒤 파일을 쓰는 사이에 편집이 있었으면 그 편집은 저장되지 않은 것으로 남는다.
        /// </summary>
        public void MarkSaved(string json)
        {
            saved = json ?? throw new ArgumentNullException(nameof(json));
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
            public bool Changed;

            public Group(string label, string before, Step[] redo)
            {
                Label = label;
                Before = before;
                Redo = redo;
            }
        }

        /// <summary>배치를 바꾸고 되돌리기를 남긴다. 실제로 바뀐 것이 없으면 아무것도 남기지 않는다.</summary>
        private void Apply(string label, Action<MapLayoutData> change)
        {
            var before = current;
            change(data);
            var after = MapLayoutJson.ToJson(data);
            if (after == before)
            {
                return;
            }

            if (group == null)
            {
                undo.Add(new Step(label, before));
            }
            else
            {
                group.Changed = true;
            }

            redo.Clear();
            Load(after);
            Notify();
        }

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

        private string NewName(PropKind kind)
        {
            var stem = BaseName(kind) + " ";
            var names = new HashSet<string>(MapLayoutValidator.ObjectNames(data));
            var number = 1 + names.Where(name => name.StartsWith(stem, StringComparison.Ordinal))
                .Select(name => int.TryParse(name.Substring(stem.Length), out var value) ? value : 0)
                .DefaultIfEmpty(0).Max();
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
            if (snap > 0f)
            {
                cx = (decimal)Snap((float)(cx - sizeX / 2m), snap) + sizeX / 2m;
                cy = (decimal)Snap((float)(cy - sizeY / 2m), snap) + sizeY / 2m;
            }

            area = Rect(cx, cy, sizeX, sizeY);
            return area != null;
        }

        /// <summary>
        /// 가운데와 크기로 사각형. 변은 decimal로 셈한다: float는 decimal로 바꿀 때 유효숫자 7자리로 맞춰지므로
        /// 21.65 − 1.35가 20.3으로 깔끔하게 떨어져 파일에 적히는 수가 흔들리지 않는다. 빈 사각형이 되면 null.
        /// </summary>
        private static MapRectData Rect(decimal centerX, decimal centerY, decimal sizeX, decimal sizeY)
        {
            var minX = (float)(centerX - sizeX / 2m);
            var maxX = (float)(centerX + sizeX / 2m);
            var minY = (float)(centerY - sizeY / 2m);
            var maxY = (float)(centerY + sizeY / 2m);
            return maxX > minX && maxY > minY ? new MapRectData(minX, minY, maxX, maxY) : null;
        }

        private static decimal Size(float min, float max)
        {
            return (decimal)max - (decimal)min;
        }

        // 격자에 맞춘 크기는 적어도 한 칸이다(0이 되면 빈 사각형).
        private static float SnapSize(float size, float snap)
        {
            return snap > 0f ? Mathf.Max(Snap(size, snap), snap) : size;
        }

        private static bool Usable(float value)
        {
            return !float.IsNaN(value) && Mathf.Abs(value) < MaxCoordinate;
        }

        private static bool Positive(float value)
        {
            return Usable(value) && value > 0f;
        }
    }
}
