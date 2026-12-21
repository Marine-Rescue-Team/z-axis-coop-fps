using System.Collections.Generic;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 화면(결과 화면 등, #202)이 마우스 커서를 쓰는 중임을 알리는 곳. 누가 하나라도 쥐고 있으면 PlayerLook은 클릭으로 커서를 다시 잠그지 않는다.
    /// 쥐는 쪽이 자기 자신(owner)을 넣고 빼므로 같은 owner가 두 번 넣거나 빼도 한 번으로 친다. 커서를 풀고 되돌리는 일은 쥐는 쪽이 한다.
    /// </summary>
    public static class CursorClaims
    {
        private static readonly HashSet<object> Owners = new HashSet<object>();

        /// <summary>누가 커서를 쓰는 중인지.</summary>
        public static bool IsClaimed => Owners.Count > 0;

        /// <summary>owner가 커서를 쓰기 시작한다. 이미 쥐고 있으면 아무 일도 없다.</summary>
        public static void Acquire(object owner)
        {
            if (owner != null)
            {
                Owners.Add(owner);
            }
        }

        /// <summary>owner가 커서를 다 썼다. 쥐고 있지 않으면 아무 일도 없다.</summary>
        public static void Release(object owner)
        {
            if (owner != null)
            {
                Owners.Remove(owner);
            }
        }

        /// <summary>owner가 쥐고 있는지.</summary>
        public static bool IsHeldBy(object owner)
        {
            return owner != null && Owners.Contains(owner);
        }

        // 도메인 리로드를 끈 채 플레이를 다시 시작해도 이전 플레이의 쥠이 남지 않게 비운다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Owners.Clear();
        }
    }
}
