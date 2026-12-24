using System.Numerics;

namespace Game.Core
{
    /// <summary>캐릭터를 조종하는 PC가 권한 쪽에 보내는 스킬 요청과 돌진 보고의 종류.</summary>
    public enum SkillAction
    {
        /// <summary>뿔 들이받기를 쓰겠다. Vector는 방향이다.</summary>
        UseSkill1,
        UseSkill2,
        UseUltimate,

        /// <summary>돌진 이동을 시작했다. 요청(UseSkill1) 바로 뒤에 보낸다(#298). Vector는 시작한 자리다.</summary>
        ChargeBegan,

        /// <summary>돌진이 상자에 닿았다. Vector는 닿은 순간의 엠버 자리다. 상자는 네트워크가 netId로 함께 보낸다(EmberKitDriver.Reported의 둘째 인자).</summary>
        ChargeHitCrate,

        /// <summary>돌진이 벽에 정면으로 막혔다. Vector는 표시할 지점, Normal은 벽면의 법선이다.</summary>
        ChargeHitWall,

        /// <summary>돌진 이동을 마쳤다(끝까지 갔거나 벽에 막힘).</summary>
        ChargeEnded,
    }

    /// <summary>
    /// 캐릭터를 조종하는 PC가 권한 쪽(서버)에 보내는 값(#195). 쓸 수 있는지는 권한 쪽만 정하고, 거절하면 아무 일도 일어나지 않는다.
    /// 보낸 순서대로 도착해야 한다. 네트워크 직렬화가 공개 필드만 보므로 속성이 아니라 필드로 둔다.
    /// </summary>
    public readonly struct SkillReport
    {
        public readonly SkillAction Action;
        public readonly Vector3 Vector;
        public readonly Vector3 Normal;

        /// <summary>
        /// 요청(UseSkill1, UseSkill2, UseUltimate)의 번호(#298). 1부터 는다. 권한 쪽이 처리한 번호가 EmberKitSnapshot.SettledRequest로 돌아온다.
        /// 돌진 보고면 0이다.
        /// </summary>
        public readonly int Number;

        /// <summary>보낸 PC가 붙어 있던 유닛의 번호(PlayerSnapshot.UnitSerial). 재시작 전에 떠난 것을 새 유닛이 실행하지 않게 한다.</summary>
        public readonly int UnitSerial;

        public SkillReport(SkillAction action, Vector3 vector = default, Vector3 normal = default, int number = 0,
            int unitSerial = 0)
        {
            Number = number;
            UnitSerial = unitSerial;
            Action = action;
            Vector = vector;
            Normal = normal;
        }

        /// <summary>스킬을 쓰겠다는 요청인지. 아니면 돌진 보고다.</summary>
        public bool IsRequest => Action == SkillAction.UseSkill1 || Action == SkillAction.UseSkill2
            || Action == SkillAction.UseUltimate;

        /// <summary>벡터에 NaN이나 무한대가 없는지. 다른 PC에서 온 값이라 쓰기 전에 본다.</summary>
        public bool IsFinite => Finite(Vector) && Finite(Normal);

        private static bool Finite(Vector3 v)
        {
            return float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
        }
    }

    /// <summary>상태(EmberKitSnapshot)로는 알 수 없는 한 번뿐인 스킬 표시의 종류.</summary>
    public enum SkillEffect
    {
        /// <summary>돌진이 끝나 적을 밀었다. 적은 네트워크가 netId로 함께 보낸다(EmberKitDriver.Happened의 둘째 인자).</summary>
        ChargePushed,

        /// <summary>끌려가거나 밀리던 적이 벽에 부딪혔다.</summary>
        EnemyHitWall,

        /// <summary>엠버가 벽에 부딪혔다. 그 엠버를 조종하는 PC는 이미 보였으므로 다시 보이지 않는다.</summary>
        EmberHitWall,
    }

    /// <summary>서버가 모든 클라에 보내는 한 번뿐인 스킬 표시(#195). 놓쳐도 상태는 어긋나지 않는다.</summary>
    public readonly struct SkillEvent
    {
        public readonly SkillEffect Effect;

        /// <summary>벽에 부딪힌 지점(월드)과 벽면의 법선. 적을 민 것이면 0.</summary>
        public readonly Vector3 Point;

        public readonly Vector3 Normal;

        public SkillEvent(SkillEffect effect, Vector3 point = default, Vector3 normal = default)
        {
            Effect = effect;
            Point = point;
            Normal = normal;
        }
    }
}
