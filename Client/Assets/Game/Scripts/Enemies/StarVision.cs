using Game.Runtime.Feedback;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Enemies
{
    /// <summary>
    /// 모두가 모두를 같은 별로 보는 상태(#355). 판의 상태는 서버가 정하고(StarOrnament), 클라는 받은 시간만큼 보인다(EnemySync).
    /// 보이는 것만 바꾸고 피해 판정은 그대로다. 화면이 없는 서버에서는 시간만 센다. EnemyContext와 같은 오브젝트에 붙는다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(EnemyContext))]
    public sealed class StarVision : MonoBehaviour
    {
        private EnemyContext context;
        private int matchGeneration;

        /// <summary>남은 시간, 초. 끝났으면 0.</summary>
        public float Remaining { get; private set; }

        public bool IsActive => Remaining > 0f;

        /// <summary>별의 적 종류. 한 번도 시작하지 않았으면 null.</summary>
        public string TypeId { get; private set; }

        /// <summary>시작하거나 끝날 때마다 올라간다. 서버가 클라에 알릴 때를 아는 데 쓴다.</summary>
        public int Version { get; private set; }

        /// <summary>이 판의 상태를 찾는다. 없으면 붙인다.</summary>
        public static StarVision Of(EnemyContext context)
        {
            return context.TryGetComponent<StarVision>(out var vision) ? vision : context.gameObject.AddComponent<StarVision>();
        }

        /// <summary>시작한다. 이미 켜져 있으면 시간을 다시 센다.</summary>
        public void Begin(string typeId, GameObject disguisePrefab, float duration)
        {
            if (!(duration > 0f))
            {
                return;
            }

            context = GetComponent<EnemyContext>();
            matchGeneration = context.MatchGeneration;
            TypeId = typeId;
            Remaining = duration;
            Version++;
            if (disguisePrefab != null && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                Disguise().Show(disguisePrefab);
            }
        }

        public void End()
        {
            if (!IsActive)
            {
                return;
            }

            Remaining = 0f;
            Version++;
            if (TryGetComponent<UnitDisguise>(out var disguise))
            {
                disguise.Hide();
            }
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        internal void Step(float deltaTime)
        {
            if (!IsActive)
            {
                return;
            }

            // 재시작하거나 판이 끝나면 바로 끝난다. 클라에는 판이 없으므로 서버의 알림이나 시간으로 끝난다.
            if (context.MatchGeneration != matchGeneration || !context.IsMatchInProgress || Remaining <= deltaTime)
            {
                End();
                return;
            }

            Remaining -= deltaTime;
        }

        private UnitDisguise Disguise()
        {
            return TryGetComponent<UnitDisguise>(out var disguise) ? disguise : gameObject.AddComponent<UnitDisguise>();
        }
    }
}
