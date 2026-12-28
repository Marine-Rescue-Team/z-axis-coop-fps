using System.Linq;
using Game.Maps.Editor;
using NUnit.Framework;

namespace Game.Maps.Tests
{
    /// <summary>
    /// 하역장 배치 데이터 파일(#54, #204): 평면도 치수와 비어 있어야 할 곳, 겹침, 층 경계, 계단 경사.
    /// 규칙 검사는 MapLayoutValidator가 하고(빌더도 빌드 전에 같은 검사를 돌린다), 여기서는 파일이 규칙과 기획 치수를 지키는지 본다.
    /// </summary>
    public class LoadingDockLayoutTests
    {
        private const float Tolerance = 1e-3f;

        // 걸을 수 있는 경사의 한계. 엠버·적의 CharacterController slopeLimit와 NavMesh 에이전트 최대 경사.
        private const float MovementSlopeLimit = 45f;

        private const string CenterStairs = "Center Stairs 2F-1F";

        private MapLayout layout;

        [OneTimeSetUp]
        public void LoadLayout()
        {
            layout = LoadingDockLayoutFile.Load();
        }

        [Test]
        public void WholeFile_PassesEveryRule()
        {
            Assert.That(MapLayoutValidator.Validate(LoadingDockLayoutFile.LoadData()), Is.Empty);
        }

        [Test]
        public void AllRects_AreInsideMap()
        {
            Assert.That(MapLayoutValidator.CheckInsideMap(layout), Is.Empty);
        }

        [Test]
        public void Entrances_AreThreeOnRightWall_WithPlannedWidth()
        {
            Assert.That(MapLayoutValidator.CheckEntrances(layout), Is.Empty);
            Assert.That(layout.Entrances.Select(entrance => entrance.Number), Is.EqualTo(new[] { 1, 2, 3 }));
            foreach (var entrance in layout.Entrances)
            {
                Assert.That(entrance.Area.MaxX, Is.EqualTo(layout.Width), $"입구 {entrance.Number}");
                Assert.That(entrance.MaxY - entrance.MinY, Is.EqualTo(5.6f).Within(Tolerance), $"입구 {entrance.Number}");
            }

            // 입구 1은 2F, 입구 2와 3은 1F 길이다.
            Assert.That(layout.Entrances[0].Floor, Is.EqualTo(layout.Floor2));
            Assert.That(layout.Entrances[1].Floor, Is.EqualTo(layout.Floor1));
            Assert.That(layout.Entrances[2].Floor, Is.EqualTo(layout.Floor1));
        }

        [Test]
        public void Gate_IsOnLeftWallOf2F_WithPlannedLength()
        {
            var gate = layout.Gate;

            Assert.That(gate.MinX, Is.EqualTo(0f));
            Assert.That(gate.SizeY, Is.EqualTo(10.5f).Within(Tolerance));
            Assert.That(layout.FloorAt(gate.CenterX, gate.CenterY), Is.EqualTo(layout.Floor2));
        }

        [Test]
        public void RespawnZone_IsOn2F_AndKeptClear()
        {
            var zone = layout.RespawnZone;

            Assert.That(layout.FloorAt(zone.CenterX, zone.CenterY), Is.EqualTo(layout.Floor2));
            Assert.That(MapLayoutValidator.CheckGateAndRespawnZone(layout), Is.Empty);
        }

        [Test]
        public void Props_DoNotOverlapEachOtherOrRailingsOrStairs()
        {
            Assert.That(MapLayoutValidator.CheckPropOverlaps(layout), Is.Empty);
        }

        [Test]
        public void RailingsAndGuards_StayOutsideStairs()
        {
            Assert.That(MapLayoutValidator.CheckRailingsOutsideRamps(layout), Is.Empty);
        }

        [Test]
        public void Railings_AreTallerThanEmberJump()
        {
            // 엠버 점프 높이: jumpSpeed² / (2 × gravity) = 7² / 40 ≈ 1.23m(Data/Heroes/Ember.asset).
            Assert.That(MapLayoutValidator.EmberJumpHeight, Is.EqualTo(1.225f).Within(Tolerance));
            Assert.That(MapLayoutValidator.CheckRailingHeights(layout), Is.Empty);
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
            Assert.That(MapLayoutValidator.CheckBlockerGaps(layout), Is.Empty);
        }

        [Test]
        public void EntranceSpawnCircle_ClearsConveyorsAndEntranceWalls()
        {
            Assert.That(MapLayoutValidator.CheckEntranceSpawnCircle(layout), Is.Empty);
        }

        [Test]
        public void IcicleMarks_HangUnderGantryBeams()
        {
            Assert.That(MapLayoutValidator.CheckIcicleMarks(layout), Is.Empty);
        }

        [Test]
        public void Props_DoNotStraddleFloorEdges()
        {
            Assert.That(MapLayoutValidator.CheckPropsOnSingleFloor(layout), Is.Empty);
        }

        [Test]
        public void IcePillars_HaveSquareFootprint()
        {
            Assert.That(MapLayoutValidator.CheckIcePillarsAreRound(layout), Is.Empty);
        }

        [Test]
        public void PlannedCounts_FourteenCratesAndFourIcePillars()
        {
            var kinds = layout.Props.GroupBy(prop => prop.Kind).ToDictionary(group => group.Key, group => group.Count());

            Assert.That(kinds[PropKind.WoodenCrate], Is.EqualTo(7));
            Assert.That(kinds[PropKind.GiftCrate], Is.EqualTo(7));
            Assert.That(kinds[PropKind.IcePillar], Is.EqualTo(4));
            Assert.That(kinds[PropKind.Conveyor], Is.EqualTo(2));
        }

        [Test]
        public void Ramps_AreWalkable_AndConnectTheirFloors()
        {
            Assert.That(MapLayoutValidator.MaxRampAngle, Is.LessThan(MovementSlopeLimit));
            Assert.That(MapLayoutValidator.CheckRamps(layout), Is.Empty);
        }

        [Test]
        public void CenterStairs_KeepsPlannedWidthAndTopEdge()
        {
            var center = FindRamp(CenterStairs);

            Assert.That(center.Width, Is.EqualTo(9.7f).Within(Tolerance));
            Assert.That(center.Area.MinX, Is.EqualTo(21f));
            Assert.That(center.High, Is.EqualTo(layout.Floor2));
            Assert.That(center.Low, Is.EqualTo(layout.Floor1));
        }

        [Test]
        public void CenterStairsGuard_ReachesRailingHeightAboveStairsWhere2FEnds()
        {
            // 가운데 계단의 1F 쪽 옆벽: 2F 덩어리가 끝나는 x 28.5에서의 계단 면 높이(1.8m) + 난간 높이.
            var guard = layout.Railings.Single(railing => railing.Name == "Center Stairs Guard");
            var expected = FindRamp(CenterStairs).HeightAt(28.5f, 21.8f) + layout.RailingHeight;

            Assert.That(guard.Top, Is.EqualTo(expected).Within(Tolerance));
        }

        [Test]
        public void ToUnity_FlipsPlanYIntoZ()
        {
            var point = layout.ToUnity(10f, 5f, 3.1f);

            Assert.That(point.x, Is.EqualTo(10f));
            Assert.That(point.y, Is.EqualTo(3.1f));
            Assert.That(point.z, Is.EqualTo(30f));
        }

        private Ramp FindRamp(string name)
        {
            return layout.Ramps.Single(ramp => ramp.Name == name);
        }
    }
}
