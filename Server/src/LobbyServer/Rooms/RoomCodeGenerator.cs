using System.Security.Cryptography;
using Game.Shared.Rooms;

namespace LobbyServer.Rooms;

/// <summary>방 코드를 만든다. 추측하기 어렵도록 암호용 난수를 쓴다.</summary>
public class RoomCodeGenerator
{
    /// <summary><see cref="RoomCode"/> 형식의 새 코드. 겹치는지는 부르는 쪽이 확인한다.</summary>
    public virtual string Next()
    {
        Span<char> chars = stackalloc char[RoomCode.Length];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = RoomCode.Alphabet[RandomNumberGenerator.GetInt32(RoomCode.Alphabet.Length)];
        }

        return new string(chars);
    }
}
