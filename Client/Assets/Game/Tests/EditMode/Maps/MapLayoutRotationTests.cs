using System;
using System.Collections.Generic;
using System.Linq;
using Game.Maps.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Game.Maps.Tests
{
    /// <summary>
    /// 물체 회전(#205, 파일 버전 2): 발자국(MapFootprint)이 Unity의 Y축 회전과 같은 방향으로 돌고,
    /// 검사 규칙마다 돌린 발자국으로 판단한다. 규칙마다 "돌리지 않으면 괜찮고 돌리면 문제"인 사례로,
    /// 검사가 회전을 무시하면(늘 Area로 보면) 실패하게 한다.
    /// 시험 물체는 하역장 1F의 빈 곳(x 36~42, y 18~24 근처)에 더한다.
    /// </summary>
    public class MapLayoutRotationTests
    {
        private const float Tolerance = 1e-4f;
        private const string Test = "Test Crate";
        private const string Other = "Other Crate";

        [Test]
        public void Footprint_TurnsLikeUnityYRotation()
        {
            var footprint = new MapFootprint(new MapRect(10f, 20f, 14f, 22f), 30f);
            var rotation = Quaternion.Euler(0f, 30f, 0f);
            foreach (var (a, b) in new[] { (2f, 1f), (-2f, 1f), (2f, -1f), (0.5f, 0f) })
            {
                // 평면도 로컬 (a, b)는 Unity 로컬 (a, 0, −b)다(평면도 y = Unity −Z).
                var unity = rotation * new Vector3(a, 0f, -b);
                var plan = footprint.ToPlan(a, b);

                Assert.That(plan.x - footprint.CenterX, Is.EqualTo(unity.x).Within(Tolerance), $"({a}, {b}) x");
                Assert.That(plan.y - footprint.CenterY, Is.EqualTo(-unity.z).Within(Tolerance), $"({a}, {b}) y");
            }
        }

        [Test]
        public void Footprint_WithoutTurn_IsExactlyTheArea_AndQuarterTurnSwapsSizes()
        {
            var area = new MapRect(20.3f, 3.7f, 23f, 6.3f);
            foreach (var rotation in new[] { 0f, 180f, 360f, -180f })
            {
                var footprint = new MapFootprint(area, rotation);
                Assert.That(footprint.IsAxisAligned, Is.True, $"{rotation}");
                Assert.That(footprint.Bounds, Is.EqualTo(area), $"{rotation}");
            }

            var quarter = new MapFootprint(area, 90f).Bounds;
            Assert.That(quarter.SizeX, Is.EqualTo(area.SizeY).Within(Tolerance));
            Assert.That(quarter.SizeY, Is.EqualTo(area.SizeX).Within(Tolerance));
            Assert.That(quarter.CenterX, Is.EqualTo(area.CenterX).Within(Tolerance));
            Assert.That(quarter.CenterY, Is.EqualTo(area.CenterY).Within(Tolerance));
        }

        [Test]
        public void Footprint_Contains_UsesTheTurnedSquare()
        {
            // 2 × 2를 45도 돌리면 가운데에서 꼭짓점까지 √2인 마름모다.
            var diamond = new MapFootprint(MapRect.Around(37f, 22f, 2f), 45f);

            Assert.That(diamond.Contains(37f, 22f), Is.True);
            Assert.That(diamond.Contains(38.4f, 22f), Is.True);
            // 돌리지 않은 사각형의 꼭짓점 근처: 감싸는 사각형 안이지만 마름모 밖이다.
            Assert.That(diamond.Contains(37.9f, 21.1f), Is.False);
            Assert.That(diamond.Bounds.Contains(37.9f, 21.1f), Is.True);
        }

        [Test]
        public void PropOverlaps_SeeTheTurnedCorner()
        {
            // 0.2m 떨어진 두 상자. 하나를 45도 돌리면 꼭짓점이 0.41m 나와 겹친다.
            Action<MapLayoutData> place = data =>
            {
                AddCrate(data, Test, 36f, 21f, 38f, 23f);
                AddCrate(data, Other, 38.2f, 21f, 40.2f, 23f);
            };

            Assert.That(Pair(MapLayoutValidator.CheckPropOverlaps(Changed(place)), Test, Other), Is.Empty);
            AssertReported(MapLayoutValidator.CheckPropOverlaps(Changed(place, Turn(Test, 45f))), Test, Other, "겹친다");
        }

        [Test]
        public void PropOverlaps_AreJudgedByTheTurnedShape_NotItsBounds()
        {
            // 45도 돌린 상자의 감싸는 사각형 모퉁이에 놓인 작은 상자: 감싸는 사각형끼리는 겹치지만 마름모와는 0.41m 떨어져 있다.
            var layout = Changed(data =>
            {
                AddCrate(data, Test, 36f, 21f, 38f, 23f);
                AddCrate(data, Other, 38f, 20.6f, 38.4f, 21f);
            }, Turn(Test, 45f));

            Assert.That(Prop(layout, Test).Footprint.Bounds.Overlaps(Prop(layout, Other).Area), Is.True);
            Assert.That(Pair(MapLayoutValidator.CheckPropOverlaps(layout), Test, Other), Is.Empty);
        }

        [Test]
        public void PropOverlaps_TurnedIntoRailing_IsReported()
        {
            // 2F, 난간 y12.1(y 11.9~12.1)에서 0.3m 떨어진 상자. 45도 돌리면 아래 꼭짓점이 y 12.01까지 내려온다.
            Action<MapLayoutData> place = data => AddCrate(data, Test, 40f, 9.6f, 42f, 11.6f);

            Assert.That(Named(MapLayoutValidator.CheckPropOverlaps(Changed(place)), Test), Is.Empty);
            AssertReported(MapLayoutValidator.CheckPropOverlaps(Changed(place, Turn(Test, 45f))), Test, "Railing y12.1", "겹친다");
        }

        [Test]
        public void RespawnZone_TurnedPropIntoIt_IsReported()
        {
            // 부활 구역(x ~5.7)에서 0.3m 떨어진 상자.
            Action<MapLayoutData> place = data => AddCrate(data, Test, 6f, 10f, 8f, 12f);

            Assert.That(Named(MapLayoutValidator.CheckGateAndRespawnZone(Changed(place)), Test), Is.Empty);
            AssertReported(MapLayoutValidator.CheckGateAndRespawnZone(Changed(place, Turn(Test, 45f))), Test, "부활 구역");
        }

        [Test]
        public void InsideMap_UsesTurnedCorners()
        {
            // 남쪽 벽(y 35)에 붙은 상자. 45도 돌리면 꼭짓점이 y 35.41로 나간다.
            Action<MapLayoutData> place = data => AddCrate(data, Test, 44f, 33f, 46f, 35f);

            Assert.That(Named(MapLayoutValidator.CheckInsideMap(Changed(place)), Test), Is.Empty);
            AssertReported(MapLayoutValidator.CheckInsideMap(Changed(place, Turn(Test, 45f))), Test, "밖");
        }

        [Test]
        public void SingleFloor_SeesTurnedCorners()
        {
            // 2F 끝(x 21, 가운데 계단 시작)에 붙은 상자. 45도 돌리면 꼭짓점이 계단 위(x 21.4)로 나간다.
            Action<MapLayoutData> place = data => AddCrate(data, Test, 19f, 17f, 21f, 19f);

            Assert.That(Named(MapLayoutValidator.CheckPropsOnSingleFloor(Changed(place)), Test), Is.Empty);
            AssertReported(MapLayoutValidator.CheckPropsOnSingleFloor(Changed(place, Turn(Test, 45f))), Test, "계단 위");
        }

        [Test]
        public void BlockerGap_TurnedPropNarrowsTheGap()
        {
            // 1.9m 떨어진 두 상자(배불뚝이가 지나간다). 하나를 45도 돌리면 틈이 1.49m로 좁아진다.
            Action<MapLayoutData> place = data =>
            {
                AddCrate(data, Test, 36f, 21f, 38f, 23f);
                AddCrate(data, Other, 39.9f, 21f, 41.9f, 23f);
            };

            Assert.That(Pair(MapLayoutValidator.CheckBlockerGaps(Changed(place)), Test, Other), Is.Empty);
            AssertReported(MapLayoutValidator.CheckBlockerGaps(Changed(place, Turn(Test, 45f))), Test, Other, "틈 1.49m");
        }

        /// <summary>
        /// 돌린 물체의 틈은 감싸는 사각형이 아니라 돌린 사각형으로 잰다. 감싸는 사각형으로 재면 0.12m(붙어 있음)라 통과하지만
        /// 실제 틈은 1.12m(NavMesh는 열리고 배불뚝이는 못 지나감)다.
        /// </summary>
        [Test]
        public void BlockerGap_IsMeasuredFromTheTurnedShape_NotItsBounds()
        {
            var layout = Changed(data =>
            {
                AddCrate(data, Test, 36f, 21f, 38f, 23f);
                AddCrate(data, Other, 38.5f, 18.5f, 40.5f, 20.5f);
            }, Turn(Test, 45f));

            AssertReported(MapLayoutValidator.CheckBlockerGaps(layout), Test, Other, "틈 1.12m");
        }

        [Test]
        public void BlockerGap_BetweenIcePillarAndTurnedProp_IsMeasuredFromTheTurnedShape()
        {
            // 얼음 기둥 4(가운데 (31.4, 27), 반지름 0.95)의 대각선 방향에 45도 돌린 상자. 마름모의 변까지 재면 틈 1.73m,
            // 감싸는 사각형으로 재면 0.73m다.
            var layout = Changed(data => AddCrate(data, Test, 33f, 23.4f, 35f, 25.4f), Turn(Test, 45f));

            AssertReported(MapLayoutValidator.CheckBlockerGaps(layout), Test, "Ice Pillar 4", "틈 1.73m");
        }

        [Test]
        public void EntranceSpawnCircle_UsesTheTurnedConveyorEnd()
        {
            // 컨베이어 끝을 x 56.5(적이 나오는 원의 끝 56.65 바로 앞)에 두고 30도 돌리면 꼭짓점이 x 57.04로 나간다.
            Action<MapLayoutData> shorten = data => Prop(data, "Conveyor A").area = new MapRectData(50f, 2.3f, 56.5f, 6.2f);

            Assert.That(MapLayoutValidator.CheckEntranceSpawnCircle(Changed(shorten)), Is.Empty);
            AssertReported(MapLayoutValidator.CheckEntranceSpawnCircle(Changed(shorten, Turn("Conveyor A", 30f))), "입구 1", "Conveyor A");
        }

        [Test]
        public void IcePillarsAndGantryPillars_CannotBeTurned_CratesAndConveyorsCan()
        {
            var layout = Changed(data =>
            {
                Prop(data, "Ice Pillar 1").rotation = 30f;
                Prop(data, "Gantry Pillar A North").rotation = 90f;
                Prop(data, "Ice Pillar 2").rotation = 360f;
                Prop(data, "Wooden Crate 2").rotation = 30f;
                Prop(data, "Gift Box 2").rotation = 15f;
                Prop(data, "Conveyor B").rotation = 2f;
            });

            var problems = MapLayoutValidator.CheckPropRotations(layout);

            AssertReported(problems, "Ice Pillar 1", "회전");
            AssertReported(problems, "Gantry Pillar A North", "회전");
            Assert.That(problems, Has.Count.EqualTo(2), string.Join("\n", problems));
            Assert.That(MapLayoutValidator.CanRotate(PropKind.WoodenCrate), Is.True);
            Assert.That(MapLayoutValidator.CanRotate(PropKind.IcePillar), Is.False);
        }

        [Test]
        public void NonFiniteRotation_IsAStructureProblem()
        {
            var data = LoadingDockLayoutFile.LoadData();
            Prop(data, "Wooden Crate 2").rotation = float.NaN;

            AssertReported(MapLayoutValidator.CheckStructure(data), "Wooden Crate 2", "rotation");
        }

        /// <summary>한 바퀴나 반 바퀴 돌린 것은 돌리지 않은 것과 발자국이 같아 검사 결과도 같다(지금 파일은 문제가 없다).</summary>
        [Test]
        public void WholeFile_WithFullAndHalfTurns_StillPassesEveryRule()
        {
            var data = LoadingDockLayoutFile.LoadData();
            foreach (var prop in data.props)
            {
                var kind = (PropKind)Enum.Parse(typeof(PropKind), prop.kind);
                prop.rotation = MapLayoutValidator.CanRotate(kind) ? 180f : 360f;
            }

            Assert.That(MapLayoutValidator.Validate(data), Is.Empty);
        }

        // ---- 길쭉한 4 × 1을 +30도 돌린 것: 방향이나 축이 뒤집히면(−30도) 결과가 달라지는 사례 ----

        [Test]
        public void LongProp_Contains_IsTrueOnlyForPlus30()
        {
            var plus = new MapFootprint(new MapRect(-2f, -0.5f, 2f, 0.5f), 30f);
            var minus = new MapFootprint(new MapRect(-2f, -0.5f, 2f, 0.5f), -30f);

            // 로컬 (1.8, 0)은 +30도에서 평면도 (1.8 cos30, 1.8 sin30) = (1.559, 0.9)다(평면도 y는 아래로).
            Assert.That(plus.Contains(1.559f, 0.9f), Is.True);
            Assert.That(minus.Contains(1.559f, 0.9f), Is.False);
            Assert.That(plus.Contains(1.559f, -0.9f), Is.False);
            Assert.That(minus.Contains(1.559f, -0.9f), Is.True);
        }

        [Test]
        public void LongProp_Overlaps_IsTrueOnlyForPlus30()
        {
            var small = new MapFootprint(MapRect.Around(1.559f, 0.9f, 0.4f), 0f);

            Assert.That(new MapFootprint(new MapRect(-2f, -0.5f, 2f, 0.5f), 30f).Overlaps(small), Is.True);
            Assert.That(new MapFootprint(new MapRect(-2f, -0.5f, 2f, 0.5f), -30f).Overlaps(small), Is.False);
        }

        [Test]
        public void LongProp_Gap_IsMeasuredOnlyForPlus30()
        {
            // 4 × 1 상자(가운데 (38, 21))의 로컬 +x 끝에서 1m쯤 떨어진 1 × 1 상자. +30도면 틈 1.02m(문제), −30도면 2m 넘게 떨어진다.
            Action<MapLayoutData> place = data =>
            {
                AddCrate(data, Test, 36f, 20.5f, 40f, 21.5f);
                AddCrate(data, Other, 40.704f, 22.35f, 41.704f, 23.35f);
            };

            AssertReported(MapLayoutValidator.CheckBlockerGaps(Changed(place, Turn(Test, 30f))), Test, Other, "틈 1.02m");
            Assert.That(Pair(MapLayoutValidator.CheckBlockerGaps(Changed(place, Turn(Test, -30f))), Test, Other), Is.Empty);
        }

        [Test]
        public void LongProp_SingleFloor_IsReportedOnlyForPlus30()
        {
            // 가운데 계단(x 21~31.5, y 12.1~21.8)의 오른쪽 아래 모서리 옆 1F. +30도면 왼쪽 끝이 위(−y)로 올라가 계단에 걸치고,
            // −30도면 아래로 내려가 1F에 남는다(왼쪽 끝 x 범위는 두 각도에서 같다).
            Action<MapLayoutData> place = data => AddCrate(data, Test, 31.2f, 21.5f, 35.2f, 22.5f);

            AssertReported(MapLayoutValidator.CheckPropsOnSingleFloor(Changed(place, Turn(Test, 30f))), Test, "계단 위");
            Assert.That(Named(MapLayoutValidator.CheckPropsOnSingleFloor(Changed(place, Turn(Test, -30f))), Test), Is.Empty);
        }

        // ---- 정확한 한 층 검사 ----

        [Test]
        public void SingleFloor_FloorCornerCuttingIntoATurnedEdge_IsReported()
        {
            // 2F 계단 턱(x 21~28.5, y 21.8~25)의 모서리 (28.5, 25)가 45도 돌린 4 × 4 상자의 왼쪽 위 변 중간(꼭짓점과 변 가운데 사이)으로 0.21m 파고든다.
            // 꼭짓점·변 가운데·가운데 아홉 점은 모두 1F라 표본으로는 놓친다.
            Action<MapLayoutData> cut = data => AddCrate(data, Test, 27.05f, 24.98f, 31.05f, 28.98f);
            Action<MapLayoutData> clear = data => AddCrate(data, Test, 27.35f, 25.28f, 31.35f, 29.28f);

            AssertReported(MapLayoutValidator.CheckPropsOnSingleFloor(Changed(cut, Turn(Test, 45f))), Test, "층 경계", "2F Stair Ledge");
            Assert.That(Named(MapLayoutValidator.CheckPropsOnSingleFloor(Changed(clear, Turn(Test, 45f))), Test), Is.Empty);
        }

        [Test]
        public void SingleFloor_LongPropStraddlingAFloorAtItsQuarterPoint_IsReported()
        {
            // 8 × 1 상자(x 34~42)의 1/4 지점(x 36)에만 1.5F 높이 덩어리가 걸친다. 양 끝·가운데(x 34, 38, 42) 표본은 모두 1F다.
            Action<MapLayoutData> place = data =>
            {
                AddCrate(data, Test, 34f, 20.5f, 42f, 21.5f);
                data.floors = data.floors.Append(new MapFloorData
                {
                    name = "Test Step", area = new MapRectData(35.5f, 20f, 36.5f, 21f), top = data.floor15,
                }).ToArray();
            };

            AssertReported(MapLayoutValidator.CheckPropsOnSingleFloor(Changed(place)), Test, "층 경계", "Test Step");
        }

        [Test]
        public void SingleFloor_OverhangingACliff_IsReported_ButTouchingIsNot()
        {
            // 2F 윗띠(y 0~12.1)의 아래 끝에 붙은 상자는 괜찮고, 0.05m 내밀면 낭떠러지다.
            Action<MapLayoutData> touch = data => AddCrate(data, Test, 40f, 10.1f, 42f, 12.1f);
            Action<MapLayoutData> over = data => AddCrate(data, Test, 40f, 10.15f, 42f, 12.15f);

            Assert.That(Named(MapLayoutValidator.CheckPropsOnSingleFloor(Changed(touch)), Test), Is.Empty);
            AssertReported(MapLayoutValidator.CheckPropsOnSingleFloor(Changed(over)), Test, "층 경계", "낭떠러지");
        }

        // ---- 발자국 기하 ----

        [Test]
        public void Corners_FollowToPlanOrder_AtEveryQuarterTurn()
        {
            var area = new MapRect(20.3f, 3.7f, 23f, 6.3f);
            foreach (var rotation in new[] { 0f, 90f, 180f, 270f, 30f })
            {
                var footprint = new MapFootprint(area, rotation);
                var corners = footprint.Corners();
                var signs = new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) };
                for (var i = 0; i < 4; i++)
                {
                    var expected = footprint.ToPlan(signs[i].Item1 * footprint.HalfX, signs[i].Item2 * footprint.HalfY);
                    Assert.That(corners[i].x, Is.EqualTo(expected.x).Within(Tolerance), $"{rotation}도 {i} x");
                    Assert.That(corners[i].y, Is.EqualTo(expected.y).Within(Tolerance), $"{rotation}도 {i} y");
                    Assert.That(footprint.Contains(corners[i].x, corners[i].y), Is.True, $"{rotation}도 {i} 안");
                }
            }

            // 180도의 첫 꼭짓점은 로컬 (−, −)이라 Area의 (max, max)다.
            Assert.That(new MapFootprint(area, 180f).Corners()[0], Is.EqualTo(new Vector2(area.MaxX, area.MaxY)));
        }

        [Test]
        public void QuarterTurns_AreExactRects_SoAPropAgainstAWallStaysInside()
        {
            // 2.7 × 2.6 상자를 90도 돌리면 가운데 (21.65, 5)에 가로 2.6, 세로 2.7인 사각형이다(소수 오차 없이).
            var turned = new MapFootprint(new MapRect(20.3f, 3.7f, 23f, 6.3f), 90f);
            Assert.That(turned.IsAxisAligned, Is.True);
            Assert.That(turned.Bounds, Is.EqualTo(new MapRect(20.35f, 3.65f, 22.95f, 6.35f)));

            // 남쪽 벽(y 35)에 붙도록 돌린 2 × 1 상자: 꼭짓점이 35를 넘지 않는다.
            foreach (var rotation in new[] { 90f, 270f })
            {
                Action<MapLayoutData> place = data => AddCrate(data, Test, 44f, 33.5f, 46f, 34.5f);
                var layout = Changed(place, Turn(Test, rotation));
                Assert.That(Prop(layout, Test).Footprint.Bounds.MaxY, Is.EqualTo(35f), $"{rotation}");
                Assert.That(Named(MapLayoutValidator.CheckInsideMap(layout), Test), Is.Empty, $"{rotation}");
            }
        }

        [Test]
        public void Overlaps_UsesPenetrationDepth_SoAThinPropInsideAnotherOverlaps()
        {
            var big = new MapFootprint(new MapRect(9f, 9f, 12f, 12f), 0f);
            var thinTurned = new MapFootprint(new MapRect(10f, 10f, 10.0005f, 11f), 30f);
            var thinStraight = new MapFootprint(new MapRect(10f, 10f, 10.0005f, 11f), 0f);

            Assert.That(thinTurned.Overlaps(big), Is.True);
            Assert.That(big.Overlaps(thinTurned), Is.True);
            Assert.That(thinStraight.Overlaps(big), Is.True);
            Assert.That(big.Area.Overlaps(thinStraight.Area), Is.True);

            // 맞닿은 것은 여전히 겹치지 않는다: 30도 돌린 2 × 1 둘을 로컬 y로 1m(세로 크기) 떨어뜨려 긴 변을 맞댄다.
            var lower = new MapFootprint(new MapRect(0f, 0f, 2f, 1f), 30f);
            var step = lower.ToPlan(0f, 1f) - new Vector2(lower.CenterX, lower.CenterY);
            var upper = new MapFootprint(new MapRect(step.x, step.y, 2f + step.x, 1f + step.y), 30f);
            Assert.That(lower.Overlaps(upper), Is.False);
            Assert.That(new MapFootprint(new MapRect(5f, 5f, 6f, 6f), 30f).Overlaps(big), Is.False);
        }

        [Test]
        public void DegenerateFootprints_DoNotThrowOrGiveNaN()
        {
            // 1.6e7 근처 float 간격은 2m다. 폭 2e-4m를 90도 돌리면 세로 두 변이 같은 float가 된다.
            var collapsed = new MapFootprint(new MapRect(0f, 16000000f, 2e-4f, 16000004f), 90f);
            MapRect bounds = default;
            Assert.DoesNotThrow(() => bounds = collapsed.Bounds);
            Assert.That(bounds.MaxY, Is.GreaterThan(bounds.MinY));

            var tiny = new MapFootprint(new MapRect(16000000f, 16000000f, 16000002f, 16000002f), 45f);
            Assert.DoesNotThrow(() => bounds = tiny.Bounds);
            Assert.That(float.IsNaN(tiny.DistanceTo(0f, 0f)), Is.False);
            Assert.That(float.IsNaN(collapsed.DistanceTo(0f, 0f)), Is.False);
        }

        [Test]
        public void StructureCheck_RefusesTooThinPropsFarCoordinatesAndHugeRotations()
        {
            foreach (var (change, part) in new (Action<MapPropData>, string)[]
                     {
                         (prop => prop.area.maxX = prop.area.minX + 0.01f, "크기"),
                         (prop => prop.height = 0.01f, "height"),
                         (prop => prop.area = new MapRectData(1e5f, 1f, 1e5f + 1f, 2f), "너무 멀다"),
                         (prop => prop.rotation = 36001f, "rotation"),
                         (prop => prop.rotation = float.PositiveInfinity, "rotation"),
                     })
            {
                var data = LoadingDockLayoutFile.LoadData();
                change(Prop(data, "Wooden Crate 2"));
                AssertReported(MapLayoutValidator.CheckStructure(data), "Wooden Crate 2", part);
            }

            var limit = LoadingDockLayoutFile.LoadData();
            Prop(limit, "Wooden Crate 2").rotation = -36000f;
            Assert.That(MapLayoutValidator.CheckStructure(limit), Is.Empty);
        }

        [Test]
        public void Rotation_IsNormalizedWhereTheFileIsRead_SoValidatorAndBuilderAgree()
        {
            var data = LoadingDockLayoutFile.LoadData();
            Prop(data, "Wooden Crate 2").rotation = -1e-8f;
            Prop(data, "Wooden Crate 3").rotation = 725f;
            Prop(data, "Ice Pillar 1").rotation = -360f;

            var parsed = MapLayoutJson.Parse(MapLayoutJson.ToJson(data));
            Assert.That(Prop(parsed, "Wooden Crate 2").rotation, Is.EqualTo(0f));
            Assert.That(Prop(parsed, "Wooden Crate 3").rotation, Is.EqualTo(5f));
            Assert.That(Prop(parsed, "Ice Pillar 1").rotation, Is.EqualTo(0f));

            // 데이터를 바로 MapLayout으로 만들어도 같은 값이다(빌더는 MapLayout의 Rotation을 쓴다).
            var layout = new MapLayout(data);
            Assert.That(Prop(layout, "Wooden Crate 2").Rotation, Is.EqualTo(0f));
            Assert.That(Prop(layout, "Wooden Crate 3").Rotation, Is.EqualTo(5f));
            Assert.That(MapLayoutValidator.CheckPropRotations(layout), Is.Empty);
        }

        // ---- 컨베이어와 적이 나오는 원 ----

        [Test]
        public void EntranceSpawnCircle_FarFromEveryEntrance_IsNotReported()
        {
            // 입구 2(y 14.7~20.3)와 3(y 27.3~32.9) 사이 벽 앞의 1 × 1 컨베이어. 가장 오른쪽 x(58.5)는 원의 x 범위 안이지만 어느 원에도 닿지 않는다.
            Action<MapLayoutData> place = data => AddProp(data, "Test Conveyor", PropKind.Conveyor, 57.5f, 22.5f, 58.5f, 23.5f);

            Assert.That(MapLayoutValidator.CheckEntranceSpawnCircle(Changed(place)), Is.Empty);
        }

        [Test]
        public void EntranceSpawnCircle_ConveyorInFrontOfAnEntrance_IsReportedByName()
        {
            Action<MapLayoutData> place = data => AddProp(data, "Test Conveyor", PropKind.Conveyor, 57f, 17f, 58f, 18f);

            AssertReported(MapLayoutValidator.CheckEntranceSpawnCircle(Changed(place)), "입구 2", "Test Conveyor", "닿는다");
        }

        private static void AddProp(MapLayoutData data, string name, PropKind kind, float minX, float minY, float maxX, float maxY)
        {
            var prop = new MapPropData
            {
                name = name, kind = kind.ToString(), area = new MapRectData(minX, minY, maxX, maxY), height = 0.15f,
            };
            data.props = data.props.Append(prop).ToArray();
        }

        private static void AddCrate(MapLayoutData data, string name, float minX, float minY, float maxX, float maxY)
        {
            var crate = new MapPropData
            {
                name = name, kind = nameof(PropKind.WoodenCrate), area = new MapRectData(minX, minY, maxX, maxY),
                height = 2f,
            };
            data.props = data.props.Append(crate).ToArray();
        }

        private static Action<MapLayoutData> Turn(string name, float rotation) => data => Prop(data, name).rotation = rotation;

        private static MapLayout Changed(params Action<MapLayoutData>[] changes)
        {
            var data = LoadingDockLayoutFile.LoadData();
            foreach (var change in changes)
            {
                change(data);
            }

            return new MapLayout(data);
        }

        private static MapPropData Prop(MapLayoutData data, string name) => data.props.Single(prop => prop.name == name);

        private static Prop Prop(MapLayout layout, string name) => layout.Props.Single(prop => prop.Name == name);

        private static IEnumerable<string> Named(List<string> problems, string name) =>
            problems.Where(problem => problem.Contains(name));

        private static IEnumerable<string> Pair(List<string> problems, string a, string b) =>
            problems.Where(problem => problem.Contains(a) && problem.Contains(b));

        private static void AssertReported(List<string> problems, params string[] parts)
        {
            Assert.That(problems.Any(problem => parts.All(problem.Contains)), Is.True,
                $"[{string.Join(", ", parts)}]를 담은 문제가 없다. 받은 문제:\n{string.Join("\n", problems)}");
        }
    }
}
