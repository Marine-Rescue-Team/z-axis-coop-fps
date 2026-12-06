using Game.Core;
using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 엠버 스킬(EmberKit) 상태를 임시 표시 프리팹으로 보인다. 규칙은 바꾸지 않는다.
    /// EmberKitDriver.KitChanged(새 판)마다 띄운 것을 모두 지우고 새 Kit에 붙는다. 컴포넌트가 꺼지거나 파괴될 때도 모두 지운다.
    /// 판이 끝나도 따로 하지 않는다(EmberPlayer가 스킬 시간을 멈추므로 돌진·호령·폭주 표시는 멈춘 채 남는다).
    /// 지속 표시는 매 프레임(LateUpdate) Kit 상태를 보고 켜고 끈다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(EmberKitDriver))]
    public sealed class EmberKitFeedback : MonoBehaviour
    {
        [Tooltip("화면(조준 카메라). 비우면 화면 표시(chargeScreen, hornCallBuff)를 띄우지 않는다.")]
        [SerializeField] private Transform screenAnchor;

        [Tooltip("몸. 비우면 이 오브젝트(발 위치).")]
        [SerializeField] private Transform bodyAnchor;

        [Tooltip("무기(1인칭 WeaponModel). 비우면 폭주 표시를 띄우지 않는다.")]
        [SerializeField] private Transform weaponAnchor;

        [Tooltip("지속(FeedbackLifetime 0). 뿔 들이받기 돌진(EmberKit.IsCharging) 동안 screenAnchor 위치·회전에 붙어 있다(프리팹 안에서 카메라 앞에 둔다).")]
        [SerializeField] private GameObject chargeScreenPrefab;

        [Tooltip("지속(FeedbackLifetime 0). 돌진 동안 bodyAnchor 위치·회전에 붙어 있다(+Z가 몸 정면). 다른 사람이 보는 표시.")]
        [SerializeField] private GameObject chargeBodyPrefab;

        [Tooltip("1회. EmberKit.ChargePushed마다 밀려난 유닛의 오브젝트(UnitLink.TryFind) 위치에 띄워 그 오브젝트에 붙인다. 회전은 월드 기본(+Y 위). 오브젝트를 못 찾으면 띄우지 않는다.")]
        [SerializeField] private GameObject pushedPrefab;

        [Tooltip("지속(FeedbackLifetime 0). 방울 호령이 켜진 동안 쓴 순간의 bodyAnchor 위치(바닥)에 월드로 고정해 띄운다(붙이지 않음, 회전은 월드 기본). " +
                 "띄운 직후 IFeedbackRadius.SetRadius(EmberKitDefinition.HornCallRadius). 프리팹은 지름 1m 기준으로 만든다.")]
        [SerializeField] private GameObject hornCallAreaPrefab;

        [Tooltip("지속(FeedbackLifetime 0). 방울 호령이 엠버 자신에게 걸린 동안(HornCallTargets에 엠버가 있을 때) screenAnchor에 붙어 있다.")]
        [SerializeField] private GameObject hornCallBuffPrefab;

        [Tooltip("지속(FeedbackLifetime 0). 붉은 코 폭주가 켜진 동안 weaponAnchor 위치·회전에 붙어 있다(무기를 덮어 색이 바뀌어 보이게).")]
        [SerializeField] private GameObject frenzyPrefab;

        private readonly FeedbackInstances instances = new FeedbackInstances();

        private EmberKitDriver driver;
        private EmberKit kit;
        private FeedbackSlot chargeScreen;
        private FeedbackSlot chargeBody;
        private FeedbackSlot hornCallArea;
        private FeedbackSlot hornCallBuff;
        private FeedbackSlot frenzy;

        /// <summary>남은 표시 인스턴스 수. 테스트용.</summary>
        internal int InstanceCount => instances.Count;

        internal GameObject ChargeScreenInstance => chargeScreen.Instance;
        internal GameObject ChargeBodyInstance => chargeBody.Instance;
        internal GameObject HornCallAreaInstance => hornCallArea.Instance;
        internal GameObject HornCallBuffInstance => hornCallBuff.Instance;
        internal GameObject FrenzyInstance => frenzy.Instance;

        private Transform BodyAnchor => bodyAnchor != null ? bodyAnchor : transform;

        private void Awake()
        {
            Initialize();
        }

        /// <summary>
        /// EmberKitDriver를 듣기 시작한다. 이미 Kit이 있으면 바로 붙는다. 두 번째부터는 아무 일도 하지 않는다.
        /// 씬에서는 Awake가 부른다(Awake가 불리지 않는 EditMode 테스트용으로 연다).
        /// </summary>
        internal void Initialize()
        {
            if (driver != null)
            {
                return;
            }

            driver = GetComponent<EmberKitDriver>();
            driver.KitChanged += OnKitChanged;
            OnKitChanged(driver);
        }

        private void OnDestroy()
        {
            if (driver != null)
            {
                driver.KitChanged -= OnKitChanged;
            }

            Detach();
        }

        private void OnDisable()
        {
            ClearAll();
        }

        private void LateUpdate()
        {
            UpdatePersistent();
        }

        /// <summary>지속 표시(돌진, 방울 호령, 폭주)를 지금 Kit 상태에 맞춘다. 씬에서는 LateUpdate가 매 프레임 부른다.</summary>
        internal void UpdatePersistent()
        {
            var active = this != null && enabled && gameObject.activeInHierarchy && kit != null;
            var abilities = active ? kit.Hero.Abilities : null;
            var charging = active && kit.IsCharging;
            var hornCallOn = active && abilities.Get(AbilitySlot.Skill2).IsActive;
            var hornCallOnSelf = hornCallOn && Contains(kit.HornCallTargets, kit.Hero);
            var frenzyOn = active && abilities.Get(AbilitySlot.Ultimate).IsActive;

            if (instances.Toggle(ref chargeScreen, charging))
            {
                chargeScreen.Instance = SpawnAttached(chargeScreenPrefab, screenAnchor);
            }

            if (instances.Toggle(ref chargeBody, charging))
            {
                chargeBody.Instance = SpawnAttached(chargeBodyPrefab, BodyAnchor);
            }

            if (instances.Toggle(ref hornCallArea, hornCallOn))
            {
                hornCallArea.Instance = instances.Spawn(hornCallAreaPrefab, BodyAnchor.position, Quaternion.identity,
                    null, this);
                FeedbackInstances.SetRadius(hornCallArea.Instance, kit.Definition.HornCallRadius);
            }

            if (instances.Toggle(ref hornCallBuff, hornCallOnSelf))
            {
                hornCallBuff.Instance = SpawnAttached(hornCallBuffPrefab, screenAnchor);
            }

            if (instances.Toggle(ref frenzy, frenzyOn))
            {
                frenzy.Instance = SpawnAttached(frenzyPrefab, weaponAnchor);
            }
        }

        private void OnKitChanged(EmberKitDriver changed)
        {
            Detach();
            kit = changed.Kit;
            if (kit != null)
            {
                kit.ChargePushed += OnChargePushed;
            }

            UpdatePersistent();
        }

        private void Detach()
        {
            if (kit != null)
            {
                kit.ChargePushed -= OnChargePushed;
            }

            kit = null;
            ClearAll();
        }

        private void ClearAll()
        {
            instances.Clear();
            chargeScreen = default;
            chargeBody = default;
            hornCallArea = default;
            hornCallBuff = default;
            frenzy = default;
        }

        private void OnChargePushed(Unit target, System.Numerics.Vector3 displacement)
        {
            if (this == null || !enabled || !gameObject.activeInHierarchy || !UnitLink.TryFind(target, out var targetLink))
            {
                return;
            }

            var targetTransform = targetLink.transform;
            instances.Spawn(pushedPrefab, targetTransform.position, Quaternion.identity, targetTransform, this);
        }

        private GameObject SpawnAttached(GameObject prefab, Transform anchor)
        {
            return anchor != null ? instances.Spawn(prefab, anchor.position, anchor.rotation, anchor, this) : null;
        }

        private static bool Contains(System.Collections.Generic.IReadOnlyList<Hero> heroes, Hero hero)
        {
            for (var i = 0; i < heroes.Count; i++)
            {
                if (heroes[i] == hero)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
