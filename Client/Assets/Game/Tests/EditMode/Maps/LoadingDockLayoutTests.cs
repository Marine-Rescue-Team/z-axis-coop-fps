using System.Collections.Generic;
using System.Linq;
using Game.Maps.Editor;
using NUnit.Framework;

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
