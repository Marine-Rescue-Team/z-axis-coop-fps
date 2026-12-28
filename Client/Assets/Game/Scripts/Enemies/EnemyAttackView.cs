using UnityEngine;

namespace Game.Enemies
{
    /// <summary>적의 공격 가운데 무엇이 보이는지.</summary>
    public enum EnemyAttackKind : byte
    {
        /// <summary>거점을 때렸다. To는 맞은 자리.</summary>
        Melee,

        /// <summary>총을 쏘아 바로 맞았다. From은 총구, To는 총알이 멈춘 자리.</summary>
        Shot,

        /// <summary>투척물을 던졌다. From에서 To까지 FlightTime초 동안 날아간다.</summary>
        Throw,
    }

    /// <summary>적의 공격 한 번을 보이는 데 필요한 값(#199). 피해 계산에는 쓰지 않는다. 서버가 그대로 클라에 보낸다.</summary>
    public struct EnemyAttackView
    {
        public EnemyAttackKind Kind;
        public Vector3 From;
        public Vector3 To;

        /// <summary>날아가는 시간, 초. Throw에서만 쓴다.</summary>
        public float FlightTime;

        /// <summary>투척의 번호. 터진 자리를 나중에 알릴 때(EnemyAttackFeedback.ThrowLanded) 어느 투척인지 가리킨다. Throw에서만 쓴다.</summary>
        public uint ThrowId;
    }
}
