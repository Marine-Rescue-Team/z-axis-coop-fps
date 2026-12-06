using Game.Core;
using Game.Pooling;
using Game.Runtime;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 적 오브젝트의 몸. 풀에 드나들 때와 유닛 연결이 바뀔 때 움직임 상태를 처음으로 되돌린다.
    /// 무엇을 할지는 두뇌 쪽 드라이버(GateAttackerDriver 등)가 정한다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(UnitLink), typeof(UnitMotorDriver))]
    public sealed class EnemyBody : MonoBehaviour, IPoolable
    {
        private UnitLink link;
        private UnitMotorDriver motor;
        private CharacterController controller;
        private EnemyNavigator navigator;
        private bool listening;

        public UnitLink Link
        {
            get
            {
                EnsureComponents();
                return link;
            }
        }

        /// <summary>
        /// 풀에서 꺼내 위치를 맞추고 켠 직후. CharacterController를 껐다 켜서 새 위치에서 다시 시작하게 하고,
        /// 쌓인 속도·바깥 이동·이동 의도·속도 배율·길을 버린다.
        /// </summary>
        public void OnSpawned()
        {
            EnsureComponents();
            if (controller != null)
            {
                controller.enabled = false;
                controller.enabled = true;
            }

            ResetMotion();
        }

        /// <summary>풀에 넣기 직전. 움직임을 멈춘다. 유닛 연결은 건드리지 않는다(스포너가 정한다).</summary>
        public void OnDespawned()
        {
            EnsureComponents();
            ResetMotion();
        }

        private void Awake()
        {
            EnsureComponents();
        }

        private void OnDestroy()
        {
            if (listening && link != null)
            {
                link.Bound -= OnBound;
                link.Unbound -= OnUnbound;
            }

            listening = false;
        }

        // 에디트 모드 테스트에서는 Awake가 불리지 않으므로 처음 쓸 때 찾는다.
        private void EnsureComponents()
        {
            if (listening)
            {
                return;
            }

            link = GetComponent<UnitLink>();
            motor = GetComponent<UnitMotorDriver>();
            controller = GetComponent<CharacterController>();
            navigator = GetComponent<EnemyNavigator>();
            if (link != null)
            {
                link.Bound += OnBound;
                link.Unbound += OnUnbound;
                listening = true;
            }
        }

        private void ResetMotion()
        {
            if (motor != null)
            {
                motor.ResetMotion();
                motor.SetIntent(MoveIntent.None);
                motor.SpeedMultiplier = 1f;
            }

            if (navigator != null)
            {
                navigator.ResetPath();
            }
        }

        private void OnBound(UnitLink boundLink)
        {
            // 다시 쓰는 오브젝트가 새 유닛을 받으면 이전 유닛의 움직임을 이어 가지 않는다.
            ResetMotion();
        }

        private void OnUnbound(UnitLink unboundLink)
        {
            if (motor != null)
            {
                motor.SetIntent(MoveIntent.None);
            }
        }
    }
}
