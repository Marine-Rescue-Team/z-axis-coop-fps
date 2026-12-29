using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.Maps
{
    /// <summary>
    /// 검사 문제 하나: 한국어 메시지와 그 문제에 걸린 배치 오브젝트(층 덩어리, 계단, 난간, 물체)의 이름.
    /// 이름은 검증기가 문제를 만들 때 함께 넣는다(메시지 글에서 찾아내지 않는다). 거점·부활 구역·벽처럼 파일에 이름이 없는 것은 빠진다.
    /// </summary>
    public sealed class MapLayoutIssue
    {
        public MapLayoutIssue(string message, IReadOnlyList<string> objectNames, int entrance = 0, int pathPoint = -1)
        {
            Message = message;
            ObjectNames = objectNames;
            Entrance = entrance;
            PathPoint = pathPoint;
        }

        public string Message { get; }
        public IReadOnlyList<string> ObjectNames { get; }

        /// <summary>진입 경로의 문제면 그 입구 번호(1부터). 아니면 0.</summary>
        public int Entrance { get; }

        /// <summary>문제가 된 경로 점(Entrance.Path의 번호). 경로 전체의 문제거나 경로 문제가 아니면 -1.</summary>
        public int PathPoint { get; }

        public override string ToString() => Message;
    }

    /// <summary>
    /// 맵 배치 검사. 데이터만으로 판단할 수 있는 규칙(빈 영역, 겹침, 계단 경사, 난간 높이, 배불뚝이가 끼는 틈 등)을 모았다.
    /// 문제마다 어떤 오브젝트인지 담은 한국어 메시지를 돌려준다. 문제가 없으면 빈 목록이다.
    /// 원천은 문제와 관련 오브젝트 이름을 함께 주는 *Issues API이고, List&lt;string&gt;을 돌려주는 API는 그 메시지만 뽑은 것이다.
    /// 규칙의 한계값(경사 상한, 점프 높이, 틈 범위)은 배치 값이 아니라 규칙이라 여기 코드에 둔다.
    /// </summary>
    public static class MapLayoutValidator
    {
        /// <summary>
        /// 계단 경사의 상한(도). 엠버·적의 CharacterController slopeLimit와 NavMesh 에이전트 최대 경사가 45도라 여유를 둔다.
        /// </summary>
        public const float MaxRampAngle = 33f;

        /// <summary>엠버 점프 높이: jumpSpeed² / (2 × gravity) = 7² / 40 ≈ 1.23m(Data/Heroes/Ember.asset).</summary>
        public const float EmberJumpHeight = 7f * 7f / (2f * 20f);

        /// <summary>
        /// 공중에서도 턱 오르기(CharacterController stepOffset 0.3m)가 적용돼, 플레이에서 1.5m 난간은 점프 정점에서 넘어갔다.
        /// 난간은 바닥에서 점프 높이 + 턱 오르기보다 높아야 한다.
        /// </summary>
        public const float EmberStepOffset = 0.3f;

        /// <summary>배불뚝이 반지름(Potbelly.prefab의 CharacterController).</summary>
        public const float PotbellyRadius = 0.65f;

        // NavMesh(에이전트 반지름 0.5m)는 1m 넘는 틈을 길로 열지만 배불뚝이(반지름 0.65m + 접촉 여유 0.08m)는 1.46m가 있어야 지나간다.
        // 길을 막는 것끼리의 틈이 0.8m 이하(NavMesh도 막힘)이거나 1.8m 이상(배불뚝이도 지나감)이어야 한다.
        // 경계값은 소수 오차를 위해 조금 안쪽만 본다.
        public const float NarrowGapMin = 0.8f;
        public const float NarrowGapMax = 1.8f;
        private const float GapTolerance = 0.01f;

        /// <summary>
        /// 물체의 가장 작은 가로·세로·높이(m). 이보다 얇으면 돌렸을 때 꼭짓점이 소수 반올림으로 뭉개져 발자국과 거리를 셀 수 없고,
        /// 게임에서도 보이지 않는다.
        /// </summary>
        public const float MinPropSize = 0.05f;

        /// <summary>물체 좌표의 절댓값 한계(m). 맵은 수십 m라 이보다 멀면 잘못 적은 값이다. 편집 세션이 decimal로 셈해도 넘치지 않는다.</summary>
        public const float MaxCoordinate = 10000f;

        /// <summary>맵 가로와 세로의 최댓값(m). 경로 검사가 맵 전체를 0.25m 칸으로 나누므로(MapWalkGrid) 잘못 적은 큰 값은 받지 않는다.</summary>
        public const float MaxMapSize = 500f;

        /// <summary>물체 회전의 절댓값 한계(도). 이보다 크면 float로 360의 나머지를 셀 때 각도가 뭉개진다(1e10도 → 0도).</summary>
        public const float MaxRotation = 36000f;

        // 낭떠러지를 볼 때, 발자국을 둘레에서 TouchTolerance만큼 들인 다각형 중 그 높이의 바닥에 덮이지 않은 조각이
        // 이 넓이(m²)보다 크면 걸친 것으로 본다. 들이는 것은 겹침 판정(침투 깊이 > TouchTolerance)과 같은 뜻으로 맞대기를 봐주려는 것이고,
        // 넓이 하한은 소수 오차로 생기는 실오라기를 빼려는 것이다.
        private const float UncoveredAreaTolerance = 1e-6f;

        // 최소 크기를 볼 때의 허용 오차(m). decimal로 정확히 MinPropSize인 크기도 float 변으로 적으면 1e-6쯤 작게 재질 수 있다.
        private const float SizeTolerance = 1e-4f;

        // 높이가 맞는지 볼 때의 허용 오차(m).
        private const float HeightTolerance = 1e-3f;

        // 원기둥(얼음 기둥) 영역이 정사각형인지 볼 때의 허용 오차.
        private const float SquareTolerance = 1e-3f;

        /// <summary>데이터를 모두 검사한다. 구조가 잘못됐으면(빈 영역, 빠진 값) 그 문제만 돌려준다.</summary>
        public static List<string> Validate(MapLayoutData data) => Messages(ValidateIssues(data));

        /// <summary>배치 규칙을 모두 검사한다.</summary>
        public static List<string> Validate(MapLayout layout) => Messages(ValidateIssues(layout));

        /// <summary>Validate(data)와 같고, 문제마다 관련 오브젝트 이름을 함께 준다.</summary>
        public static List<MapLayoutIssue> ValidateIssues(MapLayoutData data)
        {
            var problems = StructureIssues(data);
            return problems.Count > 0 ? problems : ValidateIssues(new MapLayout(data));
        }

        /// <summary>Validate(layout)과 같고, 문제마다 관련 오브젝트 이름을 함께 준다.</summary>
        public static List<MapLayoutIssue> ValidateIssues(MapLayout layout)
        {
            var problems = new Issues(layout);
            CollectInsideMap(layout, problems);
            CollectEntrances(layout, problems);
            CollectGateAndRespawnZone(layout, problems);
            CollectPropOverlaps(layout, problems);
            CollectRailingsOutsideRamps(layout, problems);
            CollectRailingHeights(layout, problems);
            CollectRailingsStandOnFloor(layout, problems);
            CollectGantryPillars(layout, problems);
            CollectBlockerGaps(layout, problems);
            CollectEntranceSpawnCircle(layout, problems);
            CollectIcicleMarks(layout, problems);
            CollectPropsOnSingleFloor(layout, problems);
            CollectIcePillarsAreRound(layout, problems);
            CollectPropRotations(layout, problems);
            CollectRamps(layout, problems);
            CollectEntranceRoutes(layout, problems);
            return problems.List;
        }

        /// <summary>
        /// MapLayout을 만들 수 있는지 본다: 버전, 빠진 값(0이나 빈 목록으로 읽힌다), 빈 영역, 모르는 물체 종류, 이름 중복,
        /// 물체의 최소 크기·좌표 범위·회전 범위. 이름은 프리팹 안 오브젝트 이름이 되므로 비어 있거나 겹치면 안 된다.
        /// </summary>
        public static List<string> CheckStructure(MapLayoutData data) => Messages(StructureIssues(data));

        /// <summary>CheckStructure와 같고, 문제마다 관련 오브젝트 이름을 함께 준다.</summary>
        public static List<MapLayoutIssue> StructureIssues(MapLayoutData data)
        {
            var problems = new Issues(ObjectNames(data));
            if (data == null)
            {
                problems.Add("맵 배치 데이터가 없다.");
                return problems.List;
            }

            if (data.version != MapLayoutJson.CurrentVersion)
            {
                problems.Add($"version이 {data.version}이다. {MapLayoutJson.CurrentVersion}이어야 한다.");
            }

            RequirePositive(problems, "width(맵 가로)", data.width);
            RequirePositive(problems, "depth(맵 세로)", data.depth);
            if (data.width > MaxMapSize || data.depth > MaxMapSize)
            {
                problems.Add($"맵 크기가 {data.width} × {data.depth}이다. 가로와 세로는 {MaxMapSize}m 이하여야 한다.");
            }

            if (!(Finite(data.floor1) && Finite(data.floor15) && Finite(data.floor2)
                && data.floor1 < data.floor15 && data.floor15 < data.floor2))
            {
                problems.Add($"층 높이는 floor1 < floor15 < floor2여야 한다. ({data.floor1}, {data.floor15}, {data.floor2})");
            }

            RequirePositive(problems, "wallHeight(바깥 벽 높이)", data.wallHeight);
            RequirePositive(problems, "wallThickness(바깥 벽 두께)", data.wallThickness);
            RequirePositive(problems, "railingHeight(새 난간 높이)", data.railingHeight);
            RequirePositive(problems, "railingThickness(새 난간 두께)", data.railingThickness);
            RequirePositive(problems, "entranceAlcoveDepth(입구 밖 공간 깊이)", data.entranceAlcoveDepth);
            RequirePositive(problems, "entranceMarkMinX(입구 표시 시작 x)", data.entranceMarkMinX);
            if (!(data.entranceMarkMinX < data.width))
            {
                problems.Add($"entranceMarkMinX(입구 표시 시작 x)가 {data.entranceMarkMinX}이다. 맵 가로({data.width})보다 작아야 한다.");
            }

            RequirePositive(problems, "entranceSpawnX(적이 나오는 자리 x)", data.entranceSpawnX);
            if (!Finite(data.entranceSpawnSpread) || data.entranceSpawnSpread < 0f)
            {
                problems.Add($"entranceSpawnSpread(흩기 반경)가 {data.entranceSpawnSpread}이다. 0 이상이어야 한다.");
            }

            RequirePositive(problems, "gantryBeamThickness(갠트리 보 두께)", data.gantryBeamThickness);
            if (!Finite(data.gantryTop) || !(data.gantryTop > data.gantryBeamThickness))
            {
                problems.Add($"gantryTop(갠트리 상단)이 {data.gantryTop}이다. 보 두께({data.gantryBeamThickness})보다 높아야 한다.");
            }

            RequirePositive(problems, "icicleMarkHeight(고드름 표시 높이)", data.icicleMarkHeight);
            RequirePositive(problems, "treeTrunkDiameter(트리 줄기 지름)", data.treeTrunkDiameter);
            RequirePositive(problems, "treeTrunkHeight(트리 줄기 높이)", data.treeTrunkHeight);

            if (data.gate == null)
            {
                problems.Add("gate(거점)가 없다.");
            }
            else
            {
                RequireRect(problems, "gate(거점)", data.gate.area);
                RequirePositive(problems, "gate.height(거점 높이)", data.gate.height);
            }

            RequireRect(problems, "respawnZone(부활 구역)", data.respawnZone);
            RequireRect(problems, "treeFoliage(트리 잎)", data.treeFoliage);

            var names = new Dictionary<string, string>();
            var rampNames = (data.ramps ?? Array.Empty<MapRampData>()).Where(ramp => ramp != null)
                .Select(ramp => ramp.name).ToArray();
            if (data.floors == null || data.floors.Length == 0)
            {
                problems.Add("floors(층 덩어리)가 하나도 없다.");
            }
            else
            {
                for (var i = 0; i < data.floors.Length; i++)
                {
                    var floor = data.floors[i];
                    var label = $"floors[{i}]";
                    if (floor == null)
                    {
                        problems.Add($"{label}가 비었다.");
                        continue;
                    }

                    label = RequireName(problems, names, rampNames, label, floor.name);
                    RequireRect(problems, label, floor.area, floor.name);
                    if (!Finite(floor.top) || !(floor.top > data.floor1))
                    {
                        problems.Add($"{label}의 top이 {floor.top}이다. 1F 지면({data.floor1})보다 높아야 한다.", floor.name);
                    }
                }
            }

            ForEach(problems, data.ramps, "ramps", (ramp, label) =>
            {
                label = RequireName(problems, names, rampNames, label, ramp.name);
                RequireRect(problems, label, ramp.area, ramp.name);
                if (!Finite(ramp.high) || !Finite(ramp.low) || !(ramp.high > ramp.low))
                {
                    problems.Add($"{label}의 high({ramp.high})가 low({ramp.low})보다 높아야 한다.", ramp.name);
                }
            });

            ForEach(problems, data.railings, "railings", (railing, label) =>
            {
                label = RequireName(problems, names, rampNames, label, railing.name);
                RequireRect(problems, label, railing.area, railing.name);
                if (!Finite(railing.bottom) || !Finite(railing.top) || !(railing.top > railing.bottom))
                {
                    problems.Add($"{label}의 top({railing.top})이 bottom({railing.bottom})보다 높아야 한다.", railing.name);
                }
            });

            if (data.entrances == null || data.entrances.Length == 0)
            {
                problems.Add("entrances(입구)가 하나도 없다.");
            }
            else
            {
                ForEach(problems, data.entrances, "entrances", (entrance, label) =>
                {
                    if (!Finite(entrance.minY) || !Finite(entrance.maxY) || !(entrance.maxY > entrance.minY))
                    {
                        problems.Add($"{label}(입구 {entrance.number})의 maxY({entrance.maxY})가 minY({entrance.minY})보다 커야 한다.");
                    }

                    ForEach(problems, entrance.path, $"{label}.path", (point, pointLabel) =>
                    {
                        if (!Finite(point.x) || !Finite(point.y) || Mathf.Abs(point.x) > MaxCoordinate
                            || Mathf.Abs(point.y) > MaxCoordinate)
                        {
                            problems.Add($"{pointLabel}(입구 {entrance.number}의 경로 점)의 자리가 ({point.x}, {point.y})이다. "
                                + $"좌표의 절댓값이 {MaxCoordinate}m 이하여야 한다.");
                        }
                    });
                });
            }

            ForEach(problems, data.gantryBeams, "gantryBeams", (beam, label) => RequireRect(problems, label, beam));
            ForEach(problems, data.icicleMarks, "icicleMarks", (mark, label) => RequireRect(problems, label, mark));

            var kinds = Enum.GetNames(typeof(PropKind));
            ForEach(problems, data.props, "props", (prop, label) =>
            {
                label = RequireName(problems, names, rampNames, label, prop.name);
                if (!kinds.Contains(prop.kind))
                {
                    problems.Add($"{label}의 kind '{prop.kind}'를 모른다. {string.Join(", ", kinds)} 중 하나여야 한다.", prop.name);
                }

                if (RequireRect(problems, label, prop.area, prop.name))
                {
                    RequirePropArea(problems, label, prop.area, prop.name);
                }

                RequirePositive(problems, $"{label}의 height", prop.height, prop.name);
                if (Finite(prop.height) && prop.height > 0f && prop.height < MinPropSize - SizeTolerance)
                {
                    problems.Add($"{label}의 height가 {prop.height}m다. {MinPropSize}m 이상이어야 한다.", prop.name);
                }

                if (!Finite(prop.rotation) || Mathf.Abs(prop.rotation) > MaxRotation)
                {
                    problems.Add($"{label}의 rotation이 {prop.rotation}이다. 유한하고 절댓값이 {MaxRotation}도 이하여야 한다.",
                        prop.name);
                }
            });

            return problems.List;
        }

        /// <summary>맵 안(0~Width × 0~Depth)에 있어야 하는 사각형이 모두 맵 안에 있다. 물체는 돌린 발자국의 꼭짓점으로 본다.</summary>
        public static List<string> CheckInsideMap(MapLayout layout) => Run(layout, CollectInsideMap);

        /// <summary>
        /// 입구 번호는 1부터 차례로(WaveSpawner의 입구 번호 = Number − 1), 위에서 아래로 겹치지 않게 놓이고
        /// 오른쪽 벽 양 끝에 벽이 남는다(벽은 입구 사이를 채운다).
        /// </summary>
        public static List<string> CheckEntrances(MapLayout layout) => Run(layout, CollectEntrances);

        /// <summary>
        /// 거점과 부활 구역은 계단이나 층 경계에 걸치지 않는다. 부활 구역은 항상 비워 둔다: 거점, 물체, 난간, 트리와 겹치지 않는다.
        /// </summary>
        public static List<string> CheckGateAndRespawnZone(MapLayout layout) => Run(layout, CollectGateAndRespawnZone);

        /// <summary>
        /// 물체끼리, 물체와 난간·계단·거점·트리가 겹치지 않는다. 난간끼리는 모서리에서 맞물리므로 보지 않는다.
        /// 물체는 돌린 발자국으로 본다(분리축 판정, MapFootprint.Overlaps).
        /// </summary>
        public static List<string> CheckPropOverlaps(MapLayout layout) => Run(layout, CollectPropOverlaps);

        /// <summary>난간과 옆벽은 계단 폭을 줄이지 않는다(계단과 겹치지 않는다).</summary>
        public static List<string> CheckRailingsOutsideRamps(MapLayout layout) => Run(layout, CollectRailingsOutsideRamps);

        /// <summary>난간은 선 자리 바닥에서 엠버 점프 높이 + 턱 오르기보다 높다.</summary>
        public static List<string> CheckRailingHeights(MapLayout layout) => Run(layout, CollectRailingHeights);

        /// <summary>
        /// 길을 막는 것끼리, 그리고 그 층의 벽 노릇을 하는 것과의 틈이 NarrowGapMin 이하이거나 NarrowGapMax 이상이다.
        /// NavMesh는 열리는데 배불뚝이는 못 지나가는 틈을 막는다. 같은 층끼리만 본다.
        /// 돌린 물체는 돌린 사각형 그대로 잰다(감싸는 축 정렬 사각형으로 재면 틈이 작게 재져 0.8m 이하로 잘못 통과할 수 있다).
        /// </summary>
        public static List<string> CheckBlockerGaps(MapLayout layout) => Run(layout, CollectBlockerGaps);

        /// <summary>
        /// 난간의 bottom은 선 자리 바닥과 같고, 난간은 층 경계나 계단에 걸치지 않는다.
        /// 가운데 계단의 1F 쪽 옆벽(계단 바깥 1F에 선다)도 같은 규칙으로 1F 바닥에 선다.
        /// </summary>
        public static List<string> CheckRailingsStandOnFloor(MapLayout layout) => Run(layout, CollectRailingsStandOnFloor);

        /// <summary>갠트리 기둥은 놓인 바닥에서 갠트리 상단(gantryTop)까지 솟아 보에 닿는다.</summary>
        public static List<string> CheckGantryPillars(MapLayout layout) => Run(layout, CollectGantryPillars);

        /// <summary>
        /// 배불뚝이 반지름을 더한 흩기 원이 입구 양옆 벽, 입구 밖 공간의 뒷벽 안에 들고, 컨베이어 판에 닿지 않는다.
        /// 컨베이어는 입구마다 그 입구의 흩기 원과 (돌린) 컨베이어 발자국 사이의 실제 거리로 본다.
        /// </summary>
        public static List<string> CheckEntranceSpawnCircle(MapLayout layout) => Run(layout, CollectEntranceSpawnCircle);

        /// <summary>고드름 표시는 갠트리 보 하나의 아래에 매단다.</summary>
        public static List<string> CheckIcicleMarks(MapLayout layout) => Run(layout, CollectIcicleMarks);

        /// <summary>
        /// 물체는 계단이나 층 경계에 걸치지 않는다. 표본점이 아니라 발자국 전체로 본다(CollectOnSingleFloor):
        /// 계단과 겹치거나, 가운데보다 높은 층 덩어리와 겹치거나, 가운데 높이의 바닥에 덮이지 않는 곳(낭떠러지)이 있으면 문제다.
        /// </summary>
        public static List<string> CheckPropsOnSingleFloor(MapLayout layout) => Run(layout, CollectPropsOnSingleFloor);

        /// <summary>얼음 기둥은 원기둥이라 영역이 정사각형(한 변 = 지름)이다.</summary>
        public static List<string> CheckIcePillarsAreRound(MapLayout layout) => Run(layout, CollectIcePillarsAreRound);

        /// <summary>
        /// 얼음 기둥과 갠트리 기둥은 돌리지 않는다(rotation이 0 또는 360의 배수).
        /// 얼음 기둥은 원기둥이라 돌려도 모양이 같다. 값만 다른 같은 배치가 생기지 않게, 빌더도 돌리지 않는다.
        /// 갠트리 기둥은 축에 맞춘 레일 보(이번에는 돌릴 수 없다)를 받치므로 돌리면 보 밖으로 삐져나온다.
        /// 상자와 컨베이어 판은 돌릴 수 있다.
        /// </summary>
        public static List<string> CheckPropRotations(MapLayout layout) => Run(layout, CollectPropRotations);

        /// <summary>계단 경사가 MaxRampAngle 이하이고, 높은 쪽 끝 바로 바깥은 위층, 낮은 쪽 끝 바로 바깥은 아래층이다.</summary>
        public static List<string> CheckRamps(MapLayout layout) => Run(layout, CollectRamps);

        /// <summary>그 종류의 물체를 돌릴 수 있는지(CheckPropRotations).</summary>
        public static bool CanRotate(PropKind kind)
        {
            return kind != PropKind.IcePillar && kind != PropKind.GantryPillar;
        }

        /// <summary>배치 파일에서 이름이 있는 오브젝트(층 덩어리, 계단, 난간, 물체)의 이름. 빈 이름은 뺀다.</summary>
        public static IEnumerable<string> ObjectNames(MapLayoutData data)
        {
            var floors = (data?.floors ?? Array.Empty<MapFloorData>()).Where(item => item != null).Select(item => item.name);
            var ramps = (data?.ramps ?? Array.Empty<MapRampData>()).Where(item => item != null).Select(item => item.name);
            var railings = (data?.railings ?? Array.Empty<MapRailingData>()).Where(item => item != null)
                .Select(item => item.name);
            var props = (data?.props ?? Array.Empty<MapPropData>()).Where(item => item != null).Select(item => item.name);
            return floors.Concat(ramps).Concat(railings).Concat(props).Where(name => !string.IsNullOrEmpty(name));
        }

        // ---- 규칙 ----

        private static void CollectInsideMap(MapLayout layout, Issues problems)
        {
            foreach (var (name, area) in layout.InteriorRects())
            {
                if (area.MinX < 0f || area.MinY < 0f || area.MaxX > layout.Width || area.MaxY > layout.Depth)
                {
                    problems.Add($"{name} {area}이 맵(x 0~{layout.Width}, y 0~{layout.Depth}) 밖으로 나간다.", name);
                }
            }
        }

        private static void CollectEntrances(MapLayout layout, Issues problems)
        {
            var from = 0f;
            for (var i = 0; i < layout.Entrances.Count; i++)
            {
                var entrance = layout.Entrances[i];
                if (entrance.Number != i + 1)
                {
                    problems.Add($"{i + 1}번째 입구의 번호가 {entrance.Number}이다. 입구 번호는 1부터 차례로여야 한다.");
                }

                if (!(entrance.MinY > from))
                {
                    problems.Add($"입구 {entrance.Number}(y {entrance.MinY}~{entrance.MaxY})가 앞 입구나 북쪽 벽(y {from})과 붙거나 겹친다.");
                }

                from = entrance.MaxY;
            }

            if (!(layout.Depth > from))
            {
                problems.Add($"마지막 입구(y ~{from})가 남쪽 벽(y {layout.Depth})과 붙거나 넘는다.");
            }
        }

        private static void CollectGateAndRespawnZone(MapLayout layout, Issues problems)
        {
            var zone = layout.RespawnZone;
            CollectOnSingleFloor(problems, layout, "거점", new MapFootprint(layout.Gate, 0f),
                layout.FloorAt(layout.Gate.CenterX, layout.Gate.CenterY));
            CollectOnSingleFloor(problems, layout, "부활 구역", new MapFootprint(zone, 0f), layout.FloorAt(zone.CenterX, zone.CenterY));
            if (zone.Overlaps(layout.Gate))
            {
                problems.Add($"부활 구역 {zone}이 거점 {layout.Gate}과 겹친다.");
            }

            // 잎 영역과 따로, 실제 콜라이더인 줄기(지름 TreeTrunkDiameter)로도 본다.
            var trunk = layout.TreeTrunk;
            if (trunk.Overlaps(zone))
            {
                problems.Add($"트리 줄기 {trunk}가 부활 구역 {zone}과 겹친다.");
            }

            if (trunk.Overlaps(layout.Gate))
            {
                problems.Add($"트리 줄기 {trunk}가 거점 {layout.Gate}과 겹친다.");
            }

            foreach (var (name, footprint) in Obstacles(layout))
            {
                if (footprint.Overlaps(zone))
                {
                    problems.Add($"{name} {footprint}이 부활 구역 {zone}과 겹친다.", name);
                }
            }
        }

        private static void CollectPropOverlaps(MapLayout layout, Issues problems)
        {
            // 컨베이어 패널도 물체로 본다. 문제는 그 컨베이어의 것으로 알린다(Owner).
            var props = layout.Props.Select(prop => (prop.Name, Owner: prop.Name, prop.Footprint))
                .Concat(layout.Props.Where(prop => prop.Kind == PropKind.Conveyor)
                    .Select(prop => (Name: MapObjectNames.ConveyorPanel(prop.Name), Owner: prop.Name, Footprint: layout.ConveyorPanel(prop))))
                .ToList();
            for (var i = 0; i < props.Count; i++)
            {
                for (var j = i + 1; j < props.Count; j++)
                {
                    if (props[i].Footprint.Overlaps(props[j].Footprint))
                    {
                        problems.Add($"{props[i].Name} {props[i].Footprint}와 {props[j].Name} {props[j].Footprint}가 겹친다.",
                            props[i].Owner, props[j].Owner);
                    }
                }
            }

            foreach (var prop in props)
            {
                var footprint = prop.Footprint;
                foreach (var railing in layout.Railings)
                {
                    if (footprint.Overlaps(railing.Area))
                    {
                        problems.Add($"{prop.Name} {footprint}와 {railing.Name} {railing.Area}가 겹친다.", prop.Owner, railing.Name);
                    }
                }

                foreach (var ramp in layout.Ramps)
                {
                    if (footprint.Overlaps(ramp.Area))
                    {
                        problems.Add($"{prop.Name} {footprint}이 {ramp.Name} {ramp.Area} 위에 있다.", prop.Owner, ramp.Name);
                    }
                }

                if (footprint.Overlaps(layout.Gate))
                {
                    problems.Add($"{prop.Name} {footprint}이 거점 {layout.Gate}과 겹친다.", prop.Owner);
                }

                if (footprint.Overlaps(layout.TreeFoliage))
                {
                    problems.Add($"{prop.Name} {footprint}이 트리 {layout.TreeFoliage}와 겹친다.", prop.Owner);
                }

                if (footprint.Overlaps(layout.TreeTrunk))
                {
                    problems.Add($"{prop.Name} {footprint}이 트리 줄기 {layout.TreeTrunk}와 겹친다.", prop.Owner);
                }
            }

            foreach (var railing in layout.Railings)
            {
                if (railing.Area.Overlaps(layout.TreeTrunk))
                {
                    problems.Add($"{railing.Name} {railing.Area}이 트리 줄기 {layout.TreeTrunk}와 겹친다.", railing.Name);
                }
            }
        }

        private static void CollectRailingsOutsideRamps(MapLayout layout, Issues problems)
        {
            foreach (var railing in layout.Railings)
            {
                foreach (var ramp in layout.Ramps)
                {
                    if (railing.Area.Overlaps(ramp.Area))
                    {
                        problems.Add($"{railing.Name} {railing.Area}이 {ramp.Name} {ramp.Area}의 폭을 줄인다.", railing.Name, ramp.Name);
                    }
                }
            }
        }

        private static void CollectRailingHeights(MapLayout layout, Issues problems)
        {
            const float limit = EmberJumpHeight + EmberStepOffset;
            foreach (var railing in layout.Railings)
            {
                var floor = layout.FloorAt(railing.Area.CenterX, railing.Area.CenterY);
                var height = railing.Top - Mathf.Max(floor, railing.Bottom);
                if (!(height > limit))
                {
                    problems.Add($"{railing.Name}의 높이가 바닥에서 {height:0.00}m다. 엠버가 넘지 못하게 {limit:0.00}m보다 높아야 한다.",
                        railing.Name);
                }
            }
        }

        private static void CollectBlockerGaps(MapLayout layout, Issues problems)
        {
            var blockers = Blockers(layout).ToArray();
            for (var i = 0; i < blockers.Length; i++)
            {
                for (var j = i + 1; j < blockers.Length; j++)
                {
                    if (blockers[i].Floor == blockers[j].Floor)
                    {
                        CollectGap(problems, blockers[i].Name, blockers[i].Shape, blockers[j].Name, blockers[j].Shape);
                    }
                }

                foreach (var (name, area) in WallsAround(layout, blockers[i].Floor))
                {
                    CollectGap(problems, blockers[i].Name, blockers[i].Shape, name, Shape.Of(area));
                }
            }
        }

        private static void CollectRailingsStandOnFloor(MapLayout layout, Issues problems)
        {
            foreach (var railing in layout.Railings)
            {
                var floor = layout.FloorAt(railing.Area.CenterX, railing.Area.CenterY, out var onRamp);
                if (!onRamp && Mathf.Abs(railing.Bottom - floor) > HeightTolerance)
                {
                    problems.Add($"{railing.Name}의 bottom {railing.Bottom}m가 선 자리 바닥 {floor}m와 다르다. 떠 있거나 바닥에 묻힌다.",
                        railing.Name);
                }

                CollectOnSingleFloor(problems, layout, railing.Name, new MapFootprint(railing.Area, 0f), floor);
            }
        }

        private static void CollectGantryPillars(MapLayout layout, Issues problems)
        {
            foreach (var prop in layout.Props)
            {
                if (prop.Kind != PropKind.GantryPillar)
                {
                    continue;
                }

                var top = layout.FloorAt(prop.Area.CenterX, prop.Area.CenterY) + prop.Height;
                if (Mathf.Abs(top - layout.GantryTop) > HeightTolerance)
                {
                    problems.Add($"{prop.Name}의 꼭대기가 {top}m다. 갠트리 상단 {layout.GantryTop}m(보)에 닿아야 한다.", prop.Name);
                }

                if (!layout.GantryBeams.Any(beam => prop.Footprint.Overlaps(beam)))
                {
                    problems.Add($"{prop.Name} {prop.Footprint} 위에 갠트리 보가 없다.", prop.Name);
                }
            }
        }

        private static void CollectEntranceSpawnCircle(MapLayout layout, Issues problems)
        {
            var reach = layout.EntranceSpawnSpread + PotbellyRadius;
            var conveyors = layout.Props.Where(prop => prop.Kind == PropKind.Conveyor).ToArray();
            foreach (var entrance in layout.Entrances)
            {
                foreach (var conveyor in conveyors)
                {
                    var distance = conveyor.Footprint.DistanceTo(layout.EntranceSpawnX, entrance.CenterY);
                    if (!(distance > reach))
                    {
                        problems.Add($"입구 {entrance.Number}의 적이 나오는 원(가운데 x {layout.EntranceSpawnX}, y {entrance.CenterY}, "
                            + $"반지름 {reach})이 컨베이어 {conveyor.Name} {conveyor.Footprint}에 닿는다(거리 {distance:0.00}m).",
                            conveyor.Name);
                    }
                }
            }

            var back = layout.Width + layout.EntranceAlcoveDepth;
            if (!(layout.EntranceSpawnX + reach < back))
            {
                problems.Add($"적이 나오는 원(x {layout.EntranceSpawnX} ± {reach})이 입구 밖 공간의 뒷벽(x {back})에 닿는다.");
            }

            foreach (var entrance in layout.Entrances)
            {
                var half = (entrance.MaxY - entrance.MinY) * 0.5f;
                if (!(reach < half))
                {
                    problems.Add($"적이 나오는 원(반지름 {reach})이 입구 {entrance.Number}의 양옆 벽(폭의 반 {half})에 닿는다.");
                }
            }
        }

        /// <summary>입구마다 적이 경로 점들을 차례로 지나 거점까지 갈 수 있다(#362). 배치 데이터로 어림한 길로 본다(MapWalkGrid).</summary>
        public static List<string> CheckEntranceRoutes(MapLayout layout) => Run(layout, CollectEntranceRoutes);

        private static void CollectEntranceRoutes(MapLayout layout, Issues problems)
        {
            foreach (var route in layout.Routes)
            {
                var number = route.Entrance.Number;
                var path = route.Entrance.Path;
                foreach (var point in route.BlockedPoints)
                {
                    problems.AddRoute($"입구 {number}의 경로 점 {point + 1}({path[point].x:0.##}, {path[point].y:0.##})에 적이 설 수 없다. "
                        + "벽·물체·낭떠러지에서 떨어진 바닥으로 옮긴다.", number, point);
                }

                for (var leg = 0; leg < route.Legs.Count; leg++)
                {
                    // 설 수 없는 점에 닿은 구간은 위에서 이미 알렸다.
                    if (!route.IsBroken(leg) || route.BlockedPoints.Contains(leg - 1) || route.BlockedPoints.Contains(leg))
                    {
                        continue;
                    }

                    var from = leg == 0 ? "나오는 자리" : $"경로 점 {leg}";
                    var to = leg == path.Count ? "거점" : $"경로 점 {leg + 1}";
                    problems.AddRoute($"입구 {number}의 적이 {from}에서 {to}까지 걸어갈 길이 없다.", number,
                        leg < path.Count ? leg : path.Count - 1);
                }
            }
        }

        private static void CollectIcicleMarks(MapLayout layout, Issues problems)
        {
            for (var i = 0; i < layout.IcicleMarks.Count; i++)
            {
                var mark = layout.IcicleMarks[i];
                var beams = layout.GantryBeams.Count(beam => beam.Overlaps(mark));
                if (beams != 1)
                {
                    problems.Add($"Icicle Mark {i + 1} {mark}이 갠트리 보 {beams}개 아래에 있다. 하나여야 한다.");
                }
            }
        }

        private static void CollectPropsOnSingleFloor(MapLayout layout, Issues problems)
        {
            foreach (var prop in layout.Props)
            {
                CollectOnSingleFloor(problems, layout, prop.Name, prop.Footprint, layout.FloorAt(prop.Area.CenterX, prop.Area.CenterY));
                if (prop.Kind == PropKind.Conveyor)
                {
                    CollectOnSingleFloor(problems, layout, prop.Name, layout.ConveyorPanel(prop),
                        layout.FloorAt(prop.Area.CenterX, prop.Area.CenterY));
                }
            }
        }

        private static void CollectIcePillarsAreRound(MapLayout layout, Issues problems)
        {
            foreach (var prop in layout.Props)
            {
                if (prop.Kind == PropKind.IcePillar && Mathf.Abs(prop.Area.SizeX - prop.Area.SizeY) > SquareTolerance)
                {
                    problems.Add($"{prop.Name} {prop.Area}은 원기둥이라 영역이 정사각형이어야 한다.", prop.Name);
                }
            }
        }

        private static void CollectPropRotations(MapLayout layout, Issues problems)
        {
            foreach (var prop in layout.Props)
            {
                if (!CanRotate(prop.Kind) && MapFootprint.NormalizeRotation(prop.Rotation) != 0f)
                {
                    problems.Add($"{prop.Name}의 회전이 {prop.Rotation}도다. {prop.Kind}는 돌릴 수 없어 0이어야 한다.", prop.Name);
                }

                // 벨트는 긴 쪽으로 민다. 입구는 모두 x가 큰 쪽 벽에 있으므로 가로에서 60도 넘게 돌아가면 입구로 밀지 못한다.
                if (prop.Kind == PropKind.Conveyor)
                {
                    var belt = prop.Footprint;
                    var along = prop.Area.SizeX >= prop.Area.SizeY ? belt.ToPlan(1f, 0f) : belt.ToPlan(0f, 1f);
                    if (Mathf.Abs(along.x - belt.CenterX) < 0.5f)
                    {
                        problems.Add($"{prop.Name}의 긴 쪽이 적 입구를 향하지 않는다. 컨베이어는 긴 쪽으로 밀므로 가로(x)에 가깝게 놓아야 한다.", prop.Name);
                    }
                }
            }
        }

        private static void CollectRamps(MapLayout layout, Issues problems)
        {
            foreach (var ramp in layout.Ramps)
            {
                if (ramp.AngleDegrees > MaxRampAngle)
                {
                    problems.Add($"{ramp.Name}의 경사가 {ramp.AngleDegrees:0.0}도다. {MaxRampAngle}도 이하여야 한다.", ramp.Name);
                }

                const float edgeInset = 0.01f;
                var area = ramp.Area;
                var (highX, highY, lowX, lowY) = ramp.DescendsAlongX
                    ? (area.MinX - edgeInset, area.CenterY, area.MaxX + edgeInset, area.CenterY)
                    : (area.CenterX, area.MinY - edgeInset, area.CenterX, area.MaxY + edgeInset);
                var high = layout.FloorAt(highX, highY);
                if (high != ramp.High)
                {
                    problems.Add($"{ramp.Name}의 높은 쪽 끝({highX}, {highY}) 바깥 바닥이 {high}m다. 계단 위쪽 높이 {ramp.High}m와 이어져야 한다.",
                        ramp.Name);
                }

                var low = layout.FloorAt(lowX, lowY);
                if (low != ramp.Low)
                {
                    problems.Add($"{ramp.Name}의 낮은 쪽 끝({lowX}, {lowY}) 바깥 바닥이 {low}m다. 계단 아래쪽 높이 {ramp.Low}m와 이어져야 한다.",
                        ramp.Name);
                }
            }
        }

        // ---- 도움 ----

        /// <summary>
        /// 발자국 전체가 바닥 높이 expected인 한 층 위에 있다:
        /// 1) 계단과 (맞닿음 허용 오차를 넘어) 겹치지 않는다.
        /// 2) expected보다 높은 층 덩어리와 겹치지 않는다(겹치면 물체가 그 덩어리에 묻힌다).
        /// 3) expected가 1F 지면보다 높으면, 발자국이 top이 expected인 층 덩어리들에 모두 덮인다(덮이지 않는 곳은 더 낮은 바닥, 즉 낭떠러지).
        /// 표본점이 아니라 다각형으로 보므로 층 모서리가 변 가운데로 파고들거나 긴 물체의 중간이 걸치는 것도 잡는다.
        /// </summary>
        private static void CollectOnSingleFloor(Issues problems, MapLayout layout, string name, MapFootprint footprint,
            float expected)
        {
            foreach (var ramp in layout.Ramps)
            {
                if (footprint.Overlaps(ramp.Area))
                {
                    problems.Add($"{name} {footprint}이 계단 위에 있다. ({ramp.Name})", name, ramp.Name);
                    return;
                }
            }

            foreach (var block in layout.Floors)
            {
                if (block.Top > expected && footprint.Overlaps(block.Area))
                {
                    problems.Add($"{name} {footprint}이 층 경계에 걸친다. {block.Name}(바닥 {block.Top}m)과 겹치고 가운데 바닥은 {expected}m",
                        name, block.Name);
                    return;
                }
            }

            if (!(expected > layout.Floor1))
            {
                return;
            }

            IEnumerable<List<Vector2>> uncovered = new[] { Inset(footprint, MapRect.TouchTolerance) };
            foreach (var block in layout.Floors)
            {
                if (block.Top == expected)
                {
                    uncovered = uncovered.SelectMany(piece => MapPolygon.Subtract(piece, block.Area)).ToList();
                }
            }

            var gap = uncovered.FirstOrDefault(piece => MapPolygon.Area(piece) > UncoveredAreaTolerance);
            if (gap != null)
            {
                var at = gap.Aggregate(Vector2.zero, (sum, point) => sum + point) / gap.Count;
                problems.Add($"{name} {footprint}이 층 경계에 걸친다. ({at.x:0.##}, {at.y:0.##}) 근처가 가운데 바닥 {expected}m보다 낮다(낭떠러지).",
                    name);
            }
        }

        /// <summary>발자국을 둘레에서 inset만큼 안으로 들인 네 꼭짓점(차례는 Corners와 같다). 들일 수 없을 만큼 얇으면 가운데 선으로 모은다.</summary>
        private static List<Vector2> Inset(MapFootprint footprint, float inset)
        {
            var corners = footprint.Corners();
            var center = new Vector2(footprint.CenterX, footprint.CenterY);
            if (footprint.IsAxisAligned)
            {
                var rect = footprint.PlanRect;
                var dx = Mathf.Min(inset, rect.SizeX * 0.5f);
                var dy = Mathf.Min(inset, rect.SizeY * 0.5f);
                return corners.Select(corner => new Vector2(corner.x + (corner.x < center.x ? dx : -dx),
                    corner.y + (corner.y < center.y ? dy : -dy))).ToList();
            }

            var halfX = Mathf.Max(footprint.HalfX - inset, 0f);
            var halfY = Mathf.Max(footprint.HalfY - inset, 0f);
            return new List<Vector2>
            {
                footprint.ToPlan(-halfX, -halfY), footprint.ToPlan(halfX, -halfY), footprint.ToPlan(halfX, halfY),
                footprint.ToPlan(-halfX, halfY),
            };
        }

        /// <summary>바닥에 놓여 길을 막는 것: 물체(돌린 발자국)와 난간, 트리.</summary>
        private static IEnumerable<(string Name, MapFootprint Footprint)> Obstacles(MapLayout layout)
        {
            foreach (var prop in layout.Props)
            {
                yield return (prop.Name, prop.Footprint);
                if (prop.Kind == PropKind.Conveyor)
                {
                    yield return (prop.Name, layout.ConveyorPanel(prop));
                }
            }

            foreach (var railing in layout.Railings)
            {
                yield return (railing.Name, new MapFootprint(railing.Area, 0f));
            }

            yield return ("Tree", new MapFootprint(layout.TreeFoliage, 0f));
        }

        /// <summary>바닥에 서서 길을 막는 물체: 상자, 얼음 기둥, 갠트리 기둥, 트리 줄기, 컨베이어 패널(벨트는 올라설 수 있어 뺀다).</summary>
        private static IEnumerable<(string Name, float Floor, Shape Shape)> Blockers(MapLayout layout)
        {
            foreach (var prop in layout.Props)
            {
                if (prop.Kind == PropKind.Conveyor)
                {
                    var panel = layout.ConveyorPanel(prop);
                    yield return (MapObjectNames.ConveyorPanel(prop.Name), layout.FloorAt(panel.CenterX, panel.CenterY), Shape.Of(panel));
                    continue;
                }

                var shape = prop.Kind == PropKind.IcePillar ? Shape.Circle(prop.Area) : Shape.Of(prop.Footprint);
                yield return (prop.Name, layout.FloorAt(prop.Area.CenterX, prop.Area.CenterY), shape);
            }

            var tree = layout.TreeFoliage;
            yield return (MapObjectNames.TreeTrunk, layout.FloorAt(tree.CenterX, tree.CenterY), Shape.Circle(layout.TreeTrunk));
        }

        /// <summary>
        /// 그 층에서 벽 노릇을 하는 것: 바깥 벽(입구 구멍은 무시), 그 층에 선 난간과 거점, 그 층보다 높은 층 덩어리의 옆면.
        /// 계단은 옆으로도 오를 수 있는 곳이 있어 넣지 않는다.
        /// </summary>
        private static IEnumerable<(string Name, MapRect Area)> WallsAround(MapLayout layout, float floor)
        {
            var t = layout.WallThickness;
            var width = layout.Width;
            var depth = layout.Depth;
            yield return ("Wall North", new MapRect(-t, -t, width + t, 0f));
            yield return ("Wall South", new MapRect(-t, depth, width + t, depth + t));
            yield return ("Wall West", new MapRect(-t, -t, 0f, depth + t));
            yield return ("Wall East", new MapRect(width, -t, width + t, depth + t));
            foreach (var railing in layout.Railings)
            {
                if (railing.Bottom == floor)
                {
                    yield return (railing.Name, railing.Area);
                }
            }

            if (layout.FloorAt(layout.Gate.CenterX, layout.Gate.CenterY) == floor)
            {
                yield return ("Gate", layout.Gate);
            }

            foreach (var block in layout.Floors)
            {
                if (block.Top > floor)
                {
                    yield return (block.Name, block.Area);
                }
            }
        }

        private static void CollectGap(Issues problems, string nameA, Shape a, string nameB, Shape b)
        {
            var gap = Shape.Gap(a, b);
            if (!(gap <= NarrowGapMin + GapTolerance || gap >= NarrowGapMax - GapTolerance))
            {
                problems.Add($"{nameA} {a}와 {nameB} {b}의 틈 {gap:0.00}m: NavMesh는 열리고 배불뚝이는 못 지나간다. "
                    + $"{NarrowGapMin}m 이하로 붙이거나 {NarrowGapMax}m 이상 띄운다.", nameA, nameB);
            }
        }

        private static List<string> Run(MapLayout layout, Action<MapLayout, Issues> collect)
        {
            var problems = new Issues(layout);
            collect(layout, problems);
            return Messages(problems.List);
        }

        private static List<string> Messages(List<MapLayoutIssue> issues)
        {
            return issues.Select(issue => issue.Message).ToList();
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void RequirePositive(Issues problems, string label, float value, string owner = null)
        {
            if (!Finite(value) || !(value > 0f))
            {
                problems.Add($"{label}이 {value}이다. 0보다 커야 한다(빠졌으면 0으로 읽힌다).", owner);
            }
        }

        /// <summary>영역이 있고 비어 있지 않은지 본다. 괜찮으면 true.</summary>
        private static bool RequireRect(Issues problems, string label, MapRectData rect, string owner = null)
        {
            if (rect == null)
            {
                problems.Add($"{label}의 영역(area)이 없다.", owner);
                return false;
            }

            if (!(Finite(rect.minX) && Finite(rect.minY) && Finite(rect.maxX) && Finite(rect.maxY)
                && rect.maxX > rect.minX && rect.maxY > rect.minY))
            {
                problems.Add($"{label}의 영역이 비었다(x {rect.minX}~{rect.maxX}, y {rect.minY}~{rect.maxY}). "
                    + "max가 min보다 커야 한다(빠졌으면 0으로 읽힌다).", owner);
                return false;
            }

            return true;
        }

        /// <summary>물체 영역의 크기와 좌표 범위(MinPropSize, MaxCoordinate).</summary>
        private static void RequirePropArea(Issues problems, string label, MapRectData rect, string owner)
        {
            if (new[] { rect.minX, rect.minY, rect.maxX, rect.maxY }.Any(value => Mathf.Abs(value) > MaxCoordinate))
            {
                problems.Add($"{label}의 영역(x {rect.minX}~{rect.maxX}, y {rect.minY}~{rect.maxY})이 너무 멀다. "
                    + $"좌표의 절댓값이 {MaxCoordinate}m 이하여야 한다.", owner);
                return;
            }

            if (rect.maxX - rect.minX < MinPropSize - SizeTolerance || rect.maxY - rect.minY < MinPropSize - SizeTolerance)
            {
                problems.Add($"{label}의 크기가 {rect.maxX - rect.minX} × {rect.maxY - rect.minY}m다. "
                    + $"가로·세로가 {MinPropSize}m 이상이어야 한다.", owner);
            }
        }

        /// <summary>이름이 비었거나 다른 오브젝트와 겹치면 문제로 남긴다. 이후 메시지에 쓸 이름표를 돌려준다.</summary>
        private static string RequireName(Issues problems, Dictionary<string, string> names, string[] rampNames,
            string label, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                problems.Add($"{label}의 name이 비었다.");
                return label;
            }

            var clash = MapObjectNames.FindClash(name, rampNames);
            if (clash != null)
            {
                problems.Add($"{label}의 이름 '{name}': {clash}.", name);
            }

            if (names.TryGetValue(name, out var first))
            {
                problems.Add($"{label}의 이름 '{name}'이 {first}와 겹친다. 프리팹 안 오브젝트 이름이라 고유해야 한다.", name);
            }
            else
            {
                names.Add(name, label);
            }

            return $"{label} '{name}'";
        }

        private static void ForEach<T>(Issues problems, T[] items, string field, Action<T, string> check) where T : class
        {
            if (items == null)
            {
                return;
            }

            for (var i = 0; i < items.Length; i++)
            {
                var label = $"{field}[{i}]";
                if (items[i] == null)
                {
                    problems.Add($"{label}가 비었다.");
                    continue;
                }

                check(items[i], label);
            }
        }

        /// <summary>문제를 모으며 관련 이름을 붙인다. 배치 파일에 있는 오브젝트 이름만 남긴다(거점, 벽, 트리처럼 파일에 이름이 없는 것은 뺀다).</summary>
        private sealed class Issues
        {
            public readonly List<MapLayoutIssue> List = new List<MapLayoutIssue>();
            private readonly HashSet<string> known;

            public Issues(IEnumerable<string> known)
            {
                this.known = new HashSet<string>(known.Where(name => !string.IsNullOrEmpty(name)));
            }

            public Issues(MapLayout layout) : this(layout.Floors.Select(floor => floor.Name)
                .Concat(layout.Ramps.Select(ramp => ramp.Name)).Concat(layout.Railings.Select(railing => railing.Name))
                .Concat(layout.Props.Select(prop => prop.Name)))
            {
            }

            public void Add(string message, params string[] names)
            {
                var related = (names ?? Array.Empty<string>()).Where(name => name != null && known.Contains(name)).Distinct()
                    .ToArray();
                List.Add(new MapLayoutIssue(message, related));
            }

            /// <summary>진입 경로의 문제. 편집 창이 그 입구와 점을 고를 수 있게 번호를 함께 준다.</summary>
            public void AddRoute(string message, int entrance, int pathPoint)
            {
                List.Add(new MapLayoutIssue(message, Array.Empty<string>(), entrance, pathPoint));
            }
        }

        /// <summary>바닥에서 보는 길 막는 모양. 사각형(돌릴 수 있다)이거나 원(얼음 기둥, 트리 줄기).</summary>
        private readonly struct Shape
        {
            public readonly MapFootprint Footprint;
            public readonly bool IsCircle;

            private Shape(MapFootprint footprint, bool isCircle)
            {
                Footprint = footprint;
                IsCircle = isCircle;
            }

            public MapRect Area => Footprint.Area;

            private float Radius => Area.SizeX * 0.5f;

            public static Shape Of(MapRect area) => new Shape(new MapFootprint(area, 0f), false);

            public static Shape Of(MapFootprint footprint) => new Shape(footprint, false);

            public static Shape Circle(MapRect area) => new Shape(new MapFootprint(area, 0f), true);

            public override string ToString() => IsCircle ? Area.ToString() : Footprint.ToString();

            /// <summary>
            /// 두 모양 사이의 가장 짧은 거리(겹치면 0). 90도의 배수로 놓인 사각형은 평면도 사각형(PlanRect)으로 회전을 넣기 전의 식을 쓰고,
            /// 그 밖에 돌린 사각형이 끼면 볼록 다각형 사이 거리(꼭짓점과 변 사이 거리의 최솟값)로 정확히 잰다.
            /// </summary>
            public static float Gap(Shape a, Shape b)
            {
                if (a.IsCircle && b.IsCircle)
                {
                    var centers = Mathf.Sqrt(Square(a.Area.CenterX - b.Area.CenterX) + Square(a.Area.CenterY - b.Area.CenterY));
                    return Mathf.Max(0f, centers - a.Radius - b.Radius);
                }

                if (a.IsCircle || b.IsCircle)
                {
                    var circle = a.IsCircle ? a : b;
                    var other = a.IsCircle ? b.Footprint : a.Footprint;
                    if (!other.IsAxisAligned)
                    {
                        return Mathf.Max(0f, other.DistanceTo(circle.Area.CenterX, circle.Area.CenterY) - circle.Radius);
                    }

                    var rect = other.PlanRect;
                    var x = Mathf.Clamp(circle.Area.CenterX, rect.MinX, rect.MaxX);
                    var y = Mathf.Clamp(circle.Area.CenterY, rect.MinY, rect.MaxY);
                    var distance = Mathf.Sqrt(Square(circle.Area.CenterX - x) + Square(circle.Area.CenterY - y));
                    return Mathf.Max(0f, distance - circle.Radius);
                }

                if (!a.Footprint.IsAxisAligned || !b.Footprint.IsAxisAligned)
                {
                    if (a.Footprint.Overlaps(b.Footprint, 0f))
                    {
                        return 0f;
                    }

                    var cornersA = a.Footprint.Corners();
                    var cornersB = b.Footprint.Corners();
                    return Mathf.Min(cornersA.Min(corner => MapPolygon.DistanceToEdges(corner, cornersB)),
                        cornersB.Min(corner => MapPolygon.DistanceToEdges(corner, cornersA)));
                }

                var ra = a.Footprint.PlanRect;
                var rb = b.Footprint.PlanRect;
                var dx = Mathf.Max(0f, Mathf.Max(ra.MinX - rb.MaxX, rb.MinX - ra.MaxX));
                var dy = Mathf.Max(0f, Mathf.Max(ra.MinY - rb.MaxY, rb.MinY - ra.MaxY));
                return Mathf.Sqrt(dx * dx + dy * dy);
            }

            private static float Square(float value) => value * value;
        }
    }
}
