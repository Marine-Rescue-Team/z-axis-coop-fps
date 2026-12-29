using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>모두가 별로 보이는 동안(UnitDisguise)에도 그대로 그릴 부분에 붙인다. 피할 수 있어야 하는 공격 예고가 대상이다. 자식까지 든다.</summary>
    [DisallowMultipleComponent]
    public sealed class DisguiseExempt : MonoBehaviour
    {
    }
}
