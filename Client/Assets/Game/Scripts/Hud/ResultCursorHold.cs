using Game.Runtime;
using UnityEngine;

namespace Game.Hud
{
    /// <summary>커서의 잠금과 보임. 실제 Cursor 대신 이 값으로 계산해 EditMode에서 확인한다.</summary>
    internal struct CursorState
    {
        public CursorLockMode LockState;
        public bool Visible;

        public CursorState(CursorLockMode lockState, bool visible)
        {
            LockState = lockState;
            Visible = visible;
        }

        public static CursorState Current => new CursorState(Cursor.lockState, Cursor.visible);

        public static readonly CursorState Free = new CursorState(CursorLockMode.None, true);
    }

    /// <summary>
    /// 결과 화면(#202)이 커서를 쥐고 되돌리는 상태 기계. 실제 Cursor는 만지지 않고 넘겨받은 값을 바꾼다(MatchResultScreen이 적용한다).
    /// <list type="bullet">
    /// <item>화면이 뜨기 시작하면: 그때의 커서를 기억하고, CursorClaims를 쥐고(PlayerLook이 클릭으로 다시 잠그지 않는다), 커서를 푼다.</item>
    /// <item>새 판이 시작돼 화면이 사라지면: 쥠을 놓고 기억한 커서로 되돌린다.</item>
    /// <item>판이 없어져 화면이 사라지면(메인으로, 연결 끊김): 쥠을 놓고 기억을 버린다. 커서는 다음 화면의 것이라 되돌리지 않는다.</item>
    /// <item>꺼지면(OnDisable): 쥠만 놓고 기억은 남긴다. 다시 켜졌을 때 화면이 그대로면 다시 쥐고 풀고, 그 사이 새 판이 됐으면 기억한 커서로 되돌린다.
    /// 그래서 꺼졌다 켜져도 처음 커서를 잃지 않는다.</item>
    /// <item>파괴되면: 쥠을 놓고 기억을 버린다.</item>
    /// </list>
    /// </summary>
    internal sealed class ResultCursorHold
    {
        private bool holding;
        private CursorState saved;

        /// <summary>화면 때문에 커서를 맡고 있는지(뜰 때 기억한 커서가 있다).</summary>
        public bool Holding => holding;

        /// <summary>화면이 뜨기 전의 커서. Holding일 때만 의미 있다.</summary>
        public CursorState Saved => saved;

        /// <summary>한 프레임. 바꿔야 하면 cursor를 바꾸고 true.</summary>
        /// <param name="shown">결과 화면이 떠 있는지.</param>
        /// <param name="hasMatch">판이 있는지(MatchViews.Match가 null이 아닌지).</param>
        public bool Update(bool shown, bool hasMatch, ref CursorState cursor)
        {
            if (shown)
            {
                if (!holding)
                {
                    holding = true;
                    saved = cursor;
                }

                CursorClaims.Acquire(this);
                return SetFree(ref cursor);
            }

            if (!holding)
            {
                return false;
            }

            holding = false;
            CursorClaims.Release(this);
            if (!hasMatch)
            {
                return false;
            }

            var changed = cursor.LockState != saved.LockState || cursor.Visible != saved.Visible;
            cursor = saved;
            return changed;
        }

        /// <summary>컴포넌트가 꺼질 때. 쥠만 놓는다.</summary>
        public void Suspend()
        {
            CursorClaims.Release(this);
        }

        /// <summary>파괴될 때. 쥠을 놓고 기억을 버린다.</summary>
        public void Dispose()
        {
            holding = false;
            CursorClaims.Release(this);
        }

        private static bool SetFree(ref CursorState cursor)
        {
            if (cursor.LockState == CursorLockMode.None && cursor.Visible)
            {
                return false;
            }

            cursor = CursorState.Free;
            return true;
        }
    }
}
