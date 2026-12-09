using System.Collections.Generic;
using System.Linq;
using Game.Maps.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Game.Maps.Tests
{
    /// <summary>하역장 배치 데이터(#54): 평면도 치수와 비어 있어야 할 곳, 겹침, 층 경계, 계단 경사.</summary>
    public class LoadingDockLayoutTests
    {
        private const float Tolerance = 1e-3f;

        // 층 경계에 걸치는지 볼 때 모서리에서 이만큼 안쪽을 본다.
        private const float EdgeInset = 0.01f;

        // 걸을 수 있는 경사의 한계. 엠버·적의 CharacterController slopeLimit와 NavMesh 에이전트 최대 경사.
        private const float MovementSlopeLimit = 45f;

        [Test]
        public void AllRects_AreInsideMap()
        {
            foreach (var (name, area) in LoadingDockLayout.InteriorRects())
            {
                Assert.That(area.MinX, Is.GreaterThanOrEqualTo(0f), name);
                Assert.That(area.MinY, Is.GreaterThanOrEqualTo(0f), name);
                Assert.That(area.MaxX, Is.LessThanOrEqualTo(LoadingDockLayout.Width), name);
                Assert.That(area.MaxY, Is.LessThanOrEqualTo(LoadingDockLayout.Depth), name);
            }
        }

        [Test]
        public void Entrances_AreThreeOnRightWall_WithPlannedWidth()
        {
            Assert.That(LoadingDockLayout.Entrances.Select(entrance => entrance.Number), Is.EqualTo(new[] { 1, 2, 3 }));
            foreach (var entrance in LoadingDockLayout.Entrances)
            {
                Assert.That(entrance.Area.MaxX, Is.EqualTo(LoadingDockLayout.Width), $"입구 {entrance.Number}");
                Assert.That(entrance.MaxY - entrance.MinY, Is.EqualTo(5.6f).Within(Tolerance), $"입구 {entrance.Number}");
            }

            // 입구 1은 2F, 입구 2와 3은 1F 길이다.
            Assert.That(LoadingDockLayout.Entrances[0].Floor, Is.EqualTo(LoadingDockLayout.Floor2));
            Assert.That(LoadingDockLayout.Entrances[1].Floor, Is.EqualTo(LoadingDockLayout.Floor1));
            Assert.That(LoadingDockLayout.Entrances[2].Floor, Is.EqualTo(LoadingDockLayout.Floor1));
        }

        [Test]
        public void Gate_IsOnLeftWallOf2F_WithPlannedLength()
        {
            var gate = LoadingDockLayout.Gate;

            Assert.That(gate.MinX, Is.EqualTo(0f));
            Assert.That(gate.SizeY, Is.EqualTo(10.5f).Within(Tolerance));
            Assert.That(LoadingDockLayout.FloorAt(gate.CenterX, gate.CenterY), Is.EqualTo(LoadingDockLayout.Floor2));
        }

        [Test]
        public void RespawnZone_IsOn2F_AndKeptClear()
        {
            var zone = LoadingDockLayout.RespawnZone;

            AssertOnSingleFloor("부활 구역", zone, LoadingDockLayout.Floor2);
            Assert.That(zone.Overlaps(LoadingDockLayout.Gate), Is.False);
            foreach (var (name, area) in Obstacles())
            {
                Assert.That(area.Overlaps(zone), Is.False, $"{name} {area}이 부활 구역과 겹친다.");
            }
        }

        [Test]
        public void Props_DoNotOverlapEachOtherOrRailingsOrStairs()
        {
            var props = LoadingDockLayout.Props;
            for (var i = 0; i < props.Length; i++)
            {
                for (var j = i + 1; j < props.Length; j++)
                {
                    Assert.That(props[i].Area.Overlaps(props[j].Area), Is.False,
                        $"{props[i].Name} {props[i].Area}와 {props[j].Name} {props[j].Area}가 겹친다.");
                }
            }

            // 난간끼리는 모서리에서 맞물리므로 물체와만 본다.
            foreach (var prop in props)
            {
                foreach (var railing in LoadingDockLayout.Railings)
                {
                    Assert.That(prop.Area.Overlaps(railing.Area), Is.False,
                        $"{prop.Name} {prop.Area}와 {railing.Name} {railing.Area}가 겹친다.");
                }

                foreach (var ramp in LoadingDockLayout.Ramps)
                {
                    Assert.That(prop.Area.Overlaps(ramp.Area), Is.False, $"{prop.Name}이 {ramp.Name} 위에 있다.");
                }

                Assert.That(prop.Area.Overlaps(LoadingDockLayout.Gate), Is.False, prop.Name);
                Assert.That(prop.Area.Overlaps(LoadingDockLayout.TreeFoliage), Is.False, prop.Name);
            }
        }

        [Test]
        public void RailingsAndGuards_StayOutsideStairs()
        {
            foreach (var railing in LoadingDockLayout.Railings)
            {
                foreach (var ramp in LoadingDockLayout.Ramps)
                {
                    Assert.That(railing.Area.Overlaps(ramp.Area), Is.False,
                        $"{railing.Name} {railing.Area}이 {ramp.Name} {ramp.Area}의 폭을 줄인다.");
                }
            }
        }

        [Test]
        public void Railings_AreTallerThanEmberJump()
        {
            // 엠버 점프 높이: jumpSpeed² / (2 × gravity) = 7² / 40 ≈ 1.23m(Data/Heroes/Ember.asset).
            // 공중에서도 턱 오르기(CharacterController stepOffset 0.3m)가 적용돼, 플레이에서 1.5m 난간은 점프 정점에서 넘어갔다.
            const float emberStepOffset = 0.3f;
            const float emberJumpHeight = 7f * 7f / (2f * 20f);

            foreach (var railing in LoadingDockLayout.Railings)
            {
                var floor = LoadingDockLayout.FloorAt(railing.Area.CenterX, railing.Area.CenterY);
                Assert.That(railing.Top - Mathf.Max(floor, railing.Bottom), Is.GreaterThan(emberJumpHeight + emberStepOffset), railing.Name);
            }
        }

        /// <summary>
        /// NavMesh(에이전트 반지름 0.5m)는 1m 넘는 틈을 길로 열지만 배불뚝이(반지름 0.65m + 접촉 여유 0.08m)는 1.46m가 있어야 지나간다.
        /// 길을 막는 것끼리의 틈이 0.8m 이하(NavMesh도 막힘)이거나 1.8m 이상(배불뚝이도 지나감)이어야 한다. 같은 층끼리만 본다.
        /// 이 틈 검사가 있으므로 경로 테스트에서 모퉁이마다 배불뚝이 폭을 따로 재지 않는다
        /// (NavMesh 모퉁이는 장애물에서 에이전트 반지름만큼만 떨어져 있어 0.73m 구로 재면 길이 넓어도 늘 닿는다).
        /// </summary>
        [Test]
        public void Blockers_LeaveNoGapOnlyNavMeshCanPass()
        {
            var blockers = Blockers().ToArray();
            for (var i = 0; i < blockers.Length; i++)
            {
                for (var j = i + 1; j < blockers.Length; j++)
                {
                    if (blockers[i].Floor == blockers[j].Floor)
                    {
                        AssertGapIsClear(blockers[i].Name, blockers[i].Shape, blockers[j].Name, blockers[j].Shape);
                    }
                }

                foreach (var (name, area) in WallsAround(blockers[i].Floor))
                {
                    AssertGapIsClear(blockers[i].Name, blockers[i].Shape, name, Shape.Of(area));
                }
            }
        }

        [Test]
        public void EntranceSpawnCircle_ClearsConveyorsAndEntranceWalls()
        {
            // 배불뚝이 반지름을 더한 흩기 원이 컨베이어 끝, 입구 양옆, 입구 밖 공간의 뒷벽 안에 든다.
            const float potbellyRadius = 0.65f;
            var reach = LoadingDockLayout.EntranceSpawnSpread + potbellyRadius;
            var conveyorEnd = LoadingDockLayout.Props.Where(prop => prop.Kind == PropKind.Conveyor).Max(prop => prop.Area.MaxX);

            Assert.That(LoadingDockLayout.EntranceSpawnX - reach, Is.GreaterThan(conveyorEnd));
            Assert.That(LoadingDockLayout.EntranceSpawnX + reach,
                Is.LessThan(LoadingDockLayout.Width + LoadingDockLayout.EntranceAlcoveDepth));
            foreach (var entrance in LoadingDockLayout.Entrances)
            {
                Assert.That(reach, Is.LessThan((entrance.MaxY - entrance.MinY) * 0.5f), $"입구 {entrance.Number}");
            }
        }

        [Test]
        public void IcicleMarks_HangUnderGantryBeams()
        {
            foreach (var mark in LoadingDockLayout.IcicleMarks)
            {
                Assert.That(LoadingDockLayout.GantryBeams.Count(beam => beam.Overlaps(mark)), Is.EqualTo(1), mark.ToString());
            }
        }

        [Test]
        public void Props_DoNotStraddleFloorEdges()
        {
            foreach (var prop in LoadingDockLayout.Props)
            {
                var floor = LoadingDockLayout.FloorAt(prop.Area.CenterX, prop.Area.CenterY);
                AssertOnSingleFloor(prop.Name, prop.Area, floor);
            }
        }

        [Test]
        public void PlannedCounts_FourteenCratesAndFourIcePillars()
        {
            var kinds = LoadingDockLayout.Props.GroupBy(prop => prop.Kind).ToDictionary(group => group.Key, group => group.Count());

            Assert.That(kinds[PropKind.WoodenCrate], Is.EqualTo(7));
            Assert.That(kinds[PropKind.GiftCrate], Is.EqualTo(7));
            Assert.That(kinds[PropKind.IcePillar], Is.EqualTo(4));
            Assert.That(kinds[PropKind.Conveyor], Is.EqualTo(2));
        }

        [Test]
        public void Ramps_AreWalkable_AndConnectTheirFloors()
        {
            Assert.That(LoadingDockLayout.MaxRampAngle, Is.LessThan(MovementSlopeLimit));
            foreach (var ramp in LoadingDockLayout.Ramps)
            {
                Assert.That(ramp.AngleDegrees, Is.LessThanOrEqualTo(LoadingDockLayout.MaxRampAngle), ramp.Name);

                // 높은 쪽 끝 바로 바깥은 위층, 낮은 쪽 끝 바로 바깥은 아래층이다.
                var area = ramp.Area;
                var (highX, highY, lowX, lowY) = ramp.DescendsAlongX
                    ? (area.MinX - EdgeInset, area.CenterY, area.MaxX + EdgeInset, area.CenterY)
                    : (area.CenterX, area.MinY - EdgeInset, area.CenterX, area.MaxY + EdgeInset);
                Assert.That(LoadingDockLayout.FloorAt(highX, highY), Is.EqualTo(ramp.High), ramp.Name);
                Assert.That(LoadingDockLayout.FloorAt(lowX, lowY), Is.EqualTo(ramp.Low), ramp.Name);
            }
        }

        [Test]
        public void CenterStairs_KeepsPlannedWidthAndTopEdge()
        {
            var center = LoadingDockLayout.Ramps[0];

            Assert.That(center.Width, Is.EqualTo(9.7f).Within(Tolerance));
            Assert.That(center.Area.MinX, Is.EqualTo(21f));
            Assert.That(center.High, Is.EqualTo(LoadingDockLayout.Floor2));
            Assert.That(center.Low, Is.EqualTo(LoadingDockLayout.Floor1));
        }

        [Test]
        public void ToUnity_FlipsPlanYIntoZ()
        {
            var point = LoadingDockLayout.ToUnity(10f, 5f, 3.1f);

            Assert.That(point.x, Is.EqualTo(10f));
            Assert.That(point.y, Is.EqualTo(3.1f));
            Assert.That(point.z, Is.EqualTo(30f));
        }

        /// <summary>바닥에 놓여 길을 막는 것: 물체와 난간.</summary>
        private static IEnumerable<(string Name, MapRect Area)> Obstacles()
        {
            foreach (var prop in LoadingDockLayout.Props)
            {
                yield return (prop.Name, prop.Area);
            }

            foreach (var railing in LoadingDockLayout.Railings)
            {
                yield return (railing.Name, railing.Area);
            }

            yield return ("Tree", LoadingDockLayout.TreeFoliage);
        }

        // 배불뚝이가 못 지나가는데 NavMesh는 여는 틈의 범위(m). 경계값은 소수 오차를 위해 조금 안쪽만 본다.
        private const float NarrowGapMin = 0.8f;
        private const float NarrowGapMax = 1.8f;
        private const float GapTolerance = 0.01f;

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

            public float Radius => Area.SizeX * 0.5f;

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

        /// <summary>바닥에 서서 길을 막는 물체: 상자, 얼음 기둥, 갠트리 기둥, 트리 줄기(컨베이어 판은 올라설 수 있어 뺀다).</summary>
        private static IEnumerable<(string Name, float Floor, Shape Shape)> Blockers()
        {
            foreach (var prop in LoadingDockLayout.Props)
            {
                if (prop.Kind == PropKind.Conveyor)
                {
                    continue;
                }

                var shape = prop.Kind == PropKind.IcePillar ? Shape.Circle(prop.Area) : Shape.Of(prop.Area);
                yield return (prop.Name, LoadingDockLayout.FloorAt(prop.Area.CenterX, prop.Area.CenterY), shape);
            }

            var tree = LoadingDockLayout.TreeFoliage;
            var trunk = MapRect.Around(tree.CenterX, tree.CenterY, LoadingDockLayout.TreeTrunkDiameter);
            yield return ("Tree Trunk", LoadingDockLayout.FloorAt(tree.CenterX, tree.CenterY), Shape.Circle(trunk));
        }

        /// <summary>
        /// 그 층에서 벽 노릇을 하는 것: 바깥 벽(입구 구멍은 무시), 그 층에 선 난간과 거점, 1F에서는 더 높은 층 덩어리의 옆면.
        /// 계단은 옆으로도 오를 수 있는 곳이 있어 넣지 않는다.
        /// </summary>
        private static IEnumerable<(string Name, MapRect Area)> WallsAround(float floor)
        {
            const float t = LoadingDockLayout.WallThickness;
            const float width = LoadingDockLayout.Width;
            const float depth = LoadingDockLayout.Depth;
            yield return ("Wall North", new MapRect(-t, -t, width + t, 0f));
            yield return ("Wall South", new MapRect(-t, depth, width + t, depth + t));
            yield return ("Wall West", new MapRect(-t, -t, 0f, depth + t));
            yield return ("Wall East", new MapRect(width, -t, width + t, depth + t));
            foreach (var railing in LoadingDockLayout.Railings)
            {
                if (railing.Bottom == floor)
                {
                    yield return (railing.Name, railing.Area);
                }
            }

            if (floor == LoadingDockLayout.Floor2)
            {
                yield return ("Gate", LoadingDockLayout.Gate);
            }

            foreach (var block in LoadingDockLayout.Floors)
            {
                if (block.Top > floor)
                {
                    yield return (block.Name, block.Area);
                }
            }
        }

        private static void AssertGapIsClear(string nameA, Shape a, string nameB, Shape b)
        {
            var gap = Shape.Gap(a, b);
            Assert.That(gap <= NarrowGapMin + GapTolerance || gap >= NarrowGapMax - GapTolerance, Is.True,
                $"{nameA} {a.Area}와 {nameB} {b.Area}의 틈 {gap:0.00}m: NavMesh는 열리고 배불뚝이는 못 지나간다.");
        }

        private static void AssertOnSingleFloor(string name, MapRect area, float expected)
        {
            var xs = new[] { area.MinX + EdgeInset, area.CenterX, area.MaxX - EdgeInset };
            var ys = new[] { area.MinY + EdgeInset, area.CenterY, area.MaxY - EdgeInset };
            foreach (var x in xs)
            {
                foreach (var y in ys)
                {
                    var floor = LoadingDockLayout.FloorAt(x, y, out var onRamp);
                    Assert.That(onRamp, Is.False, $"{name} {area}이 계단 위에 있다. ({x}, {y})");
                    Assert.That(floor, Is.EqualTo(expected), $"{name} {area}이 층 경계에 걸친다. ({x}, {y})");
                }
            }
        }
    }
}
