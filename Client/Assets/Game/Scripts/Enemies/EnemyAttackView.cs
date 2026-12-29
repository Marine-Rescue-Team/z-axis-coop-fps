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

        /// <summary>전구 장식 그랩(#355)으로 겨누고 있다. 겨누는 동안 되풀이해 온다. To는 지금 겨눈 자리.</summary>
        GrabAim,

        /// <summary>그랩의 전구를 던졌다. 막히지 않으면 From에서 To까지 FlightTime초 동안 곧게 날아간다.</summary>
        GrabThrow,

        /// <summary>그랩이 끝났다. To는 멈춘 자리, FlightTime은 맞은 플레이어를 끌고 오는 시간(놓쳤으면 0).</summary>
        GrabEnd,

        /// <summary>썰매(#356)가 갈 길을 바닥에 알린다. From은 시작, To는 막히지 않았을 때의 끝, FlightTime은 떠날 때까지의 시간.</summary>
        SledWarn,

        /// <summary>썰매가 떠났다. 막히지 않으면 From에서 To까지 FlightTime초 동안 바닥을 따라 간다.</summary>
        SledRun,

        /// <summary>썰매가 멈추고 사라졌다. To는 멈춘 자리.</summary>
        SledEnd,
    }

    /// <summary>적의 공격 한 번을 보이는 데 필요한 값(#199). 피해 계산에는 쓰지 않는다. 서버가 그대로 클라에 보낸다.</summary>
    public struct EnemyAttackView
    {
        public EnemyAttackKind Kind;
        public Vector3 From;
        public Vector3 To;

        /// <summary>날아가는 시간, 초. Throw, 그랩, 썰매에서만 쓴다.</summary>
        public float FlightTime;

        /// <summary>투척의 번호. 터진 자리를 나중에 알릴 때(EnemyAttackFeedback.ThrowLanded) 어느 투척인지 가리킨다. Throw에서만 쓴다.</summary>
        public uint ThrowId;
    }
}
