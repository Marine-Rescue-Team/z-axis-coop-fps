using System;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Game.Lobby.Tests
{
    /// <summary>요청이 어떻게 끝나든 RoomFinder가 요청 중 상태(Busy)에 남지 않는지 본다. 네트워크는 쓰지 않는다.</summary>
    public sealed class RoomFinderTests
    {
        private GameObject host;
        private RoomFinder finder;

        [SetUp]
        public void SetUp()
        {
            host = new GameObject("RoomFinderTests");
            finder = host.AddComponent<RoomFinder>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(host);
        }

        [TestCase("")]
        [TestCase("127.0.0.1:5270")]
        [TestCase("ftp://127.0.0.1")]
        public void InvalidServerUrl_FailsWithoutStayingBusy(string url)
        {
            finder.SetServerUrl(url);

            finder.CreateRoom();

            Assert.That(finder.Current, Is.EqualTo(RoomFinder.Status.Failed));
            Assert.That(finder.Error, Is.EqualTo(LobbyClientErrors.InvalidAddress));
            Assert.That(finder.ErrorText, Is.Not.Empty.And.Not.StartWith("알 수 없는"));
        }

        [Test]
        public void InvalidServerUrl_AcceptsNextRequest()
        {
            finder.SetServerUrl("not a url");
            finder.QuickMatch();

            finder.JoinByCode("AB2CD");

            Assert.That(finder.Current, Is.EqualTo(RoomFinder.Status.Failed));
            Assert.That(finder.Error, Is.EqualTo(LobbyClientErrors.InvalidAddress));
        }

        [Test]
        public void UnexpectedException_FailsAndAcceptsNextRequest()
        {
            var calls = 0;
            LogAssert.Expect(LogType.Exception, new Regex("boom"));
            LogAssert.Expect(LogType.Exception, new Regex("boom"));

            finder.Run(_ =>
            {
                calls++;
                throw new InvalidOperationException("boom");
            });

            Assert.That(finder.Current, Is.EqualTo(RoomFinder.Status.Failed));
            Assert.That(finder.Error, Is.EqualTo(LobbyClientErrors.Unexpected));

            finder.Run(_ =>
            {
                calls++;
                throw new InvalidOperationException("boom");
            });

            Assert.That(calls, Is.EqualTo(2), "실패한 뒤의 요청도 보내야 한다.");
            Assert.That(finder.IsBusy, Is.False);
        }

        [Test]
        public void CanceledRequest_ReturnsToIdle()
        {
            finder.Run(_ => throw new OperationCanceledException());

            Assert.That(finder.Current, Is.EqualTo(RoomFinder.Status.Idle));
            Assert.That(finder.Error, Is.Null);
        }
    }
}
