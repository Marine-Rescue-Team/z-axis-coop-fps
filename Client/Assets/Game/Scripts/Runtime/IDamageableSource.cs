using Game.Core;

namespace Game.Runtime
{
    /// <summary>
    /// 맞을 수 있는 오브젝트가 구현한다. 콜라이더에서 피해 대상을 찾을 때 이것만 본다.
    /// 유닛은 UnitLink가, 나중에 거점(Gate) 같은 유닛 아닌 대상은 자기 컴포넌트가 구현한다.
    /// </summary>
    public interface IDamageableSource
    {
        /// <summary>피해 대상. 아직 연결 전이면 null.</summary>
        IDamageable Damageable { get; }
    }
}
