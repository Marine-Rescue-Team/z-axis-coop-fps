using System.Collections.Generic;
using Game.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.MatchFlow.Dev
{
    /// <summary>
    /// 한 판 전체(약 20분)의 흐름을 빨리 확인하기 위한 개발용 키.
    /// <para>
    /// 건너뛰기(기본 F9): 지금 나와 있는 적(보스 포함, 살아 있는 Team.Enemy 유닛 모두)을 쓰러뜨린 뒤 지금 구간을 끝낸다(RoundFlow.SkipSection):
    /// 일반 구간 → 보스 구간(새로 나온 보스는 살아 있다), 보스 구간 → 전환(최종전이면 승리), 전환 → 다음 라운드.
    /// 플레이어와 거점, 파괴 가능한 물체는 건드리지 않는다. 적을 쓰러뜨리는 일은 이 키에서만 하고 실제 게임 규칙(RoundFlow)은 바꾸지 않는다
    /// (보스를 직접 처치하면 남은 일반 적은 그대로다).
    /// </para>
    /// <para>
    /// 플레이어 쓰러뜨리기(기본 F10): 이 PC의 플레이어(MatchRunner.Player)를 바로 쓰러뜨린다. 부활은 평소와 같다(자동 부활).
    /// 부활 직후 무적 중이면 쓰러지지 않는다.
    /// </para>
    /// 에디터와 개발 빌드에서만 동작한다. 그 밖의 빌드에서는 시작할 때 꺼지고 눌러도 아무 일도 없다.
    /// 판이 진행 중일 때만 동작하고, 건너뛰기는 라운드 진행이 있을 때만 된다. 키는 인스펙터의 skipAction, downPlayerAction에서 바꾼다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RoundSkipInput : MonoBehaviour
    {
        [Tooltip("건너뛸 MatchRunner. 비우면 같은 오브젝트에서 찾는다.")]
        [SerializeField] private MatchRunner runner;

        [Tooltip("나와 있는 적을 모두 쓰러뜨리고 지금 구간을 끝내는 개발용 키.")]
        [SerializeField] private InputAction skipAction = new InputAction("SkipSection", InputActionType.Button, "<Keyboard>/f9");

        [Tooltip("이 PC의 플레이어를 바로 쓰러뜨리는 개발용 키.")]
        [SerializeField] private InputAction downPlayerAction = new InputAction("DownPlayer", InputActionType.Button, "<Keyboard>/f10");

        // 쓰러뜨리는 동안 쓰러짐·제거 알림을 듣는 쪽이 유닛 목록을 바꿔도 되게, 대상을 먼저 여기에 모은다.
        private readonly List<Unit> enemies = new List<Unit>();

        /// <summary>건너뛰기 키. 인스펙터에서 바꾼 바인딩이 들어 있다.</summary>
        public InputAction SkipAction => skipAction;

        /// <summary>플레이어 쓰러뜨리기 키. 인스펙터에서 바꾼 바인딩이 들어 있다.</summary>
        public InputAction DownPlayerAction => downPlayerAction;

        private MatchRunner Target => runner != null ? runner : GetComponent<MatchRunner>();

        private void Awake()
        {
            if (!Debug.isDebugBuild)
            {
                enabled = false;
                return;
            }

            if (runner == null)
            {
                runner = GetComponent<MatchRunner>();
            }
        }

        private void OnEnable()
        {
            if (Debug.isDebugBuild)
            {
                skipAction?.Enable();
                downPlayerAction?.Enable();
            }
        }

        private void OnDisable()
        {
            skipAction?.Disable();
            downPlayerAction?.Disable();
        }

        private void Update()
        {
            if (skipAction != null && skipAction.WasPressedThisFrame())
            {
                TrySkip();
            }

            if (downPlayerAction != null && downPlayerAction.WasPressedThisFrame())
            {
                TryDownPlayer();
            }
        }

        /// <summary>
        /// 개발 빌드이고 판이 진행 중이며 라운드 진행이 있으면(최종전 처치 뒤가 아니면) 나와 있는 적을 모두 쓰러뜨리고 지금 구간을 끝내고 true.
        /// 그 밖에는 아무 일도 하지 않고 false.
        /// </summary>
        internal bool TrySkip()
        {
            if (!Debug.isDebugBuild)
            {
                return false;
            }

            var target = Target;
            if (target == null || target.Current == null || target.Current.State != MatchState.InProgress
                || target.Rounds == null || target.Rounds.IsCleared)
            {
                return false;
            }

            // 적을 먼저 쓰러뜨린다. 그 뒤에 구간을 넘겨야 일반 구간에서 넘어갈 때 새로 나온 보스가 살아 있다.
            target.Current.Registry.GetUnits(Team.Enemy, UnitLifeState.Alive, enemies);
            try
            {
                foreach (var enemy in enemies)
                {
                    // 앞선 쓰러짐의 알림을 듣는 쪽이 이 적을 이미 쓰러뜨리거나 뺐을 수 있다. TakeDamage가 그런 적은 무시한다.
                    enemy.TakeDamage(new DamageInfo(enemy.MaxHealth, DamageKind.NormalAttack));
                }
            }
            finally
            {
                enemies.Clear();
            }

            return target.Rounds.SkipSection();
        }

        /// <summary>
        /// 개발 빌드이고 판이 진행 중이며 이 PC의 플레이어(MatchRunner.Player)가 이 피해로 쓰러지면 true.
        /// 그 밖(부활 직후 무적, 이미 쓰러짐 등)에는 아무 일도 하지 않고 false.
        /// </summary>
        internal bool TryDownPlayer()
        {
            if (!Debug.isDebugBuild)
            {
                return false;
            }

            var target = Target;
            var player = target != null ? target.Player : null;
            if (target == null || target.Current == null || target.Current.State != MatchState.InProgress
                || player == null || !player.CanBeDamaged)
            {
                return false;
            }

            player.TakeDamage(new DamageInfo(player.MaxHealth, DamageKind.NormalAttack));
            return player.State == UnitLifeState.Downed;
        }
    }
}
