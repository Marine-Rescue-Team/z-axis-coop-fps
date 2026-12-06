namespace Game.Pooling
{
    /// <summary>풀에 드나드는 오브젝트와 그 자식의 컴포넌트가 구현한다.</summary>
    public interface IPoolable
    {
        // 활성화 직후와 비활성화 직전에 각각 부른다.
        void OnSpawned();
        void OnDespawned();
    }
}
