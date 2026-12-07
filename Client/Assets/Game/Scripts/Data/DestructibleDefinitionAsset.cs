using Game.Core;
using UnityEngine;

namespace Game.Data
{
    /// <summary>
    /// 인스펙터에서 편집하는 파괴 가능한 물체(상자) 한 종류의 데이터. 규칙 계층은 이 에셋이 아니라 ToDefinition()이 만든
    /// DestructibleDefinition을 쓴다. 에셋은 Data/Crates/에 둔다(나무상자 WoodenCrate, 선물 상자 GiftCrate).
    /// </summary>
    [CreateAssetMenu(fileName = "DestructibleDefinition", menuName = "Game/Destructible Definition")]
    public class DestructibleDefinitionAsset : ScriptableObject
    {
        [Tooltip("최대 체력. 새 판과 재생성 때 이 체력으로 가득 찬다. 임시 값(#97): 나무상자 100, 선물 상자 50. 기획서에는 '선물 상자가 더 쉽게 부서짐'만 있다.")]
        [SerializeField, Min(1)] private int maxHealth = 100;

        [Tooltip("부서진 뒤 같은 자리에 다시 생기기까지의 초. 기획서 v0.9.1의 5초(임시). 그 자리에 유닛이 있으면 비켜날 때까지 더 기다린다.")]
        [SerializeField, Min(0f)] private float respawnDelay = 5f;

        /// <summary>지금 값으로 DestructibleDefinition을 새로 만든다. 값이 범위를 벗어나 있으면 예외가 난다.</summary>
        public DestructibleDefinition ToDefinition()
        {
            return new DestructibleDefinition(maxHealth, respawnDelay);
        }
    }
}
