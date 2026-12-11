using Game.Shared;
using Game.Shared.Rooms;
using NUnit.Framework;

namespace Game.Lobby.Tests
{
    public sealed class LobbyResponseParserTests
    {
        // 로비 서버가 실제로 보내는 형식: 필드 이름 그대로, 열거형은 숫자.
        private const string RoomJson =
            "{\"Code\":\"AB2CD\",\"Host\":\"127.0.0.1\",\"Port\":7781,\"State\":1,\"PlayerCount\":2,\"MaxPlayers\":3}";

        [Test]
        public void Success_ReadsRoomInfoAsServerSendsIt()
        {
            var result = LobbyResponseParser.Parse<RoomInfo>(200, RoomJson, null);

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Code, Is.EqualTo("AB2CD"));
            Assert.That(result.Value.Host, Is.EqualTo("127.0.0.1"));
            Assert.That(result.Value.Port, Is.EqualTo(7781));
            Assert.That(result.Value.State, Is.EqualTo(RoomState.Waiting));
            Assert.That(result.Value.PlayerCount, Is.EqualTo(2));
            Assert.That(result.Value.MaxPlayers, Is.EqualTo(3));
        }

        [Test]
        public void ErrorStatus_ReadsServerErrorCode()
        {
            var result = LobbyResponseParser.Parse<RoomInfo>(404,
                "{\"Error\":\"room_not_found\",\"Message\":\"없음\"}", null);

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error, Is.EqualTo(LobbyErrors.RoomNotFound));
            Assert.That(result.Message, Is.EqualTo("없음"));
            Assert.That(result.StatusCode, Is.EqualTo(404));
        }

        [TestCase(0L, null, "Cannot connect to destination host")]
        [TestCase(0L, null, null)]
        public void TransportFailure_IsNetworkError(long status, string body, string transportError)
        {
            var result = LobbyResponseParser.Parse<RoomInfo>(status, body, transportError);

            Assert.That(result.Error, Is.EqualTo(LobbyClientErrors.NetworkError));
        }

        [TestCase(200L, "")]
        [TestCase(200L, "not json")]
        [TestCase(502L, "<html>Bad Gateway</html>")]
        [TestCase(500L, "{}")]
        public void UnreadableBody_IsInvalidResponse(long status, string body)
        {
            var result = LobbyResponseParser.Parse<RoomInfo>(status, body, null);

            Assert.That(result.Error, Is.EqualTo(LobbyClientErrors.InvalidResponse));
            Assert.That(result.StatusCode, Is.EqualTo(status));
        }
    }
}
