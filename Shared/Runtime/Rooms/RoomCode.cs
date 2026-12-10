namespace Game.Shared.Rooms
{
    /// <summary>
    /// 방 코드의 형식. 친구에게 말로 불러 주거나 보고 입력하기 쉽도록 헷갈리는 글자(0과 O, 1과 I와 L)를 쓰지 않는다.
    /// 코드를 만드는 일은 메타 서버가 하고, 여기에는 형식과 입력 정리만 둔다.
    /// </summary>
    public static class RoomCode
    {
        /// <summary>코드 길이.</summary>
        public const int Length = 5;

        /// <summary>코드에 쓰는 글자. 숫자 2~9와 대문자에서 I, L, O를 뺀 31자.</summary>
        public const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

        /// <summary>
        /// 사용자가 입력한 코드를 정리한다. 앞뒤 공백을 지우고 영문 소문자를 대문자로 바꾼 뒤 형식에 맞으면 true.
        /// 형식에 맞지 않으면 normalized는 null이고 false.
        /// </summary>
        public static bool TryNormalize(string input, out string normalized)
        {
            normalized = null;
            if (input == null)
            {
                return false;
            }

            var trimmed = input.Trim();
            if (trimmed.Length != Length)
            {
                return false;
            }

            var chars = new char[Length];
            for (var i = 0; i < Length; i++)
            {
                var c = trimmed[i];
                if (c >= 'a' && c <= 'z')
                {
                    c = (char)(c - 'a' + 'A');
                }

                if (Alphabet.IndexOf(c) < 0)
                {
                    return false;
                }

                chars[i] = c;
            }

            normalized = new string(chars);
            return true;
        }

        /// <summary>이미 정리된 코드(대문자, 공백 없음)가 형식에 맞는지.</summary>
        public static bool IsValid(string code)
        {
            if (code == null || code.Length != Length)
            {
                return false;
            }

            foreach (var c in code)
            {
                if (Alphabet.IndexOf(c) < 0)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
