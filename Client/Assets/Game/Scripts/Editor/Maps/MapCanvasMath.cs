using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.Maps.Editor
{
    /// <summary>
    /// 맵 편집 창의 평면도 보기: 캔버스(창 안 사각형) 좌표와 평면도 좌표(m)를 오간다.
    /// 평면도 y가 아래로 늘어 IMGUI 좌표와 방향이 같으므로 뒤집지 않는다. 화면 = (평면도 − Origin) × Zoom.
    /// </summary>
    [Serializable]
    internal struct MapView
    {
        public const float MinZoom = 2f;
        public const float MaxZoom = 400f;

        /// <summary>캔버스 왼쪽 위에 보이는 평면도 점(m).</summary>
        public Vector2 Origin;

        /// <summary>1m가 몇 픽셀인지.</summary>
        public float Zoom;

        public MapView(Vector2 origin, float zoom)
        {
            Origin = origin;
            Zoom = Mathf.Clamp(zoom, MinZoom, MaxZoom);
        }

        /// <summary>평면도 점을 캔버스 안 좌표(캔버스 왼쪽 위 = 0)로.</summary>
        public Vector2 ToCanvas(Vector2 plan) => (plan - Origin) * Zoom;

        /// <summary>캔버스 안 좌표를 평면도 점으로.</summary>
        public Vector2 ToPlan(Vector2 canvas) => Origin + canvas / Zoom;

        /// <summary>캔버스 점 pivot 아래의 평면도 점이 그대로 있게 확대·축소한다(휠).</summary>
        public MapView ZoomAround(Vector2 pivot, float factor)
        {
            var plan = ToPlan(pivot);
            var zoom = Mathf.Clamp(Zoom * factor, MinZoom, MaxZoom);
            return new MapView(plan - pivot / zoom, zoom);
        }

        /// <summary>캔버스에서 delta 픽셀만큼 끈 만큼 그림을 옮긴다.</summary>
        public MapView Pan(Vector2 delta) => new MapView(Origin - delta / Zoom, Zoom);

        /// <summary>평면도 사각형 area 전체가 캔버스(size 픽셀) 안에 margin 픽셀을 두고 가운데에 보이게.</summary>
        public static MapView Fit(MapRect area, Vector2 size, float margin)
        {
            var usable = new Vector2(Mathf.Max(size.x - 2f * margin, 1f), Mathf.Max(size.y - 2f * margin, 1f));
            var zoom = Mathf.Clamp(Mathf.Min(usable.x / area.SizeX, usable.y / area.SizeY), MinZoom, MaxZoom);
            return CenterOn(new Vector2(area.CenterX, area.CenterY), size, zoom);
        }

        /// <summary>평면도 점 center가 캔버스 가운데에 오게.</summary>
        public static MapView CenterOn(Vector2 center, Vector2 size, float zoom)
        {
            zoom = Mathf.Clamp(zoom, MinZoom, MaxZoom);
            return new MapView(center - size * 0.5f / zoom, zoom);
        }
    }

    /// <summary>선택한 물체에서 잡은 곳: 몸통(옮기기), 회전 손잡이, 크기 손잡이(X·Y는 물체 로컬 축의 −1, 0, 1. 변은 한쪽이 0).</summary>
    internal readonly struct MapGrip : IEquatable<MapGrip>
    {
        public static readonly MapGrip None = new MapGrip(MapGripKind.None, 0, 0);
        public static readonly MapGrip Body = new MapGrip(MapGripKind.Body, 0, 0);
        public static readonly MapGrip Rotate = new MapGrip(MapGripKind.Rotate, 0, 0);

        public readonly MapGripKind Kind;
        public readonly int X;
        public readonly int Y;

        private MapGrip(MapGripKind kind, int x, int y)
        {
            Kind = kind;
            X = x;
            Y = y;
        }

        public static MapGrip Resize(int x, int y)
        {
            if (x < -1 || x > 1 || y < -1 || y > 1 || (x == 0 && y == 0))
            {
                throw new ArgumentOutOfRangeException(nameof(x), $"크기 손잡이는 (−1~1, −1~1)에서 (0, 0)을 뺀 것이다. ({x}, {y})");
            }

            return new MapGrip(MapGripKind.Resize, x, y);
        }

        public bool Equals(MapGrip other) => Kind == other.Kind && X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is MapGrip other && Equals(other);
        public override int GetHashCode() => ((int)Kind * 7 + X + 2) * 7 + Y + 2;
        public override string ToString() => Kind == MapGripKind.Resize ? $"Resize({X}, {Y})" : Kind.ToString();
    }

    internal enum MapGripKind
    {
        None,
        Body,
        Rotate,
        Resize,
    }

    /// <summary>
    /// 캔버스 조작에서 화면과 상관없는 셈: 손잡이 자리와 잡기, 끌어서 정하는 크기와 회전. 창은 이 결과로 세션 명령을 부른다.
    /// </summary>
    internal static class MapCanvasMath
    {
        /// <summary>Q/E와 회전 버튼이 한 번에 돌리는 각도: 회전 맞춤 간격, 맞춤이 꺼져 있으면 15도.</summary>
        public static float RotateStep(float snapDegrees) => snapDegrees > 0f ? snapDegrees : 15f;

        /// <summary>손잡이를 잡는 반지름(픽셀).</summary>
        public const float GripRadiusPixels = 7f;

        /// <summary>화면에서 짧은 변이 이보다 작으면(양쪽 손잡이가 몸통을 거의 덮으면) 물체 안은 몸통으로 잡는다.</summary>
        public const float SmallPropPixels = GripRadiusPixels * 4f;

        /// <summary>회전 손잡이를 물체 위쪽 변(로컬 −y)에서 띄우는 거리(픽셀).</summary>
        public const float RotateGripOffsetPixels = 26f;

        /// <summary>크기 손잡이 여덟 개(로컬 축 부호)와 평면도 자리. 모서리 넷, 변 가운데 넷 차례.</summary>
        public static IEnumerable<(MapGrip Grip, Vector2 Plan)> ResizeGrips(MapFootprint footprint)
        {
            foreach (var (x, y) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1), (0, -1), (1, 0), (0, 1), (-1, 0) })
            {
                yield return (MapGrip.Resize(x, y), footprint.ToPlan(x * footprint.HalfX, y * footprint.HalfY));
            }
        }

        /// <summary>회전 손잡이 자리: 위쪽 변 가운데에서 로컬 −y로 RotateGripOffsetPixels만큼(확대와 상관없이 같은 픽셀).</summary>
        public static Vector2 RotateGripPlan(MapFootprint footprint, float zoom)
        {
            return footprint.ToPlan(0f, -footprint.HalfY - RotateGripOffsetPixels / zoom);
        }

        /// <summary>
        /// 선택한 물체의 어디를 잡았는지. 회전 손잡이(돌릴 수 있을 때만) → 모서리 → 변 → 몸통 차례로 본다.
        /// 손잡이는 GripRadiusPixels 안이면 잡는다. 다만 화면에서 짧은 변이 SmallPropPixels보다 작은 물체는 손잡이가 몸통을 다 덮으므로,
        /// 물체 안을 누르면 몸통(옮기기)이고 크기 손잡이는 물체 바깥쪽 반만 잡힌다.
        /// </summary>
        public static MapGrip HitGrip(MapFootprint footprint, Vector2 plan, float zoom, bool canRotate)
        {
            var radius = GripRadiusPixels / zoom;
            if (canRotate && Vector2.Distance(plan, RotateGripPlan(footprint, zoom)) <= radius)
            {
                return MapGrip.Rotate;
            }

            var small = Mathf.Min(footprint.Area.SizeX, footprint.Area.SizeY) * zoom < SmallPropPixels;
            if (small && footprint.Contains(plan.x, plan.y))
            {
                return MapGrip.Body;
            }

            foreach (var (grip, point) in ResizeGrips(footprint))
            {
                if (Vector2.Distance(plan, point) <= radius)
                {
                    return grip;
                }
            }

            return footprint.Contains(plan.x, plan.y) ? MapGrip.Body : MapGrip.None;
        }

        /// <summary>
        /// 크기 손잡이를 plan까지 끌었을 때의 새 크기와 고정할 쪽. 잡은 쪽의 반대 변이 제자리에 남는다
        /// (로컬 +x 변을 잡으면 Min 고정). 잡지 않은 축은 크기 그대로, 가운데 고정. 크기는 minSize 아래로 내려가지 않는다.
        /// 지금 발자국(current) 기준으로 센다: 반대 변이 늘 그대로이므로 드래그 중 매번 지금 상태에서 다시 세도 같은 결과다.
        /// 원기둥(square)은 정사각형을 지킨다: 잡은 축의 크기를 두 축에 함께 쓰고(모서리는 큰 쪽), 잡은 쪽 반대가 고정이다.
        /// </summary>
        public static (float SizeX, float SizeY, MapResizeAnchor AnchorX, MapResizeAnchor AnchorY) ResizeTarget(
            MapFootprint current, MapGrip grip, Vector2 plan, float minSize, bool square)
        {
            if (grip.Kind != MapGripKind.Resize)
            {
                throw new ArgumentException($"크기 손잡이가 아니다. {grip}", nameof(grip));
            }

            var local = current.ToLocal(plan.x, plan.y);
            var sizeX = grip.X != 0 ? Mathf.Max(grip.X * local.x + current.HalfX, minSize) : current.Area.SizeX;
            var sizeY = grip.Y != 0 ? Mathf.Max(grip.Y * local.y + current.HalfY, minSize) : current.Area.SizeY;
            if (square)
            {
                var size = grip.X != 0 && grip.Y != 0 ? Mathf.Max(sizeX, sizeY) : grip.X != 0 ? sizeX : sizeY;
                sizeX = size;
                sizeY = size;
            }

            return (sizeX, sizeY, Anchor(grip.X), Anchor(grip.Y));
        }

        /// <summary>
        /// 회전 손잡이를 plan까지 끌었을 때의 각도(도). 손잡이는 로컬 −y 쪽에 있고, 각도 r에서 로컬 −y는 평면도 (sin r, −cos r) 방향이다.
        /// 가운데와 겹치면 지금 각도를 그대로 둔다.
        /// </summary>
        public static float RotationTowards(Vector2 center, Vector2 plan, float current)
        {
            var d = plan - center;
            if (d.sqrMagnitude < 1e-8f)
            {
                return current;
            }

            return MapFootprint.NormalizeRotation(Mathf.Atan2(d.x, -d.y) * Mathf.Rad2Deg);
        }

        /// <summary>같은 자리를 다시 눌렀을 때 고를 다음 후보. 지금 고른 것이 후보에 없으면 첫째, 후보가 없으면 null.</summary>
        public static string NextCandidate(IReadOnlyList<string> candidates, string selected)
        {
            if (candidates.Count == 0)
            {
                return null;
            }

            var index = selected == null ? -1 : candidates.ToList().IndexOf(selected);
            return candidates[(index + 1) % candidates.Count];
        }

        private static MapResizeAnchor Anchor(int side)
        {
            return side > 0 ? MapResizeAnchor.Min : side < 0 ? MapResizeAnchor.Max : MapResizeAnchor.Center;
        }
    }

    /// <summary>
    /// 새 물체의 기본 크기와 높이. 지금 배치에 같은 종류가 있으면 그 첫 물체의 가로·세로·높이를 따르고, 없으면 Fallback 값이다.
    /// 갠트리 기둥은 놓는 자리의 바닥에서 갠트리 상단까지(보에 닿게), 얼음 기둥은 정사각형(원기둥)이다.
    /// </summary>
    internal static class MapPropDefaults
    {
        // 지금 하역장 파일의 같은 종류 물체를 반올림한 값. 같은 종류가 하나도 없을 때만 쓴다.
        private static readonly Dictionary<PropKind, (float SizeX, float SizeY, float Height)> Fallback =
            new Dictionary<PropKind, (float, float, float)>
            {
                { PropKind.WoodenCrate, (2.5f, 2.5f, 2.5f) },
                { PropKind.GiftCrate, (2.4f, 2.4f, 1.5f) },
                { PropKind.IcePillar, (1.9f, 1.9f, 4.5f) },
                { PropKind.GantryPillar, (2.6f, 2.6f, 0f) },
                { PropKind.Conveyor, (6f, 3.9f, 0.15f) },
            };

        public static (float SizeX, float SizeY, float Height) For(MapLayout layout, PropKind kind, float x, float y)
        {
            var (sizeX, sizeY, height) = Fallback[kind];
            foreach (var prop in layout.Props)
            {
                if (prop.Kind == kind)
                {
                    (sizeX, sizeY, height) = (prop.Area.SizeX, prop.Area.SizeY, prop.Height);
                    break;
                }
            }

            if (kind == PropKind.IcePillar)
            {
                sizeX = sizeY = Mathf.Max(sizeX, sizeY);
            }

            if (kind == PropKind.GantryPillar)
            {
                height = Mathf.Max(layout.GantryTop - layout.FloorAt(x, y), MapLayoutValidator.MinPropSize);
            }

            return (sizeX, sizeY, height);
        }
    }
}
