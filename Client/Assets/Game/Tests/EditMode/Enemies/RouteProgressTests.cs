using NUnit.Framework;
using UnityEngine;

namespace Game.Enemies.Tests
{
    /// <summary>진입 경로(#362)의 점을 언제 지난 것으로 보고 다음으로 넘어가는지.</summary>
    public class RouteProgressTests
    {
        private static readonly Vector3 First = new Vector3(10f, 0f, 0f);
        private static readonly Vector3 Second = new Vector3(20f, 3f, 0f);
        private static readonly Vector3 Third = new Vector3(30f, 3f, 0f);
        private static readonly Vector3 Gate = new Vector3(40f, 3f, 0f);

        private RouteProgress route;

        [SetUp]
        public void SetUp()
        {
            route = new RouteProgress();
            route.Begin(new[] { First, Second, Third });
        }

        [Test]
        public void WithoutPoints_GoesToTheGate()
        {
            route.Begin(null);
            Assert.That(route.Advance(Vector3.zero, Gate), Is.EqualTo(Gate));
            route.Begin(new Vector3[0]);
            Assert.That(route.Advance(Vector3.zero, Gate), Is.EqualTo(Gate));
        }

        [Test]
        public void PassesThePointsInOrder_ThenTheGate()
        {
            Assert.That(route.Advance(Vector3.zero, Gate), Is.EqualTo(First));
            Assert.That(route.Advance(First + Vector3.left * 1.6f, Gate), Is.EqualTo(First), "아직 멀다");
            Assert.That(route.Advance(First + Vector3.left * 1.4f, Gate), Is.EqualTo(Second));
            Assert.That(route.Advance(Second, Gate), Is.EqualTo(Third));
            Assert.That(route.Advance(Third, Gate), Is.EqualTo(Gate));
            Assert.That(route.Remaining, Is.Zero);
        }

        [Test]
        public void PushedBackAfterPassing_DoesNotReturnToThePassedPoint()
        {
            route.Advance(First, Gate);
            Assert.That(route.Advance(Vector3.zero, Gate), Is.EqualTo(Second));
        }

        [Test]
        public void PushedAside_KeepsTheRemainingPoint()
        {
            Assert.That(route.Advance(new Vector3(8f, 0f, 12f), Gate), Is.EqualTo(First));
        }

        [Test]
        public void PushedToThePointAfterNext_SkipsTheOneInBetween()
        {
            Assert.That(route.Advance(Second, Gate), Is.EqualTo(Third));
        }

        [Test]
        public void PointOnAnotherFloor_IsNotPassedFromBelow()
        {
            route.Advance(First, Gate);
            Assert.That(route.Advance(new Vector3(Second.x, 0f, Second.z), Gate), Is.EqualTo(Second));
        }

        [Test]
        public void UnreachablePoint_IsSkippedAfterAWhile()
        {
            route.Advance(Vector3.zero, Gate);
            route.Report(true, 0.6f);
            route.Report(false, 0.1f);
            route.Report(true, 0.6f);
            Assert.That(route.Advance(Vector3.zero, Gate), Is.EqualTo(First), "잠깐씩 끊긴 것은 세지 않는다");

            route.Report(true, 0.5f);
            Assert.That(route.Advance(Vector3.zero, Gate), Is.EqualTo(Second));
        }

        [Test]
        public void Begin_StartsOver()
        {
            route.Advance(First, Gate);
            route.Begin(new[] { First });
            Assert.That(route.Advance(Vector3.zero, Gate), Is.EqualTo(First));
        }
    }
}
