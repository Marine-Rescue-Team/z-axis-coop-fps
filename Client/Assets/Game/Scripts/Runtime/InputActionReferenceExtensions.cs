using UnityEngine.InputSystem;

namespace Game.Runtime
{
    internal static class InputActionReferenceExtensions
    {
        /// <summary>참조가 비어 있으면 null. Unity 오브젝트라 ?. 대신 이걸 쓴다(파괴·미지정 판정이 ==에만 걸려 있다).</summary>
        public static InputAction ActionOrNull(this InputActionReference reference)
        {
            return reference != null ? reference.action : null;
        }
    }
}
