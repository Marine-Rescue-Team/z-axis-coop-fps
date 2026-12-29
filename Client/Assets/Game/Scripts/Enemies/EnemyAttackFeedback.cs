using System;
using Game.Runtime.Feedback;
using UnityEngine;

namespace Game.Enemies
{
    /// <summary>
    /// 적의 공격을 보인다(#199). 혼자 하는 판과 서버에서는 연결부(GateAttackerDriver, RangedHarasserDriver)가 공격한 순간 Report를 부르고,
    /// 클라에서는 네트워크가 받은 값으로 Show를 부른다. 어느 쪽이든 같은 표시가 나온다. 피해와 판정은 건드리지 않는다.
    /// 투척물은 따로 날아가는 오브젝트(EnemyProjectile)라 여기서는 알리기만 한다. 모양은 애니메이션이 없는 동안의 임시 표시다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyAttackFeedback : MonoBehaviour
    {
        [Tooltip("근접 타격 때 앞으로 내미는 모양(콜라이더 없는 자식). 비우면 내밀지 않는다.")]
        [SerializeField] private Transform visual;

        [Tooltip("근접 타격 때 앞으로 내미는 거리, m.")]
        [SerializeField, Min(0f)] private float lungeDistance = 0.4f;

        [Tooltip("내밀었다 돌아오는 시간, 초.")]
        [SerializeField, Min(0.01f)] private float lungeTime = 0.25f;

        [Tooltip("1회. 근접 타격이 맞은 자리에 띄운다.")]
        [SerializeField] private GameObject hitPrefab;

        [Tooltip("1회. 총을 쏠 때 총구에 띄운다(+Z가 쏘는 방향).")]
        [SerializeField] private GameObject muzzleFlashPrefab;

        [Tooltip("1회. 총알 궤적. 총구에서 멈춘 자리까지 IFeedbackLine으로 긋는다.")]
        [SerializeField] private GameObject tracerPrefab;

        private Vector3 visualRest;
        private bool lunging;
        private float lungeElapsed;

        /// <summary>이 PC에서 공격이 일어났다. 서버가 클라에 보내는 데 쓴다. 받아서 보이는 것(Show)에는 오르지 않는다.</summary>
        public event Action<EnemyAttackFeedback, EnemyAttackView> Reported;

        /// <summary>
        /// 이 적이 던진 투척물이 터졌다(투척 번호, 터진 자리). 상자에 부딪히면 던질 때 알린 목표보다 앞이다(#335).
        /// 날아가는 동안 던진 적이 쓰러지거나 풀에 돌아갔어도 온다.
        /// </summary>
        public event Action<uint, Vector3> ThrowLanded;

        /// <summary>투척물이 터진 PC에서 부른다. 알림이 실패해도 폭발은 이어져야 하므로 예외를 밖으로 내지 않는다.</summary>
        public void ReportLanded(uint throwId, Vector3 point)
        {
            try
            {
                ThrowLanded?.Invoke(throwId, point);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        /// <summary>공격이 일어난 PC에서 부른다. 보이고 알린다. 표시가 실패해도 공격은 이어져야 하므로 예외를 밖으로 내지 않는다.</summary>
        public void Report(EnemyAttackView attack)
        {
            try
            {
                Show(attack);
                Reported?.Invoke(this, attack);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        /// <summary>공격을 보인다.</summary>
        public void Show(EnemyAttackView attack)
        {
            if (!isActiveAndEnabled)
            {
                return;
            }

            var path = attack.To - attack.From;
            var rotation = path != Vector3.zero ? Quaternion.LookRotation(path) : transform.rotation;
            switch (attack.Kind)
            {
                case EnemyAttackKind.Melee:
                    StartLunge();
                    Spawn(hitPrefab, attack.To, rotation);
                    break;
                case EnemyAttackKind.Shot:
                    Spawn(muzzleFlashPrefab, attack.From, rotation);
                    var tracer = Spawn(tracerPrefab, attack.From, rotation);
                    if (tracer != null)
                    {
                        foreach (var line in tracer.GetComponentsInChildren<IFeedbackLine>(true))
                        {
                            line.SetLine(attack.From, attack.To);
                        }
                    }

                    break;
                case EnemyAttackKind.GrabAim:
                case EnemyAttackKind.GrabThrow:
                case EnemyAttackKind.GrabEnd:
                    if (TryGetComponent<BulbGrabView>(out var grab))
                    {
                        grab.Show(attack);
                    }

                    break;
                case EnemyAttackKind.SledWarn:
                case EnemyAttackKind.SledRun:
                case EnemyAttackKind.SledEnd:
                    if (TryGetComponent<SantaSledView>(out var sled))
                    {
                        sled.Show(attack);
                    }

                    break;
            }
        }

        private void Update()
        {
            Step(Time.deltaTime);
        }

        internal void Step(float deltaTime)
        {
            if (!lunging)
            {
                return;
            }

            lungeElapsed += deltaTime;
            if (lungeElapsed >= lungeTime)
            {
                StopLunge();
                return;
            }

            var reach = Mathf.Sin(Mathf.PI * lungeElapsed / lungeTime) * lungeDistance;
            visual.localPosition = visualRest + Vector3.forward * reach;
        }

        private void OnDisable()
        {
            // 풀에 돌아간 오브젝트가 내민 채로 다시 나오지 않게 한다.
            StopLunge();
        }

        private void StartLunge()
        {
            if (visual == null)
            {
                return;
            }

            StopLunge();
            visualRest = visual.localPosition;
            lungeElapsed = 0f;
            lunging = true;
        }

        private void StopLunge()
        {
            if (lunging && visual != null)
            {
                visual.localPosition = visualRest;
            }

            lunging = false;
        }

        private static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            return prefab != null ? Instantiate(prefab, position, rotation) : null;
        }
    }
}
