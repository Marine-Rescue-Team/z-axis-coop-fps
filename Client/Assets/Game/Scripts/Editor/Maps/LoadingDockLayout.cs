using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Maps.Editor
{
    /// <summary>평면도 좌표의 사각형. x는 가로(0~60, 오른쪽으로), y는 세로(0~35, 아래로). 단위 m.</summary>
    internal readonly struct MapRect
    {
        // 맞닿은 것은 겹친 것으로 보지 않는다.
        private const float TouchTolerance = 1e-3f;

        public readonly float MinX;
        public readonly float MinY;
        public readonly float MaxX;
        public readonly float MaxY;

        public MapRect(float minX, float minY, float maxX, float maxY)
        {
            if (!(maxX > minX) || !(maxY > minY))
            {
                throw new ArgumentException($"빈 사각형이다. ({minX}~{maxX}, {minY}~{maxY})");
            }

            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
        }

        public float SizeX => MaxX - MinX;
        public float SizeY => MaxY - MinY;
        public float CenterX => (MinX + MaxX) * 0.5f;
        public float CenterY => (MinY + MaxY) * 0.5f;

        /// <summary>가운데가 (x, y)이고 한 변이 size인 정사각형. 원기둥의 바닥을 감싸는 데 쓴다.</summary>
        public static MapRect Around(float x, float y, float size)
        {
            return new MapRect(x - size * 0.5f, y - size * 0.5f, x + size * 0.5f, y + size * 0.5f);
        }

        public bool Overlaps(MapRect other)
        {
            return MinX < other.MaxX - TouchTolerance && other.MinX < MaxX - TouchTolerance
                && MinY < other.MaxY - TouchTolerance && other.MinY < MaxY - TouchTolerance;
        }

        public bool Contains(float x, float y)
        {
            return x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;
        }

        public override string ToString()
        {
            return $"(x {MinX}~{MaxX}, y {MinY}~{MaxY})";
        }
    }

    /// <summary>바닥에서 Top까지 꽉 찬 층 덩어리.</summary>
    internal readonly struct FloorBlock
    {
        public readonly string Name;
        public readonly MapRect Area;
        public readonly float Top;

        public FloorBlock(string name, MapRect area, float top)
        {
            Name = name;
            Area = area;
            Top = top;
        }
    }

    /// <summary>
    /// 계단 하나. 높은 쪽 끝(최소 x 또는 최소 y)에서 낮은 쪽 끝으로 내려간다.
    /// 걷는 면은 매끈한 경사 하나이고 디딤판은 보이기만 한다.
    /// </summary>
    internal readonly struct Ramp
    {
        public readonly string Name;
        public readonly MapRect Area;
        public readonly float High;
        public readonly float Low;

        /// <summary>true면 +x로, false면 +y로 내려간다.</summary>
        public readonly bool DescendsAlongX;

        public Ramp(string name, MapRect area, float high, float low, bool descendsAlongX)
        {
            Name = name;
            Area = area;
            High = high;
            Low = low;
            DescendsAlongX = descendsAlongX;
        }

        public float Run => DescendsAlongX ? Area.SizeX : Area.SizeY;
        public float Width => DescendsAlongX ? Area.SizeY : Area.SizeX;
        public float Rise => High - Low;
        public float AngleDegrees => Mathf.Atan2(Rise, Run) * Mathf.Rad2Deg;

        public float HeightAt(float x, float y)
        {
            var along = DescendsAlongX ? x - Area.MinX : y - Area.MinY;
            return High - Rise * Mathf.Clamp01(along / Run);
        }
    }

    internal enum PropKind
    {
        WoodenCrate,
        GiftCrate,
        IcePillar,
        GantryPillar,
        Conveyor,
    }

    /// <summary>층 위에 놓인 물체. 놓인 자리의 층 높이에서 Height만큼 솟는다.</summary>
    internal readonly struct Prop
    {
        public readonly string Name;
        public readonly PropKind Kind;
        public readonly MapRect Area;
        public readonly float Height;

        public Prop(string name, PropKind kind, MapRect area, float height)
        {
            Name = name;
            Kind = kind;
            Area = area;
            Height = height;
        }
    }

    /// <summary>난간이나 계단 옆벽. Bottom에서 Top까지(층 기준이 아닌 1F 지면 기준 높이).</summary>
    internal readonly struct Railing
    {
        public readonly string Name;
        public readonly MapRect Area;
        public readonly float Bottom;
        public readonly float Top;

        public Railing(string name, MapRect area, float bottom, float top)
        {
            Name = name;
            Area = area;
            Bottom = bottom;
            Top = top;
        }
    }

    /// <summary>오른쪽 벽의 적 입구. Number는 기획서의 입구 번호(1~3)이고 WaveSpawner의 입구 번호는 Number - 1이다.</summary>
    internal readonly struct Entrance
    {
        public readonly int Number;
        public readonly float MinY;
        public readonly float MaxY;

        public Entrance(int number, float minY, float maxY)
        {
            Number = number;
            MinY = minY;
            MaxY = maxY;
        }

        public float CenterY => (MinY + MaxY) * 0.5f;

        /// <summary>벽 안쪽에 칠하는 입구 표시. 평면도의 분홍 칸.</summary>
        public MapRect Area => new MapRect(LoadingDockLayout.EntranceMarkMinX, MinY, LoadingDockLayout.Width, MaxY);

        public float Floor => LoadingDockLayout.FloorAt(LoadingDockLayout.Width - 0.5f, CenterY);
    }

    /// <summary>
    /// 선물 제작 하역장(#54)의 배치. 수치는 기획 평면도(Planning/intro-page/images/map-size.png, 60 × 35m, 임시)에서 읽은 값이다.
    /// 평면도 좌표: 가로 x 0~60(오른쪽으로), 세로 y 0~35(아래로), 왼쪽 위가 원점. Unity 좌표는 X = x, Z = 35 − y, Y = 높이.
    /// <para>
    /// 평면도와 다른 점(걷기와 길 찾기 때문에 고침):
    /// 1) 계단 세 곳의 진행을 늘렸다. 평면도대로면 가운데 56도, 2F→1.5F 39도, 1.5F→1F 35도라 이동 한계(slopeLimit·NavMesh 45도)를 넘거나 붙는다.
    ///    가운데는 위쪽 끝(x 21)과 폭 9.7m를 두고 아래쪽으로 4.2 → 10.5m(약 31도). 2F→1.5F는 아래쪽 끝(y 25)을 두고 위쪽으로 4 → 5.3m(약 31도).
    ///    1.5F→1F는 위쪽 끝(x 5.3)을 두고 아래쪽으로 4.4 → 5.2m(약 31도).
    /// 2) 늘린 가운데 계단에 걸리는 선물 상자(x 29~31.4)를 x 32.5~34.9로 3.5m 옮겼다.
    /// 3) 난간과 겹치는 선물 상자 둘을 2F 안쪽으로 옮겼다. y 8.2~12.1 → 8~11.9, y 23.3~25.2 → 22.9~24.8.
    /// 4) 난간을 더 둘렀다. 늘린 가운데 계단 양옆(y 12.1 선을 x 21부터, y 21.8 선), 2F→1.5F 계단 옆(x 5.3 선), y 25 선을 x 5.3부터.
    ///    낮아지는 계단 옆으로 떨어지거나 NavMesh가 계단 옆면을 턱으로 잇지 않게 한다. 가운데 계단의 1F 쪽 옆에는 옆벽을 둔다.
    /// 5) 갠트리 레일 중심을 평면도 그림에서 다시 재어 x 37.9, 51.45로 둔다(간격 13.5m). 아래쪽 기둥은 y 32.2~34.8.
    /// </para>
    /// </summary>
    internal static class LoadingDockLayout
    {
        public const float Width = 60f;
        public const float Depth = 35f;

        // 층 높이(1F 지면 기준).
        public const float Floor2 = 6.3f;
        public const float Floor15 = 3.1f;
        public const float Floor1 = 0f;

        /// <summary>
        /// 계단 경사의 상한(도). 엠버·적의 CharacterController slopeLimit와 NavMesh 에이전트 최대 경사가 45도라 여유를 둔다.
        /// </summary>
        public const float MaxRampAngle = 33f;

        public const float RailingHeight = 1.1f;
        public const float RailingThickness = 0.2f;

        // 바깥 벽. 2F(6.3m)에서 뛰어도 넘지 못하고 거점 구조물(2F 위 6.8m)보다 높게.
        public const float WallHeight = 14f;
        public const float WallThickness = 1f;

        // 입구 밖의 막힌 공간 깊이. 열린 입구로 맵 밖에 떨어지지 않게 한다.
        public const float EntranceAlcoveDepth = 3f;

        // 입구 표시(분홍 칸)는 벽 안쪽 1.4m.
        public const float EntranceMarkMinX = 58.6f;

        // 적이 나오는 자리. 스포너의 흩기 반경(2.5m)이 벽과 입구 폭 안에 들게 벽에서 3m 안쪽.
        public const float EntranceSpawnX = 57f;

        // 갠트리 레일: 머리 위라 길을 막지 않는다. 상단 15.8m, 보 두께는 임시.
        public const float GantryTop = 15.8f;
        public const float GantryBeamThickness = 1f;

        public const float ConveyorThickness = 0.15f;

        // 거점(창고 문): 왼쪽 벽 x 0~1.6, y 6.2~16.7(길이 10.5m), 2F 위로 6.8m.
        public static readonly MapRect Gate = new MapRect(0f, 6.2f, 1.6f, 16.7f);
        public const float GateHeight = 6.8f;

        // 부활 구역. 항상 비워 둔다. 플레이어 시작과 부활은 가운데.
        public static readonly MapRect RespawnZone = new MapRect(1.7f, 8f, 5.7f, 14.7f);

        public static readonly FloorBlock[] Floors =
        {
            new FloorBlock("2F Upper Band", new MapRect(0f, 0f, 60f, 12.1f), Floor2),
            new FloorBlock("2F Left", new MapRect(0f, 12.1f, 21f, 19.7f), Floor2),
            new FloorBlock("2F Left Lower", new MapRect(5.3f, 19.7f, 21f, 25f), Floor2),
            new FloorBlock("2F Stair Ledge", new MapRect(21f, 21.8f, 28.5f, 25f), Floor2),
            new FloorBlock("1.5F", new MapRect(0f, 25f, 5.3f, 35f), Floor15),
        };

        public static readonly Ramp[] Ramps =
        {
            new Ramp("Center Stairs 2F-1F", new MapRect(21f, 12.1f, 31.5f, 21.8f), Floor2, Floor1, true),
            new Ramp("Stairs 2F-1.5F", new MapRect(0f, 19.7f, 5.3f, 25f), Floor2, Floor15, false),
            new Ramp("Stairs 1.5F-1F", new MapRect(5.3f, 25f, 10.5f, 35f), Floor15, Floor1, true),
        };

        // 가운데 계단의 1F 쪽 옆벽 높이: 2F 덩어리가 끝나는 x 28.5에서 계단 면 높이(1.8m) + 난간 높이.
        private const float CenterStairGuardTop = 2.9f;

        public static readonly Railing[] Railings =
        {
            new Railing("Railing y12.1", new MapRect(21f, 11.9f, 60f, 12.1f), Floor2, Floor2 + RailingHeight),
            new Railing("Railing y21.8", new MapRect(21f, 21.8f, 28.5f, 22f), Floor2, Floor2 + RailingHeight),
            new Railing("Railing x28.5", new MapRect(28.3f, 21.8f, 28.5f, 25f), Floor2, Floor2 + RailingHeight),
            new Railing("Railing y25", new MapRect(5.3f, 24.8f, 28.5f, 25f), Floor2, Floor2 + RailingHeight),
            new Railing("Railing x5.3", new MapRect(5.3f, 19.7f, 5.5f, 24.8f), Floor2, Floor2 + RailingHeight),
            new Railing("Center Stairs Guard", new MapRect(28.5f, 21.6f, 31.5f, 21.8f), Floor1, CenterStairGuardTop),
        };

        public static readonly Entrance[] Entrances =
        {
            new Entrance(1, 1.6f, 7.2f),
            new Entrance(2, 14.7f, 20.3f),
            new Entrance(3, 27.3f, 32.9f),
        };

        // 갠트리 레일 보. 중심 x 37.9와 51.45, 폭 1.3m, y 12.4~35.
        public static readonly MapRect[] GantryBeams =
        {
            new MapRect(37.25f, 12.4f, 38.55f, 35f),
            new MapRect(50.8f, 12.4f, 52.1f, 35f),
        };

        private const float IcePillarDiameter = 1.9f;

        public static readonly Prop[] Props =
        {
            // 나무상자: 높이 2.5m, 가장 큰 것 5.1m.
            new Prop("Wooden Crate 1 (Large)", PropKind.WoodenCrate, new MapRect(12.7f, 1.4f, 17.3f, 6.6f), 5.1f),
            new Prop("Wooden Crate 2", PropKind.WoodenCrate, new MapRect(20.3f, 3.7f, 23f, 6.3f), 2.5f),
            new Prop("Wooden Crate 3", PropKind.WoodenCrate, new MapRect(17.3f, 13.3f, 19.7f, 15.7f), 2.5f),
            new Prop("Wooden Crate 4", PropKind.WoodenCrate, new MapRect(9f, 21.1f, 11.9f, 24f), 2.5f),
            new Prop("Wooden Crate 5", PropKind.WoodenCrate, new MapRect(13.5f, 21.1f, 16.4f, 24f), 2.5f),
            new Prop("Wooden Crate 6", PropKind.WoodenCrate, new MapRect(12.6f, 29.4f, 15.2f, 31.9f), 2.5f),
            new Prop("Wooden Crate 7", PropKind.WoodenCrate, new MapRect(54.7f, 21.6f, 57.2f, 24.3f), 2.5f),

            // 선물 상자: 높이 1~2.7m. 평면도에 높이가 따로 없어 큰 것을 높게 둔다.
            new Prop("Gift Box 1", PropKind.GiftCrate, new MapRect(34.3f, 8f, 36.7f, 11.9f), 2f),
            new Prop("Gift Box 2", PropKind.GiftCrate, new MapRect(43.7f, 7.6f, 46f, 10f), 1.2f),
            new Prop("Gift Box 3", PropKind.GiftCrate, new MapRect(32.5f, 14.8f, 34.9f, 17.1f), 1.5f),
            new Prop("Gift Box 4", PropKind.GiftCrate, new MapRect(43f, 19.4f, 47f, 23.3f), 2.7f),
            new Prop("Gift Box 5", PropKind.GiftCrate, new MapRect(24.9f, 22.9f, 28.3f, 24.8f), 1f),
            new Prop("Gift Box 6", PropKind.GiftCrate, new MapRect(41.1f, 25.2f, 43.6f, 27.6f), 1.5f),
            new Prop("Gift Box 7", PropKind.GiftCrate, new MapRect(18.6f, 32.1f, 20.8f, 35f), 1.2f),

            // 얼음 기둥: 지름 1.9m, 높이 4.2~4.6m. 2F 두 곳, 1F 두 곳.
            new Prop("Ice Pillar 1", PropKind.IcePillar, MapRect.Around(24.1f, 8f, IcePillarDiameter), 4.4f),
            new Prop("Ice Pillar 2", PropKind.IcePillar, MapRect.Around(55.5f, 10.8f, IcePillarDiameter), 4.6f),
            new Prop("Ice Pillar 3", PropKind.IcePillar, MapRect.Around(46.5f, 14.3f, IcePillarDiameter), 4.2f),
            new Prop("Ice Pillar 4", PropKind.IcePillar, MapRect.Around(31.4f, 27f, IcePillarDiameter), 4.5f),

            // 갠트리 레일 양 끝 기둥(약 2.6 × 2.6m). 레일 상단까지 솟는다.
            new Prop("Gantry Pillar A North", PropKind.GantryPillar, new MapRect(36.6f, 12.4f, 39.2f, 15f), GantryTop),
            new Prop("Gantry Pillar A South", PropKind.GantryPillar, new MapRect(36.6f, 32.2f, 39.2f, 34.8f), GantryTop),
            new Prop("Gantry Pillar B North", PropKind.GantryPillar, new MapRect(50.15f, 12.4f, 52.75f, 15f), GantryTop),
            new Prop("Gantry Pillar B South", PropKind.GantryPillar, new MapRect(50.15f, 32.2f, 52.75f, 34.8f), GantryTop),

            // 컨베이어 31.5 × 3.9m. 움직이지 않는 얇은 판이다(올라설 수 있는 높이).
            new Prop("Conveyor A", PropKind.Conveyor, new MapRect(25f, 2.3f, 56.5f, 6.2f), ConveyorThickness),
            new Prop("Conveyor B", PropKind.Conveyor, new MapRect(25f, 28.2f, 56.5f, 32.1f), ConveyorThickness),
        };

        /// <summary>
        /// 기획서 표의 입구별 거점까지 경로 길이(m, 프로토타입에서 잰 임시 값). 순서는 Entrances와 같다.
        /// </summary>
        public static readonly float[] PlannedRouteLengths = { 58.6f, 56.6f, 66.9f };

        public static float RespawnX => RespawnZone.CenterX;
        public static float RespawnY => RespawnZone.CenterY;

        /// <summary>평면도 좌표와 높이를 Unity 좌표로 바꾼다.</summary>
        public static Vector3 ToUnity(float x, float y, float height)
        {
            return new Vector3(x, height, Depth - y);
        }

        /// <summary>그 자리의 바닥 높이. 계단 위면 경사면 높이.</summary>
        public static float FloorAt(float x, float y)
        {
            return FloorAt(x, y, out _);
        }

        public static float FloorAt(float x, float y, out bool onRamp)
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

        /// <summary>맵 안(0~60 × 0~35)에 있어야 하는 모든 사각형. 바깥 벽과 입구 밖 공간은 뺀다.</summary>
        public static IEnumerable<(string Name, MapRect Area)> InteriorRects()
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

            for (var i = 0; i < GantryBeams.Length; i++)
            {
                yield return ($"Gantry Beam {i}", GantryBeams[i]);
            }

            foreach (var prop in Props)
            {
                yield return (prop.Name, prop.Area);
            }
        }
    }
}
