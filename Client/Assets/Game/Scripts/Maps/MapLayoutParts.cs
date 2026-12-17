using System;
using System.Linq;
using UnityEngine;

namespace Game.Maps
{
    /// <summary>평면도 좌표의 사각형. x는 가로(오른쪽으로), y는 세로(아래로). 단위 m.</summary>
    public readonly struct MapRect
    {
        // 맞닿은 것은 겹친 것으로 보지 않는다. 돌린 발자국(MapFootprint)도 같은 값을 쓴다.
        internal const float TouchTolerance = 1e-3f;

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
    public readonly struct FloorBlock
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
    public readonly struct Ramp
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

    /// <summary>물체 종류. 데이터 파일에는 이름 그대로(예: "WoodenCrate") 적는다.</summary>
    public enum PropKind
    {
        WoodenCrate,
        GiftCrate,
        IcePillar,
        GantryPillar,
        Conveyor,
    }

    /// <summary>
    /// 층 위에 놓인 물체. 놓인 자리의 층 높이에서 Height만큼 솟는다.
    /// Area는 돌리기 전의 사각형이고, Rotation(도)만큼 Area 가운데를 축으로 돌아 있다. 바닥에서 차지하는 곳은 Footprint다.
    /// </summary>
    public readonly struct Prop
    {
        public readonly string Name;
        public readonly PropKind Kind;
        public readonly MapRect Area;
        public readonly float Height;
        public readonly float Rotation;

        public Prop(string name, PropKind kind, MapRect area, float height, float rotation = 0f)
        {
            Name = name;
            Kind = kind;
            Area = area;
            Height = height;
            Rotation = rotation;
        }

        public MapFootprint Footprint => new MapFootprint(Area, Rotation);
    }

    /// <summary>
    /// 평면도에서 본 물체의 발자국: 돌리기 전의 사각형 Area를 그 가운데를 축으로 Rotation(도)만큼 돌린 것.
    /// Rotation은 Unity의 Y축 회전(Quaternion.Euler(0, Rotation, 0))과 같다. 평면도 y는 Unity −Z라,
    /// 평면도에서 로컬 점 (a, b)는 (가운데 x + a cos − b sin, 가운데 y + a sin + b cos)에 놓인다(위에서 보면 양수가 시계 방향).
    /// <para>
    /// 0도와 180도는 Area를 그대로(소수 오차 없이) 쓴다. 회전을 넣기 전에 만든 배치(모두 0도)의 검사 결과가 바뀌면 안 되고,
    /// cos·sin을 거치면 맵 끝에 붙은 물체가 1e-6m 밖으로 나가는 식의 가짜 문제가 생기기 때문이다.
    /// </para>
    /// </summary>
    public readonly struct MapFootprint
    {
        public readonly MapRect Area;
        public readonly float Rotation;
        private readonly float sin;
        private readonly float cos;

        public MapFootprint(MapRect area, float rotation)
        {
            Area = area;
            Rotation = rotation;
            (sin, cos) = SinCos(rotation);
        }

        /// <summary>발자국이 Area와 같다(0도, 180도, 360도의 배수).</summary>
        public bool IsAxisAligned => sin == 0f;

        public float CenterX => Area.CenterX;
        public float CenterY => Area.CenterY;
        public float HalfX => Area.SizeX * 0.5f;
        public float HalfY => Area.SizeY * 0.5f;

        /// <summary>물체 로컬 좌표(가운데 기준, 돌리기 전 축)의 점을 평면도 좌표로.</summary>
        public Vector2 ToPlan(float localX, float localY)
        {
            return new Vector2(CenterX + localX * cos - localY * sin, CenterY + localX * sin + localY * cos);
        }

        /// <summary>네 꼭짓점. 돌리기 전 기준으로 (min, min), (max, min), (max, max), (min, max) 차례.</summary>
        public Vector2[] Corners()
        {
            if (IsAxisAligned)
            {
                return new[]
                {
                    new Vector2(Area.MinX, Area.MinY), new Vector2(Area.MaxX, Area.MinY),
                    new Vector2(Area.MaxX, Area.MaxY), new Vector2(Area.MinX, Area.MaxY),
                };
            }

            return new[] { ToPlan(-HalfX, -HalfY), ToPlan(HalfX, -HalfY), ToPlan(HalfX, HalfY), ToPlan(-HalfX, HalfY) };
        }

        /// <summary>발자국을 감싸는 축 정렬 사각형. 돌리지 않았으면 Area.</summary>
        public MapRect Bounds
        {
            get
            {
                if (IsAxisAligned)
                {
                    return Area;
                }

                var corners = Corners();
                return new MapRect(corners.Min(corner => corner.x), corners.Min(corner => corner.y),
                    corners.Max(corner => corner.x), corners.Max(corner => corner.y));
            }
        }

        /// <summary>점이 발자국 안(경계 포함)에 있다.</summary>
        public bool Contains(float x, float y)
        {
            if (IsAxisAligned)
            {
                return Area.Contains(x, y);
            }

            var dx = x - CenterX;
            var dy = y - CenterY;
            return Mathf.Abs(dx * cos + dy * sin) <= HalfX && Mathf.Abs(-dx * sin + dy * cos) <= HalfY;
        }

        /// <summary>겹친다(맞닿은 것은 겹친 것으로 보지 않는다). 둘 다 돌리지 않았으면 MapRect.Overlaps와 같다.</summary>
        public bool Overlaps(MapFootprint other)
        {
            return IsAxisAligned && other.IsAxisAligned
                ? Area.Overlaps(other.Area)
                : Overlaps(other, MapRect.TouchTolerance);
        }

        public bool Overlaps(MapRect other)
        {
            return Overlaps(new MapFootprint(other, 0f));
        }

        /// <summary>
        /// 분리축 판정: 두 사각형의 변 방향 네 축 모두에서 투영이 tolerance보다 많이 겹치면 겹친다.
        /// 볼록 다각형은 어느 한 축에서라도 떨어져 있으면 떨어져 있다.
        /// </summary>
        internal bool Overlaps(MapFootprint other, float tolerance)
        {
            var mine = Corners();
            var theirs = other.Corners();
            foreach (var axis in new[] { Axis(0), Axis(1), other.Axis(0), other.Axis(1) })
            {
                var (minA, maxA) = Project(mine, axis);
                var (minB, maxB) = Project(theirs, axis);
                if (!(Mathf.Min(maxA, maxB) - Mathf.Max(minA, minB) > tolerance))
                {
                    return false;
                }
            }

            return true;
        }

        public override string ToString()
        {
            return Rotation == 0f ? Area.ToString() : $"{Area} 회전 {Rotation}도";
        }

        private Vector2 Axis(int index)
        {
            return index == 0 ? new Vector2(cos, sin) : new Vector2(-sin, cos);
        }

        private static (float Min, float Max) Project(Vector2[] corners, Vector2 axis)
        {
            var min = float.PositiveInfinity;
            var max = float.NegativeInfinity;
            foreach (var corner in corners)
            {
                var value = Vector2.Dot(corner, axis);
                min = Mathf.Min(min, value);
                max = Mathf.Max(max, value);
            }

            return (min, max);
        }

        // 90도의 배수는 정확한 값(0, ±1)을 쓴다. Mathf.Cos(90°)는 0이 아니라 −4e-8이다.
        private static (float Sin, float Cos) SinCos(float degrees)
        {
            var turn = Mathf.Repeat(degrees, 360f);
            if (turn == 0f)
            {
                return (0f, 1f);
            }

            if (turn == 90f)
            {
                return (1f, 0f);
            }

            if (turn == 180f)
            {
                return (0f, -1f);
            }

            if (turn == 270f)
            {
                return (-1f, 0f);
            }

            var radians = turn * Mathf.Deg2Rad;
            return (Mathf.Sin(radians), Mathf.Cos(radians));
        }
    }

    /// <summary>난간이나 계단 옆벽. Bottom에서 Top까지(층 기준이 아닌 1F 지면 기준 높이).</summary>
    public readonly struct Railing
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

    /// <summary>
    /// 오른쪽 벽의 적 입구. Number는 기획서의 입구 번호(1부터)이고 WaveSpawner의 입구 번호는 Number - 1이다.
    /// Area(벽 안쪽에 칠하는 분홍 칸)와 Floor(입구 바닥 높이)는 배치에서 정해지므로 MapLayout이 채운다.
    /// </summary>
    public readonly struct Entrance
    {
        public readonly int Number;
        public readonly float MinY;
        public readonly float MaxY;
        public readonly MapRect Area;
        public readonly float Floor;

        public Entrance(int number, float minY, float maxY, MapRect area, float floor)
        {
            Number = number;
            MinY = minY;
            MaxY = maxY;
            Area = area;
            Floor = floor;
        }

        public float CenterY => (MinY + MaxY) * 0.5f;
    }
}
