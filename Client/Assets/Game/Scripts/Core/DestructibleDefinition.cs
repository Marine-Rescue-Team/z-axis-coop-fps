using System;

namespace Game.Core
{
    /// <summary>
    /// 파괴 가능한 물체 한 종류(나무상자, 선물 상자 등)의 수치. 만든 뒤에는 바뀌지 않는다.
    /// 재생성 대기는 규칙 값이지만 시간을 흘리고 자리를 살피는 일은 바깥 계층(DestructibleLink)이 한다.
    /// </summary>
    public sealed class DestructibleDefinition
    {
        /// <summary>최대 체력. 새로 만들거나 다시 생길 때 이 체력으로 가득 찬다. 1 이상.</summary>
        public int MaxHealth { get; }

        /// <summary>부서진 뒤 같은 자리에 다시 생기기까지의 초. 0 이상.</summary>
        public float RespawnDelay { get; }

        public DestructibleDefinition(int maxHealth, float respawnDelay)
        {
            if (maxHealth < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxHealth));
            }

            // 조건을 뒤집어 써서 NaN도 걸러낸다.
            if (!(respawnDelay >= 0f) || float.IsInfinity(respawnDelay))
            {
                throw new ArgumentOutOfRangeException(nameof(respawnDelay));
            }

            MaxHealth = maxHealth;
            RespawnDelay = respawnDelay;
        }

        /// <summary>이 수치로 체력이 가득 찬 새 Destructible을 만든다.</summary>
        public Destructible CreateDestructible()
        {
            return new Destructible(MaxHealth);
        }
    }
}
