using System;
using UnityEngine;

namespace Game.Maps
{
    /// <summary>평면도 좌표의 사각형. x는 가로(오른쪽으로), y는 세로(아래로). 단위 m.</summary>
    public readonly struct MapRect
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

    /// <summary>층 위에 놓인 물체. 놓인 자리의 층 높이에서 Height만큼 솟는다.</summary>
    public readonly struct Prop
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
