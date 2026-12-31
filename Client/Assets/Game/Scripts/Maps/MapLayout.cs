using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.Maps
{
    /// <summary>
    /// 맵 배치(읽기 전용). 데이터 파일(MapLayoutData)에서 만들고, 평면도 좌표를 Unity 좌표로 바꾸거나 바닥 높이를 묻는 데 쓴다.
    /// 평면도 좌표: 가로 x 0~Width(오른쪽으로), 세로 y 0~Depth(아래로), 왼쪽 위가 원점. Unity 좌표는 X = x, Z = Depth − y, Y = 높이.
    /// 만든 뒤에는 바뀌지 않는다. 파일을 고쳤으면 다시 읽어 새로 만든다.
    /// </summary>
    public sealed class MapLayout
    {
        public float Width { get; }
        public float Depth { get; }

        public float Floor1 { get; }
        public float Floor15 { get; }
        public float Floor2 { get; }

        public float WallHeight { get; }
        public float WallThickness { get; }
        public float RailingHeight { get; }
        public float RailingThickness { get; }

        public float EntranceAlcoveDepth { get; }
        public float EntranceMarkMinX { get; }
        public float EntranceSpawnX { get; }
        public float EntranceSpawnSpread { get; }

        public float GantryTop { get; }
        public float GantryBeamThickness { get; }
        public float IcicleMarkHeight { get; }

        public MapRect Gate { get; }
        public float GateHeight { get; }
        public MapRect RespawnZone { get; }

        public MapRect TreeFoliage { get; }
        public float TreeTrunkDiameter { get; }
        public float TreeTrunkHeight { get; }

        public IReadOnlyList<FloorBlock> Floors { get; }
        public IReadOnlyList<Ramp> Ramps { get; }
        public IReadOnlyList<Railing> Railings { get; }
        public IReadOnlyList<Entrance> Entrances { get; }
        public IReadOnlyList<MapRect> GantryBeams { get; }
        public IReadOnlyList<MapRect> IcicleMarks { get; }
        public IReadOnlyList<Prop> Props { get; }

        /// <summary>데이터에서 만든다. 빈 영역이나 모르는 물체 종류처럼 만들 수 없는 값이 있으면 ArgumentException.</summary>
        public MapLayout(MapLayoutData data)
        {
            var problems = MapLayoutValidator.CheckStructure(data);
            if (problems.Count > 0)
            {
                throw new ArgumentException("맵 배치 데이터가 잘못됐다.\n" + string.Join("\n", problems));
            }

            Width = data.width;
            Depth = data.depth;
            Floor1 = data.floor1;
            Floor15 = data.floor15;
            Floor2 = data.floor2;
            WallHeight = data.wallHeight;
            WallThickness = data.wallThickness;
            RailingHeight = data.railingHeight;
            RailingThickness = data.railingThickness;
            EntranceAlcoveDepth = data.entranceAlcoveDepth;
            EntranceMarkMinX = data.entranceMarkMinX;
            EntranceSpawnX = data.entranceSpawnX;
            EntranceSpawnSpread = data.entranceSpawnSpread;
            GantryTop = data.gantryTop;
            GantryBeamThickness = data.gantryBeamThickness;
            IcicleMarkHeight = data.icicleMarkHeight;
            Gate = ToRect(data.gate.area);
            GateHeight = data.gate.height;
            RespawnZone = ToRect(data.respawnZone);
            TreeFoliage = ToRect(data.treeFoliage);
            TreeTrunkDiameter = data.treeTrunkDiameter;
            TreeTrunkHeight = data.treeTrunkHeight;

            Floors = ReadOnly(data.floors, floor => new FloorBlock(floor.name, ToRect(floor.area), floor.top));
            Ramps = ReadOnly(data.ramps,
                ramp => new Ramp(ramp.name, ToRect(ramp.area), ramp.high, ramp.low, ramp.descendsAlongX));
            Railings = ReadOnly(data.railings,
                railing => new Railing(railing.name, ToRect(railing.area), railing.bottom, railing.top));
            GantryBeams = ReadOnly(data.gantryBeams, ToRect);
            IcicleMarks = ReadOnly(data.icicleMarks, ToRect);
            Props = ReadOnly(data.props,
                // 회전은 0 이상 360 미만으로 접어 둔다. 검증기(발자국)와 빌더(Quaternion)가 같은 각도를 쓴다.
                prop => new Prop(prop.name, (PropKind)Enum.Parse(typeof(PropKind), prop.kind), ToRect(prop.area), prop.height,
                    MapFootprint.NormalizeRotation(prop.rotation)));

            // 입구의 표시 칸과 바닥 높이는 층과 계단이 정해진 뒤에 구한다. 바닥은 벽 바로 안쪽(0.5m)에서 잰다.
            Entrances = ReadOnly(data.entrances, entrance =>
            {
                var center = (entrance.minY + entrance.maxY) * 0.5f;
                return new Entrance(entrance.number, entrance.minY, entrance.maxY,
                    new MapRect(EntranceMarkMinX, entrance.minY, Width, entrance.maxY), FloorAt(Width - 0.5f, center),
                    ReadOnly(entrance.path, point => new Vector2(point.x, point.y)));
            });
        }

        /// <summary>입구마다 적이 거점까지 가는 길(Entrances와 같은 차례). 처음 물을 때 한 번 구한다.</summary>
        public IReadOnlyList<MapEntranceRoute> Routes
        {
            get
            {
                if (routes == null)
                {
                    var grid = new MapWalkGrid(this);
                    routes = Entrances.Select(entrance => new MapEntranceRoute(this, grid, entrance)).ToList();
                }

                return routes;
            }
        }

        private IReadOnlyList<MapEntranceRoute> routes;

        /// <summary>트리 줄기(콜라이더가 있는 원기둥)의 바닥을 감싸는 정사각형. 잎 가운데에 선다.</summary>
        public MapRect TreeTrunk => MapRect.Around(TreeFoliage.CenterX, TreeFoliage.CenterY, TreeTrunkDiameter);

        public float RespawnX => RespawnZone.CenterX;
        public float RespawnY => RespawnZone.CenterY;

        /// <summary>평면도 좌표와 높이를 Unity 좌표로 바꾼다.</summary>
        public Vector3 ToUnity(float x, float y, float height)
        {
            return new Vector3(x, height, Depth - y);
        }

        /// <summary>Unity 좌표(맵 루트 기준)를 평면도 좌표로 바꾼다. ToUnity의 거꾸로이고 높이는 버린다.</summary>
        public Vector2 ToPlan(Vector3 unity)
        {
            return new Vector2(unity.x, Depth - unity.z);
        }

        /// <summary>컨베이어 패널(#360)의 크기와 벨트 가장자리에서 떨어진 거리, m.</summary>
        public const float ConveyorPanelWidth = 1.4f;
        public const float ConveyorPanelHeight = 1.9f;
        public const float ConveyorPanelThickness = 0.2f;
        private const float ConveyorPanelGap = 0.2f;

        /// <summary>컨베이어 패널이 서는 자리: 벨트의 긴 변 가운데에서 맵 안쪽으로 조금 떨어진 곳. 넓은 면이 벨트 방향을 본다.</summary>
        public MapFootprint ConveyorPanel(Prop conveyor)
        {
            var belt = conveyor.Footprint;
            var alongX = conveyor.Area.SizeX >= conveyor.Area.SizeY;
            var offset = (alongX ? belt.HalfY : belt.HalfX) + ConveyorPanelGap + ConveyorPanelWidth * 0.5f;
            var one = alongX ? belt.ToPlan(0f, offset) : belt.ToPlan(offset, 0f);
            var other = alongX ? belt.ToPlan(0f, -offset) : belt.ToPlan(-offset, 0f);
            var middle = new Vector2(Width * 0.5f, Depth * 0.5f);
            var at = (one - middle).sqrMagnitude <= (other - middle).sqrMagnitude ? one : other;
            var halfX = (alongX ? ConveyorPanelThickness : ConveyorPanelWidth) * 0.5f;
            var halfY = (alongX ? ConveyorPanelWidth : ConveyorPanelThickness) * 0.5f;
            return new MapFootprint(new MapRect(at.x - halfX, at.y - halfY, at.x + halfX, at.y + halfY), conveyor.Rotation);
        }

        /// <summary>그 자리의 바닥 높이. 계단 위면 경사면 높이.</summary>
        public float FloorAt(float x, float y)
        {
            return FloorAt(x, y, out _);
        }

        public float FloorAt(float x, float y, out bool onRamp)
        {
            foreach (var ramp in Ramps)
            {
                if (ramp.Area.Contains(x, y))
                {
                    onRamp = true;
                    return ramp.HeightAt(x, y);
                }
            }

            onRamp = false;
            var height = Floor1;
            foreach (var floor in Floors)
            {
                if (floor.Area.Contains(x, y))
                {
                    height = Mathf.Max(height, floor.Top);
                }
            }

            return height;
        }

        /// <summary>
        /// 맵 안(0~Width × 0~Depth)에 있어야 하는 모든 사각형. 바깥 벽과 입구 밖 공간은 뺀다.
        /// 물체는 돌린 발자국을 감싸는 사각형이다(그것이 맵 안이면 네 꼭짓점이 모두 맵 안이다).
        /// </summary>
        public IEnumerable<(string Name, MapRect Area)> InteriorRects()
        {
            yield return ("Gate", Gate);
            yield return ("Respawn Zone", RespawnZone);
            foreach (var floor in Floors)
            {
                yield return (floor.Name, floor.Area);
            }

            foreach (var ramp in Ramps)
            {
                yield return (ramp.Name, ramp.Area);
            }

            foreach (var railing in Railings)
            {
                yield return (railing.Name, railing.Area);
            }

            foreach (var entrance in Entrances)
            {
                yield return ($"Entrance {entrance.Number}", entrance.Area);
            }

            for (var i = 0; i < GantryBeams.Count; i++)
            {
                yield return ($"Gantry Beam {i}", GantryBeams[i]);
            }

            for (var i = 0; i < IcicleMarks.Count; i++)
            {
                yield return ($"Icicle Mark {i + 1}", IcicleMarks[i]);
            }

            yield return ("Tree", TreeFoliage);
            yield return (MapObjectNames.TreeTrunk, TreeTrunk);

            foreach (var prop in Props)
            {
                yield return (prop.Name, prop.Footprint.Bounds);
            }
        }

        private static IReadOnlyList<TOut> ReadOnly<TIn, TOut>(TIn[] items, Converter<TIn, TOut> convert)
        {
            // 빠진 선택 목록(null)은 빈 목록으로 다룬다. 필수 목록(floors, entrances)은 CheckStructure가 먼저 막는다.
            return Array.AsReadOnly(Array.ConvertAll(items ?? Array.Empty<TIn>(), convert));
        }

        private static MapRect ToRect(MapRectData rect)
        {
            return new MapRect(rect.minX, rect.minY, rect.maxX, rect.maxY);
        }
    }
}
