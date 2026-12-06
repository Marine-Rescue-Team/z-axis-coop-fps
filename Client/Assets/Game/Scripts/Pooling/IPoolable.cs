namespace Game.Pooling
{
    /// <summary>풀에 드나드는 오브젝트와 그 자식의 컴포넌트가 구현한다.</summary>
    /// <remarks>
    /// 풀에서 나온 인스턴스는 직접 파괴하지 않고 <see cref="IObjectSpawner.Despawn"/>으로 반환한다.
    /// <c>OnEnable</c>에서는 반환하지 않는다. <see cref="OnSpawned"/> 호출이 시작된 뒤에 반환할 수 있다.
    /// <see cref="PoolService.DespawnAll"/>은 다른 주인이 쥔 인스턴스도 회수한다.
    /// 인스턴스의 주인이 스스로 정리할 때는 전체 회수를 호출하지 않는다.
    /// </remarks>
    public interface IPoolable
    {
        /// <summary>인스턴스 활성화 직후에 호출한다.</summary>
        void OnSpawned();

        /// <summary>인스턴스 반환 중 비활성화 직전에 호출한다.</summary>
        void OnDespawned();
    }
}
