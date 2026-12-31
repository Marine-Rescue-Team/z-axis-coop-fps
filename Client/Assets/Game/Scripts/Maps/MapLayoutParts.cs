using System;
using System.Collections.Generic;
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

        /// <summary>
        /// 던지지 않는 사각형: max가 min보다 크지 않으면(소수 반올림으로 뭉개진 아주 얇은 사각형) max를 min 바로 위의 float로 올린다.
        /// 계산으로 얻는 감싸는 사각형(MapFootprint.Bounds)이 검사 도중 예외로 멈추지 않게 한다.
        /// </summary>
        internal static MapRect Loose(float minX, float minY, float maxX, float maxY)
        {
            return new MapRect(minX, minY, maxX > minX ? maxX : NextUp(minX), maxY > minY ? maxY : NextUp(minY));
        }

        private static float NextUp(float value)
        {
            if (value == 0f)
            {
                return float.Epsilon;
            }

            var bits = BitConverter.ToInt32(BitConverter.GetBytes(value), 0);
            return BitConverter.ToSingle(BitConverter.GetBytes(value > 0f ? bits + 1 : bits - 1), 0);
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
    /// 90도의 배수는 평면도의 축 정렬 사각형(PlanRect)으로 다룬다. 0도·180도는 Area 그대로, 90도·270도는 가로·세로 반 크기를 바꾼
    /// 사각형을 decimal로 셈한다. 회전을 넣기 전에 만든 배치(모두 0도)의 검사 결과가 바뀌면 안 되고, cos·sin을 거치면
    /// 벽에 붙인 물체가 1e-6m 밖으로 나가는 식의 가짜 문제가 생기기 때문이다.
    /// </para>
    /// </summary>
    public readonly struct MapFootprint
    {
        /// <summary>점이 발자국 안인지 볼 때 변 바깥으로 봐주는 거리(m). 자기 꼭짓점이 회전 오차로 밖이 되지 않게.</summary>
        public const float ContainsTolerance = 1e-4f;

        // decimal로 셈해도 넘치지 않는 좌표의 한계.
        private const float DecimalLimit = 1e15f;

        public readonly MapRect Area;
        public readonly float Rotation;
        private readonly float sin;
        private readonly float cos;
        private readonly MapRect planRect;

        public MapFootprint(MapRect area, float rotation)
        {
            Area = area;
            Rotation = rotation;
            (sin, cos) = SinCos(rotation);
            planRect = sin == 0f ? area : cos == 0f ? QuarterTurn(area) : default;
        }

        /// <summary>발자국이 평면도의 축 정렬 사각형이다(90도의 배수). 그 사각형은 PlanRect.</summary>
        public bool IsAxisAligned => sin == 0f || cos == 0f;

        public float CenterX => Area.CenterX;
        public float CenterY => Area.CenterY;
        public float HalfX => Area.SizeX * 0.5f;
        public float HalfY => Area.SizeY * 0.5f;

        /// <summary>
        /// 0 이상 360 미만으로 접은 각도. 아주 작은 음수에서 Mathf.Repeat가 360을 돌려주는 경우도 0으로 접는다. −0은 0이 된다.
        /// 배치 파일을 읽는 곳(MapLayoutJson.Parse, MapLayout, 편집 세션)이 한 번 접어 검증기와 빌더가 같은 값을 쓴다.
        /// </summary>
        public static float NormalizeRotation(float degrees)
        {
            var turn = Mathf.Repeat(degrees, 360f);
            return turn >= 360f ? 0f : turn + 0f;
        }

        /// <summary>물체 로컬 좌표(가운데 기준, 돌리기 전 축)의 점을 평면도 좌표로.</summary>
        public Vector2 ToPlan(float localX, float localY)
        {
            return new Vector2(CenterX + localX * cos - localY * sin, CenterY + localX * sin + localY * cos);
        }

        /// <summary>평면도 점을 물체 로컬 좌표(가운데 기준, 돌리기 전 축)로. 크기 손잡이를 끌 때 마우스 위치를 물체 축으로 옮기는 데 쓴다.</summary>
        public Vector2 ToLocal(float x, float y)
        {
            var dx = x - CenterX;
            var dy = y - CenterY;
            return new Vector2(dx * cos + dy * sin, -dx * sin + dy * cos);
        }

        /// <summary>90도의 배수일 때 평면도의 축 정렬 사각형. 아니면 Bounds와 같다.</summary>
        public MapRect PlanRect => IsAxisAligned ? planRect : Bounds;

        /// <summary>
        /// 네 꼭짓점. 로컬 (−반 가로, −반 세로), (+, −), (+, +), (−, +) 차례이고 각 꼭짓점은 ToPlan과 같은 자리다
        /// (180도에서도 차례가 뒤집히지 않는다). 90도의 배수는 PlanRect의 꼭짓점을 그대로 쓴다.
        /// </summary>
        public Vector2[] Corners()
        {
            if (!IsAxisAligned)
            {
                return new[] { ToPlan(-HalfX, -HalfY), ToPlan(HalfX, -HalfY), ToPlan(HalfX, HalfY), ToPlan(-HalfX, HalfY) };
            }

            var corners = new Vector2[4];
            var signs = new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) };
            for (var i = 0; i < 4; i++)
            {
                var (a, b) = signs[i];
                corners[i] = new Vector2(a * cos - b * sin > 0f ? planRect.MaxX : planRect.MinX,
                    a * sin + b * cos > 0f ? planRect.MaxY : planRect.MinY);
            }

            return corners;
        }

        /// <summary>발자국을 감싸는 축 정렬 사각형. 90도의 배수면 PlanRect. 아주 얇은 물체라도 던지지 않는다.</summary>
        public MapRect Bounds
        {
            get
            {
                if (IsAxisAligned)
                {
                    return planRect;
                }

                var corners = Corners();
                return MapRect.Loose(corners.Min(corner => corner.x), corners.Min(corner => corner.y),
                    corners.Max(corner => corner.x), corners.Max(corner => corner.y));
            }
        }

        /// <summary>점이 발자국 안(경계 포함, ContainsTolerance만큼 봐준다)에 있다.</summary>
        public bool Contains(float x, float y)
        {
            if (IsAxisAligned)
            {
                return x >= planRect.MinX - ContainsTolerance && x <= planRect.MaxX + ContainsTolerance
                    && y >= planRect.MinY - ContainsTolerance && y <= planRect.MaxY + ContainsTolerance;
            }

            var local = ToLocal(x, y);
            return Mathf.Abs(local.x) <= HalfX + ContainsTolerance && Mathf.Abs(local.y) <= HalfY + ContainsTolerance;
        }

        /// <summary>
        /// 겹친다: 어느 방향으로든 TouchTolerance보다 깊이 파고든다(맞닿은 것은 겹친 것으로 보지 않는다).
        /// 둘 다 90도의 배수면 PlanRect끼리 MapRect.Overlaps와 같다.
        /// </summary>
        public bool Overlaps(MapFootprint other)
        {
            return IsAxisAligned && other.IsAxisAligned
                ? planRect.Overlaps(other.planRect)
                : Overlaps(other, MapRect.TouchTolerance);
        }

        public bool Overlaps(MapRect other)
        {
            return Overlaps(new MapFootprint(other, 0f));
        }

        /// <summary>
        /// 분리축 판정: 두 사각형의 변 방향 네 축 모두에서 침투 깊이(한쪽이 다른 쪽으로 파고든 길이,
        /// Min(maxA − minB, maxB − minA))가 tolerance보다 크면 겹친다. 교집합 길이가 아니라 침투 깊이를 봐야
        /// 폭이 tolerance보다 얇은 물체가 다른 사각형 안에 통째로 들어 있어도 겹침으로 본다(MapRect.Overlaps와 같은 뜻).
        /// </summary>
        internal bool Overlaps(MapFootprint other, float tolerance)
        {
            var mine = Corners();
            var theirs = other.Corners();
            foreach (var axis in new[] { Axis(0), Axis(1), other.Axis(0), other.Axis(1) })
            {
                var (minA, maxA) = Project(mine, axis);
                var (minB, maxB) = Project(theirs, axis);
                if (!(Mathf.Min(maxA - minB, maxB - minA) > tolerance))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>점에서 발자국까지의 가장 짧은 거리. 안이면 0.</summary>
        public float DistanceTo(float x, float y)
        {
            return Contains(x, y) ? 0f : MapPolygon.DistanceToEdges(new Vector2(x, y), Corners());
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

        /// <summary>90도·270도 돌린 사각형: 가운데는 그대로, 가로 반 크기와 세로 반 크기를 바꾼다. decimal로 셈해 깔끔한 값이 나온다.</summary>
        private static MapRect QuarterTurn(MapRect area)
        {
            if (Mathf.Abs(area.MinX) < DecimalLimit && Mathf.Abs(area.MaxX) < DecimalLimit
                && Mathf.Abs(area.MinY) < DecimalLimit && Mathf.Abs(area.MaxY) < DecimalLimit)
            {
                var centerX = ((decimal)area.MinX + (decimal)area.MaxX) / 2m;
                var centerY = ((decimal)area.MinY + (decimal)area.MaxY) / 2m;
                var halfX = ((decimal)area.MaxX - (decimal)area.MinX) / 2m;
                var halfY = ((decimal)area.MaxY - (decimal)area.MinY) / 2m;
                return MapRect.Loose((float)(centerX - halfY), (float)(centerY - halfX), (float)(centerX + halfY),
                    (float)(centerY + halfX));
            }

            return MapRect.Loose(area.CenterX - area.SizeY * 0.5f, area.CenterY - area.SizeX * 0.5f,
                area.CenterX + area.SizeY * 0.5f, area.CenterY + area.SizeX * 0.5f);
        }

        // 90도의 배수는 정확한 값(0, ±1)을 쓴다. Mathf.Cos(90°)는 0이 아니라 −4e-8이다.
        private static (float Sin, float Cos) SinCos(float degrees)
        {
            var turn = NormalizeRotation(degrees);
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

    /// <summary>평면도 볼록 다각형 셈(발자국이 층 바닥에 덮이는지, 점과 다각형 사이 거리).</summary>
    internal static class MapPolygon
    {
        /// <summary>점에서 다각형 둘레(변들)까지의 가장 짧은 거리. 길이가 0인 변은 그 점까지의 거리로 본다.</summary>
        public static float DistanceToEdges(Vector2 point, IReadOnlyList<Vector2> corners)
        {
            var best = float.PositiveInfinity;
            for (var i = 0; i < corners.Count; i++)
            {
                var from = corners[i];
                var edge = corners[(i + 1) % corners.Count] - from;
                var length = edge.sqrMagnitude;
                var t = length > 0f ? Mathf.Clamp01(Vector2.Dot(point - from, edge) / length) : 0f;
                best = Mathf.Min(best, Vector2.Distance(point, from + edge * t));
            }

            return best;
        }

        /// <summary>볼록 다각형 넓이.</summary>
        public static float Area(IReadOnlyList<Vector2> polygon)
        {
            var twice = 0f;
            for (var i = 0; i < polygon.Count; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Count];
                twice += a.x * b.y - b.x * a.y;
            }

            return Mathf.Abs(twice) * 0.5f;
        }

        /// <summary>볼록 다각형에서 축 정렬 사각형을 뺀 나머지. 볼록 조각 넷(왼쪽, 오른쪽, 가운데 띠의 위·아래)까지로 나온다.</summary>
        public static IEnumerable<List<Vector2>> Subtract(List<Vector2> polygon, MapRect rect)
        {
            var middle = Clip(Clip(polygon, new Vector2(-1f, 0f), -rect.MinX), new Vector2(1f, 0f), rect.MaxX);
            var pieces = new[]
            {
                Clip(polygon, new Vector2(1f, 0f), rect.MinX), Clip(polygon, new Vector2(-1f, 0f), -rect.MaxX),
                Clip(middle, new Vector2(0f, 1f), rect.MinY), Clip(middle, new Vector2(0f, -1f), -rect.MaxY),
            };
            return pieces.Where(piece => piece.Count >= 3);
        }

        /// <summary>볼록 다각형을 반평면 dot(점, normal) ≤ offset으로 자른다(Sutherland–Hodgman).</summary>
        private static List<Vector2> Clip(List<Vector2> polygon, Vector2 normal, float offset)
        {
            var result = new List<Vector2>();
            for (var i = 0; i < polygon.Count; i++)
            {
                var current = polygon[i];
                var next = polygon[(i + 1) % polygon.Count];
                var currentSide = Vector2.Dot(current, normal) - offset;
                var nextSide = Vector2.Dot(next, normal) - offset;
                if (currentSide <= 0f)
                {
                    result.Add(current);
                }

                if ((currentSide < 0f && nextSide > 0f) || (currentSide > 0f && nextSide < 0f))
                {
                    result.Add(Vector2.Lerp(current, next, currentSide / (currentSide - nextSide)));
                }
            }

            return result;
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

        /// <summary>적이 거점까지 가며 차례로 지날 점(평면도). 비어 있으면 가장 짧은 길로 간다.</summary>
        public readonly IReadOnlyList<Vector2> Path;

        public Entrance(int number, float minY, float maxY, MapRect area, float floor, IReadOnlyList<Vector2> path)
        {
            Number = number;
            MinY = minY;
            MaxY = maxY;
            Area = area;
            Floor = floor;
            Path = path;
        }

        public float CenterY => (MinY + MaxY) * 0.5f;
    }
}
