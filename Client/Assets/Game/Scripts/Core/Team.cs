namespace Game.Core
{
    public enum Team
    {
        Player,
        Enemy,

        /// <summary>
        /// 어느 편도 아닌, 캐릭터가 아닌 피해 대상(지형 장치 등). 유닛은 이 값을 쓸 수 없다.
        /// 기존 값의 숫자가 바뀌지 않도록 새 값은 맨 뒤에 추가한다.
        /// </summary>
        Environment,
    }
}
