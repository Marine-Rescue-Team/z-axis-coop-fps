namespace Game.Core
{
    /// <summary>
    /// 한 라운드 안의 구간. 라운드마다 Normal → Boss → Transition 순서로 가고,
    /// 마지막 라운드(최종전)는 Boss 다음에 Transition 대신 Cleared로 끝난다.
    /// </summary>
    public enum RoundSection
    {
        /// <summary>일반 구간. 그 라운드의 웨이브 구성대로 적이 나온다.</summary>
        Normal,

        /// <summary>보스 구간. 그 라운드의 일반 적이 모두 나온 뒤 보스가 나오고, 보스를 모두 처치하면 끝난다(최종전은 처치하면 승리하는 보스를 처치해도 끝난다).</summary>
        Boss,

        /// <summary>라운드 사이의 전환(기획서의 2초). 끝나면 다음 라운드의 일반 구간이 시작된다.</summary>
        Transition,

        /// <summary>최종전의 처치하면 승리하는 보스를 처치했거나 보스를 모두 처치했다. 승리 조건을 채운 상태이고 더 바뀌지 않는다.</summary>
        Cleared,
    }
}
