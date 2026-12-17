using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.Maps
{
    /// <summary>
    /// 맵 배치 검사. 데이터만으로 판단할 수 있는 규칙(빈 영역, 겹침, 계단 경사, 난간 높이, 배불뚝이가 끼는 틈 등)을 모았다.
    /// 문제마다 어떤 오브젝트인지 담은 한국어 메시지를 돌려준다. 문제가 없으면 빈 목록이다.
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

        // 층 경계에 걸치는지 볼 때 모서리에서 이만큼 안쪽을 본다.
        private const float EdgeInset = 0.01f;

        // 높이가 맞는지 볼 때의 허용 오차(m).
        private const float HeightTolerance = 1e-3f;

        // 원기둥(얼음 기둥) 영역이 정사각형인지 볼 때의 허용 오차.
        private const float SquareTolerance = 1e-3f;

        /// <summary>데이터를 모두 검사한다. 구조가 잘못됐으면(빈 영역, 빠진 값) 그 문제만 돌려준다.</summary>
        public static List<string> Validate(MapLayoutData data)
        {
            var problems = CheckStructure(data);
            return problems.Count > 0 ? problems : Validate(new MapLayout(data));
        }

        /// <summary>배치 규칙을 모두 검사한다.</summary>
        public static List<string> Validate(MapLayout layout)
        {
            var problems = new List<string>();
            problems.AddRange(CheckInsideMap(layout));
            problems.AddRange(CheckEntrances(layout));
            problems.AddRange(CheckGateAndRespawnZone(layout));
            problems.AddRange(CheckPropOverlaps(layout));
            problems.AddRange(CheckRailingsOutsideRamps(layout));
            problems.AddRange(CheckRailingHeights(layout));
            problems.AddRange(CheckRailingsStandOnFloor(layout));
            problems.AddRange(CheckGantryPillars(layout));
            problems.AddRange(CheckBlockerGaps(layout));
            problems.AddRange(CheckEntranceSpawnCircle(layout));
            problems.AddRange(CheckIcicleMarks(layout));
            problems.AddRange(CheckPropsOnSingleFloor(layout));
            problems.AddRange(CheckIcePillarsAreRound(layout));
            problems.AddRange(CheckRamps(layout));
            return problems;
        }

        /// <summary>
        /// MapLayout을 만들 수 있는지 본다: 버전, 빠진 값(0이나 빈 목록으로 읽힌다), 빈 영역, 모르는 물체 종류, 이름 중복.
        /// 이름은 프리팹 안 오브젝트 이름이 되므로 비어 있거나 겹치면 안 된다.
        /// </summary>
        public static List<string> CheckStructure(MapLayoutData data)
        {
            var problems = new List<string>();
            if (data == null)
            {
                problems.Add("맵 배치 데이터가 없다.");
                return problems;
            }

            if (data.version != MapLayoutJson.CurrentVersion)
            {
                problems.Add($"version이 {data.version}이다. {MapLayoutJson.CurrentVersion}이어야 한다.");
            }

            RequirePositive(problems, "width(맵 가로)", data.width);
            RequirePositive(problems, "depth(맵 세로)", data.depth);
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
                    RequireRect(problems, label, floor.area);
                    if (!Finite(floor.top) || !(floor.top > data.floor1))
                    {
                        problems.Add($"{label}의 top이 {floor.top}이다. 1F 지면({data.floor1})보다 높아야 한다.");
                    }
                }
            }

            ForEach(problems, data.ramps, "ramps", (ramp, label) =>
            {
                label = RequireName(problems, names, rampNames, label, ramp.name);
                RequireRect(problems, label, ramp.area);
                if (!Finite(ramp.high) || !Finite(ramp.low) || !(ramp.high > ramp.low))
                {
                    problems.Add($"{label}의 high({ramp.high})가 low({ramp.low})보다 높아야 한다.");
                }
            });

            ForEach(problems, data.railings, "railings", (railing, label) =>
            {
                label = RequireName(problems, names, rampNames, label, railing.name);
                RequireRect(problems, label, railing.area);
                if (!Finite(railing.bottom) || !Finite(railing.top) || !(railing.top > railing.bottom))
                {
                    problems.Add($"{label}의 top({railing.top})이 bottom({railing.bottom})보다 높아야 한다.");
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
                    problems.Add($"{label}의 kind '{prop.kind}'를 모른다. {string.Join(", ", kinds)} 중 하나여야 한다.");
                }

                RequireRect(problems, label, prop.area);
                RequirePositive(problems, $"{label}의 height", prop.height);
            });

            return problems;
        }

        /// <summary>맵 안(0~Width × 0~Depth)에 있어야 하는 사각형이 모두 맵 안에 있다.</summary>
        public static List<string> CheckInsideMap(MapLayout layout)
        {
            var problems = new List<string>();
            foreach (var (name, area) in layout.InteriorRects())
            {
                if (area.MinX < 0f || area.MinY < 0f || area.MaxX > layout.Width || area.MaxY > layout.Depth)
                {
                    problems.Add($"{name} {area}이 맵(x 0~{layout.Width}, y 0~{layout.Depth}) 밖으로 나간다.");
                }
            }

            return problems;
        }

        /// <summary>
        /// 입구 번호는 1부터 차례로(WaveSpawner의 입구 번호 = Number − 1), 위에서 아래로 겹치지 않게 놓이고
        /// 오른쪽 벽 양 끝에 벽이 남는다(벽은 입구 사이를 채운다).
        /// </summary>
        public static List<string> CheckEntrances(MapLayout layout)
        {
            var problems = new List<string>();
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

            return problems;
        }

        /// <summary>
        /// 거점과 부활 구역은 계단이나 층 경계에 걸치지 않는다. 부활 구역은 항상 비워 둔다: 거점, 물체, 난간, 트리와 겹치지 않는다.
        /// </summary>
        public static List<string> CheckGateAndRespawnZone(MapLayout layout)
        {
            var problems = new List<string>();
            var zone = layout.RespawnZone;
            CheckOnSingleFloor(problems, layout, "거점", layout.Gate, layout.FloorAt(layout.Gate.CenterX, layout.Gate.CenterY));
            CheckOnSingleFloor(problems, layout, "부활 구역", zone, layout.FloorAt(zone.CenterX, zone.CenterY));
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

            foreach (var (name, area) in Obstacles(layout))
            {
                if (area.Overlaps(zone))
                {
                    problems.Add($"{name} {area}이 부활 구역 {zone}과 겹친다.");
                }
            }

            return problems;
        }

        /// <summary>물체끼리, 물체와 난간·계단·거점·트리가 겹치지 않는다. 난간끼리는 모서리에서 맞물리므로 보지 않는다.</summary>
        public static List<string> CheckPropOverlaps(MapLayout layout)
        {
            var problems = new List<string>();
            var props = layout.Props;
            for (var i = 0; i < props.Count; i++)
            {
                for (var j = i + 1; j < props.Count; j++)
                {
                    if (props[i].Area.Overlaps(props[j].Area))
                    {
                        problems.Add($"{props[i].Name} {props[i].Area}와 {props[j].Name} {props[j].Area}가 겹친다.");
                    }
                }
            }

            foreach (var prop in props)
            {
                foreach (var railing in layout.Railings)
                {
                    if (prop.Area.Overlaps(railing.Area))
                    {
                        problems.Add($"{prop.Name} {prop.Area}와 {railing.Name} {railing.Area}가 겹친다.");
                    }
                }

                foreach (var ramp in layout.Ramps)
                {
                    if (prop.Area.Overlaps(ramp.Area))
                    {
                        problems.Add($"{prop.Name} {prop.Area}이 {ramp.Name} {ramp.Area} 위에 있다.");
                    }
                }

                if (prop.Area.Overlaps(layout.Gate))
                {
                    problems.Add($"{prop.Name} {prop.Area}이 거점 {layout.Gate}과 겹친다.");
                }

                if (prop.Area.Overlaps(layout.TreeFoliage))
                {
                    problems.Add($"{prop.Name} {prop.Area}이 트리 {layout.TreeFoliage}와 겹친다.");
                }

                if (prop.Area.Overlaps(layout.TreeTrunk))
                {
                    problems.Add($"{prop.Name} {prop.Area}이 트리 줄기 {layout.TreeTrunk}와 겹친다.");
                }
            }

            foreach (var railing in layout.Railings)
            {
                if (railing.Area.Overlaps(layout.TreeTrunk))
                {
                    problems.Add($"{railing.Name} {railing.Area}이 트리 줄기 {layout.TreeTrunk}와 겹친다.");
                }
            }

            return problems;
        }

        /// <summary>난간과 옆벽은 계단 폭을 줄이지 않는다(계단과 겹치지 않는다).</summary>
        public static List<string> CheckRailingsOutsideRamps(MapLayout layout)
        {
            var problems = new List<string>();
            foreach (var railing in layout.Railings)
            {
                foreach (var ramp in layout.Ramps)
                {
                    if (railing.Area.Overlaps(ramp.Area))
                    {
                        problems.Add($"{railing.Name} {railing.Area}이 {ramp.Name} {ramp.Area}의 폭을 줄인다.");
                    }
                }
            }

            return problems;
        }

        /// <summary>난간은 선 자리 바닥에서 엠버 점프 높이 + 턱 오르기보다 높다.</summary>
        public static List<string> CheckRailingHeights(MapLayout layout)
        {
            var problems = new List<string>();
            const float limit = EmberJumpHeight + EmberStepOffset;
            foreach (var railing in layout.Railings)
            {
                var floor = layout.FloorAt(railing.Area.CenterX, railing.Area.CenterY);
                var height = railing.Top - Mathf.Max(floor, railing.Bottom);
                if (!(height > limit))
                {
                    problems.Add($"{railing.Name}의 높이가 바닥에서 {height:0.00}m다. 엠버가 넘지 못하게 {limit:0.00}m보다 높아야 한다.");
                }
            }

            return problems;
        }

        /// <summary>
        /// 길을 막는 것끼리, 그리고 그 층의 벽 노릇을 하는 것과의 틈이 NarrowGapMin 이하이거나 NarrowGapMax 이상이다.
        /// NavMesh는 열리는데 배불뚝이는 못 지나가는 틈을 막는다. 같은 층끼리만 본다.
        /// </summary>
        public static List<string> CheckBlockerGaps(MapLayout layout)
        {
            var problems = new List<string>();
            var blockers = Blockers(layout).ToArray();
            for (var i = 0; i < blockers.Length; i++)
            {
                for (var j = i + 1; j < blockers.Length; j++)
                {
                    if (blockers[i].Floor == blockers[j].Floor)
                    {
                        CheckGap(problems, blockers[i].Name, blockers[i].Shape, blockers[j].Name, blockers[j].Shape);
                    }
                }

                foreach (var (name, area) in WallsAround(layout, blockers[i].Floor))
                {
                    CheckGap(problems, blockers[i].Name, blockers[i].Shape, name, Shape.Of(area));
                }
            }

            return problems;
        }

        /// <summary>
        /// 난간의 bottom은 선 자리 바닥과 같고, 난간은 층 경계나 계단에 걸치지 않는다.
        /// 가운데 계단의 1F 쪽 옆벽(계단 바깥 1F에 선다)도 같은 규칙으로 1F 바닥에 선다.
        /// </summary>
        public static List<string> CheckRailingsStandOnFloor(MapLayout layout)
        {
            var problems = new List<string>();
            foreach (var railing in layout.Railings)
            {
                var floor = layout.FloorAt(railing.Area.CenterX, railing.Area.CenterY, out var onRamp);
                if (!onRamp && Mathf.Abs(railing.Bottom - floor) > HeightTolerance)
                {
                    problems.Add($"{railing.Name}의 bottom {railing.Bottom}m가 선 자리 바닥 {floor}m와 다르다. 떠 있거나 바닥에 묻힌다.");
                }

                CheckOnSingleFloor(problems, layout, railing.Name, railing.Area, floor);
            }

            return problems;
        }

        /// <summary>갠트리 기둥은 놓인 바닥에서 갠트리 상단(gantryTop)까지 솟아 보에 닿는다.</summary>
        public static List<string> CheckGantryPillars(MapLayout layout)
        {
            var problems = new List<string>();
            foreach (var prop in layout.Props)
            {
                if (prop.Kind != PropKind.GantryPillar)
                {
                    continue;
                }

                var top = layout.FloorAt(prop.Area.CenterX, prop.Area.CenterY) + prop.Height;
                if (Mathf.Abs(top - layout.GantryTop) > HeightTolerance)
                {
                    problems.Add($"{prop.Name}의 꼭대기가 {top}m다. 갠트리 상단 {layout.GantryTop}m(보)에 닿아야 한다.");
                }

                if (!layout.GantryBeams.Any(beam => beam.Overlaps(prop.Area)))
                {
                    problems.Add($"{prop.Name} {prop.Area} 위에 갠트리 보가 없다.");
                }
            }

            return problems;
        }

        /// <summary>배불뚝이 반지름을 더한 흩기 원이 컨베이어 끝, 입구 양옆 벽, 입구 밖 공간의 뒷벽 안에 든다.</summary>
        public static List<string> CheckEntranceSpawnCircle(MapLayout layout)
        {
            var problems = new List<string>();
            var reach = layout.EntranceSpawnSpread + PotbellyRadius;
            var conveyors = layout.Props.Where(prop => prop.Kind == PropKind.Conveyor).ToArray();
            if (conveyors.Length > 0)
            {
                var conveyorEnd = conveyors.Max(prop => prop.Area.MaxX);
                if (!(layout.EntranceSpawnX - reach > conveyorEnd))
                {
                    problems.Add($"적이 나오는 원(x {layout.EntranceSpawnX} ± {reach})이 컨베이어 끝(x {conveyorEnd})에 닿는다.");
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

            return problems;
        }

        /// <summary>고드름 표시는 갠트리 보 하나의 아래에 매단다.</summary>
        public static List<string> CheckIcicleMarks(MapLayout layout)
        {
            var problems = new List<string>();
            for (var i = 0; i < layout.IcicleMarks.Count; i++)
            {
                var mark = layout.IcicleMarks[i];
                var beams = layout.GantryBeams.Count(beam => beam.Overlaps(mark));
                if (beams != 1)
                {
                    problems.Add($"Icicle Mark {i + 1} {mark}이 갠트리 보 {beams}개 아래에 있다. 하나여야 한다.");
                }
            }

            return problems;
        }

        /// <summary>물체는 계단이나 층 경계에 걸치지 않는다.</summary>
        public static List<string> CheckPropsOnSingleFloor(MapLayout layout)
        {
            var problems = new List<string>();
            foreach (var prop in layout.Props)
            {
                CheckOnSingleFloor(problems, layout, prop.Name, prop.Area, layout.FloorAt(prop.Area.CenterX, prop.Area.CenterY));
            }

            return problems;
        }

        /// <summary>얼음 기둥은 원기둥이라 영역이 정사각형(한 변 = 지름)이다.</summary>
        public static List<string> CheckIcePillarsAreRound(MapLayout layout)
        {
            var problems = new List<string>();
            foreach (var prop in layout.Props)
            {
                if (prop.Kind == PropKind.IcePillar && Mathf.Abs(prop.Area.SizeX - prop.Area.SizeY) > SquareTolerance)
                {
                    problems.Add($"{prop.Name} {prop.Area}은 원기둥이라 영역이 정사각형이어야 한다.");
                }
            }

            return problems;
        }

        /// <summary>계단 경사가 MaxRampAngle 이하이고, 높은 쪽 끝 바로 바깥은 위층, 낮은 쪽 끝 바로 바깥은 아래층이다.</summary>
        public static List<string> CheckRamps(MapLayout layout)
        {
            var problems = new List<string>();
            foreach (var ramp in layout.Ramps)
            {
                if (ramp.AngleDegrees > MaxRampAngle)
                {
                    problems.Add($"{ramp.Name}의 경사가 {ramp.AngleDegrees:0.0}도다. {MaxRampAngle}도 이하여야 한다.");
                }

                var area = ramp.Area;
                var (highX, highY, lowX, lowY) = ramp.DescendsAlongX
                    ? (area.MinX - EdgeInset, area.CenterY, area.MaxX + EdgeInset, area.CenterY)
                    : (area.CenterX, area.MinY - EdgeInset, area.CenterX, area.MaxY + EdgeInset);
                var high = layout.FloorAt(highX, highY);
                if (high != ramp.High)
                {
                    problems.Add($"{ramp.Name}의 높은 쪽 끝({highX}, {highY}) 바깥 바닥이 {high}m다. 계단 위쪽 높이 {ramp.High}m와 이어져야 한다.");
                }

                var low = layout.FloorAt(lowX, lowY);
                if (low != ramp.Low)
                {
                    problems.Add($"{ramp.Name}의 낮은 쪽 끝({lowX}, {lowY}) 바깥 바닥이 {low}m다. 계단 아래쪽 높이 {ramp.Low}m와 이어져야 한다.");
                }
            }

            return problems;
        }

        /// <summary>바닥에 놓여 길을 막는 것: 물체와 난간, 트리.</summary>
        private static IEnumerable<(string Name, MapRect Area)> Obstacles(MapLayout layout)
        {
            foreach (var prop in layout.Props)
            {
                yield return (prop.Name, prop.Area);
            }

            foreach (var railing in layout.Railings)
            {
                yield return (railing.Name, railing.Area);
            }

            yield return ("Tree", layout.TreeFoliage);
        }

        /// <summary>바닥에 서서 길을 막는 물체: 상자, 얼음 기둥, 갠트리 기둥, 트리 줄기(컨베이어 판은 올라설 수 있어 뺀다).</summary>
        private static IEnumerable<(string Name, float Floor, Shape Shape)> Blockers(MapLayout layout)
        {
            foreach (var prop in layout.Props)
            {
                if (prop.Kind == PropKind.Conveyor)
                {
                    continue;
                }

                var shape = prop.Kind == PropKind.IcePillar ? Shape.Circle(prop.Area) : Shape.Of(prop.Area);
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

        private static void CheckGap(List<string> problems, string nameA, Shape a, string nameB, Shape b)
        {
            var gap = Shape.Gap(a, b);
            if (!(gap <= NarrowGapMin + GapTolerance || gap >= NarrowGapMax - GapTolerance))
            {
                problems.Add($"{nameA} {a.Area}와 {nameB} {b.Area}의 틈 {gap:0.00}m: NavMesh는 열리고 배불뚝이는 못 지나간다. "
                    + $"{NarrowGapMin}m 이하로 붙이거나 {NarrowGapMax}m 이상 띄운다.");
            }
        }

        private static void CheckOnSingleFloor(List<string> problems, MapLayout layout, string name, MapRect area, float expected)
        {
            // 아주 얇은 사각형에서 안쪽으로 들인 점이 사각형 밖으로 나가지 않게 가운데를 넘지 않는다.
            var xs = new[] { Mathf.Min(area.MinX + EdgeInset, area.CenterX), area.CenterX, Mathf.Max(area.MaxX - EdgeInset, area.CenterX) };
            var ys = new[] { Mathf.Min(area.MinY + EdgeInset, area.CenterY), area.CenterY, Mathf.Max(area.MaxY - EdgeInset, area.CenterY) };
            foreach (var x in xs)
            {
                foreach (var y in ys)
                {
                    var floor = layout.FloorAt(x, y, out var onRamp);
                    if (onRamp)
                    {
                        problems.Add($"{name} {area}이 계단 위에 있다. ({x}, {y})");
                        return;
                    }

                    if (floor != expected)
                    {
                        problems.Add($"{name} {area}이 층 경계에 걸친다. ({x}, {y})의 바닥 {floor}m, 가운데 바닥 {expected}m");
                        return;
                    }
                }
            }
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void RequirePositive(List<string> problems, string label, float value)
        {
            if (!Finite(value) || !(value > 0f))
            {
                problems.Add($"{label}이 {value}이다. 0보다 커야 한다(빠졌으면 0으로 읽힌다).");
            }
        }

        private static void RequireRect(List<string> problems, string label, MapRectData rect)
        {
            if (rect == null)
            {
                problems.Add($"{label}의 영역(area)이 없다.");
                return;
            }

            if (!(Finite(rect.minX) && Finite(rect.minY) && Finite(rect.maxX) && Finite(rect.maxY)
                && rect.maxX > rect.minX && rect.maxY > rect.minY))
            {
                problems.Add($"{label}의 영역이 비었다(x {rect.minX}~{rect.maxX}, y {rect.minY}~{rect.maxY}). "
                    + "max가 min보다 커야 한다(빠졌으면 0으로 읽힌다).");
            }
        }

        /// <summary>이름이 비었거나 다른 오브젝트와 겹치면 문제로 남긴다. 이후 메시지에 쓸 이름표를 돌려준다.</summary>
        private static string RequireName(List<string> problems, Dictionary<string, string> names, string[] rampNames,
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
                problems.Add($"{label}의 이름 '{name}': {clash}.");
            }

            if (names.TryGetValue(name, out var first))
            {
                problems.Add($"{label}의 이름 '{name}'이 {first}와 겹친다. 프리팹 안 오브젝트 이름이라 고유해야 한다.");
            }
            else
            {
                names.Add(name, label);
            }

            return $"{label} '{name}'";
        }

        private static void ForEach<T>(List<string> problems, T[] items, string field, Action<T, string> check) where T : class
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

        /// <summary>바닥에서 보는 길 막는 모양. 사각형이거나 원(얼음 기둥, 트리 줄기).</summary>
        private readonly struct Shape
        {
            public readonly MapRect Area;
            public readonly bool IsCircle;

            private Shape(MapRect area, bool isCircle)
            {
                Area = area;
                IsCircle = isCircle;
            }

            private float Radius => Area.SizeX * 0.5f;

            public static Shape Of(MapRect area) => new Shape(area, false);

            public static Shape Circle(MapRect area) => new Shape(area, true);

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
                    var rect = a.IsCircle ? b.Area : a.Area;
                    var x = Mathf.Clamp(circle.Area.CenterX, rect.MinX, rect.MaxX);
                    var y = Mathf.Clamp(circle.Area.CenterY, rect.MinY, rect.MaxY);
                    var distance = Mathf.Sqrt(Square(circle.Area.CenterX - x) + Square(circle.Area.CenterY - y));
                    return Mathf.Max(0f, distance - circle.Radius);
                }

                var dx = Mathf.Max(0f, Mathf.Max(a.Area.MinX - b.Area.MaxX, b.Area.MinX - a.Area.MaxX));
                var dy = Mathf.Max(0f, Mathf.Max(a.Area.MinY - b.Area.MaxY, b.Area.MinY - a.Area.MaxY));
                return Mathf.Sqrt(dx * dx + dy * dy);
            }

            private static float Square(float value) => value * value;
        }
    }
}
