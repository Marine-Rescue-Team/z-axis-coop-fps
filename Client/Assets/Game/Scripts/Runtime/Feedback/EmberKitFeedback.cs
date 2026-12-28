using UnityEngine;

namespace Game.Runtime.Feedback
{
    /// <summary>
    /// 엠버 스킬 상태(EmberKitDriver.View, 코어 EmberKit은 보지 않는다)를 임시 표시 프리팹으로 보인다. 규칙은 바꾸지 않는다.
    /// EmberKitDriver.KitChanged(새 판)마다 띄운 것을 모두 지우고 새 스킬 상태에 붙는다. 컴포넌트가 꺼지거나 파괴될 때도 모두 지운다.
    /// 판이 끝나도 따로 하지 않는다(EmberPlayer가 스킬 시간을 멈추므로 돌진·호령·폭주 표시는 멈춘 채 남는다).
    /// 지속 표시는 매 프레임(LateUpdate) 스킬 상태를 보고 켜고 끈다.
    /// 방울 호령 범위(#220)는 1회 표시다: 호령 효과가 꺼짐 → 켜짐으로 바뀐 순간(효과가 걸린 순간)에 한 번 띄우고, 프리팹의 FeedbackLifetime으로 스스로 사라진다.
    /// 호령이 이어지거나 끝나는 것과는 상관없다(호령은 걸린 순간 반경 안의 아군에게만 걸리고, 남는 구역이 없다).
    /// 붉은 코 폭주 표시는 내 화면에 보이는 무기에 붙인다. 남의 캐릭터(PlayerLocality)는 1인칭 보기가 꺼져 있으므로 3인칭 몸의 무기(thirdPersonWeaponAnchor)다.
    /// 벽 균열(#170): ChargeWallHit(돌진으로 몸이 벽에 부딪힘)마다 그 지점에 wallCrackPrefab을 띄운다.
    /// 프리팹에 FeedbackDecalFade가 있으면 다 사라져 꺼진 것을 다시 쓰고, 동시에 wallCrackMaxCount개까지만 둔다(넘으면 가장 오래된 것을 옮겨 쓴다).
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

        [Tooltip("남의 캐릭터의 무기. 3인칭 몸의 손에 든 무기(WeaponSocket 아래 Ember_Rifle). weaponAnchor와 같은 틀이다(손잡이 원점, +Z 총구, 크기 1). 비우면 weaponAnchor.")]
        [SerializeField] private Transform thirdPersonWeaponAnchor;

        [Tooltip("지속(FeedbackLifetime 0). 뿔 들이받기 돌진(IsCharging) 동안 screenAnchor 위치·회전에 붙어 있다(프리팹 안에서 카메라 앞에 둔다).")]
        [SerializeField] private GameObject chargeScreenPrefab;

        [Tooltip("지속(FeedbackLifetime 0). 돌진 동안 bodyAnchor 위치·회전에 붙어 있다(+Z가 몸 정면). 다른 사람이 보는 표시.")]
        [SerializeField] private GameObject chargeBodyPrefab;

        [Tooltip("돌진 중 내 화면이 줌아웃 3인칭(ThirdPersonZoomView)일 때 chargeBodyPrefab을 나에게도 보일지. " +
                 "켜면 3인칭 몸이 다 나타난 뒤에만 그리고(카메라가 가까운 동안은 눈 앞을 가리지 않게 숨긴다), 끄면 줌아웃 동안 내 화면에서는 그리지 않는다. " +
                 "다른 사람과 개발용 3인칭에는 어느 쪽이든 보인다. 띄운 것에 OwnZoomVisibility를 붙여 정한다(프리팹은 고치지 않는다).")]
        [SerializeField] private bool chargeBodyShownInOwnThirdPerson = true;

        [Tooltip("1회. ChargePushed마다 밀려난 유닛의 오브젝트 위치에 띄워 그 오브젝트에 붙인다. 회전은 월드 기본(+Y 위). 오브젝트를 못 찾으면 띄우지 않는다.")]
        [SerializeField] private GameObject pushedPrefab;

        [Tooltip("1회(FeedbackLifetime > 0). 방울 호령 효과가 걸린 순간(꺼짐 → 켜짐) bodyAnchor 위치(바닥)에 월드로 고정해 한 번 띄운다(붙이지 않음, 회전은 월드 기본). " +
                 "띄운 직후 IFeedbackRadius.SetRadius(HornCallRadius, 코어 EmberKitDefinition.HornCallRadius). 프리팹은 지름 1m 기준으로 만든다. " +
                 "호령이 켜져 있는 동안 남는 구역이 아니므로 FeedbackLifetime으로 잠깐 보인 뒤 스스로 사라지게 한다. 앞의 것이 남아 있을 때 다시 쓰면 앞의 것을 지우고 새로 띄운다.")]
        [SerializeField] private GameObject hornCallAreaPrefab;

        [Tooltip("지속(FeedbackLifetime 0). 방울 호령이 엠버 자신에게 걸린 동안(IsHornCallOnSelf) screenAnchor에 붙어 있다.")]
        [SerializeField] private GameObject hornCallBuffPrefab;

        [Tooltip("지속(FeedbackLifetime 0). 붉은 코 폭주가 켜진 동안 weaponAnchor(남의 캐릭터면 thirdPersonWeaponAnchor) 위치·회전에 붙어 있다(무기를 덮어 색이 바뀌어 보이게).")]
        [SerializeField] private GameObject frenzyPrefab;

        [Tooltip("1회. ChargeWallHit(돌진으로 엠버나 적의 몸이 벽에 부딪힘)마다 부딪힌 지점에 월드로 띄운다(붙이지 않음). " +
                 "+Z가 벽 안쪽(면 법선의 반대)을 본다: URP Decal Projector의 투영 방향. 맨 위에 FeedbackDecalFade가 있으면 다시 쓰고, " +
                 "없으면(다른 종류의 표시) 띄우기만 하므로 FeedbackLifetime으로 스스로 사라지게 한다.")]
        [SerializeField] private GameObject wallCrackPrefab;

        [Tooltip("동시에 둘 벽 균열의 최대 개수(FeedbackDecalFade가 있는 프리팹만). 넘으면 가장 오래된 것을 새 자리로 옮긴다.")]
        [SerializeField, Min(1)] private int wallCrackMaxCount = 12;

        private readonly FeedbackInstances instances = new FeedbackInstances();

        private EmberKitDriver driver;
        private PlayerLocality locality;
        private IEmberKitView kit;
        private FeedbackSlot chargeScreen;
        private FeedbackSlot chargeBody;
        private GameObject hornCallArea;
        private bool hornCallWasActive;
        private int hornCallSeenCount;
        private FeedbackSlot hornCallBuff;
        private FeedbackSlot frenzy;

        // 띄운 벽 균열(FeedbackDecalFade가 있는 것), 띄운 순서(앞이 가장 오래됨).
        private readonly System.Collections.Generic.List<FeedbackDecalFade> wallCracks =
            new System.Collections.Generic.List<FeedbackDecalFade>();

        /// <summary>남은 표시 인스턴스 수. 테스트용.</summary>
        internal int InstanceCount => instances.Count;

        internal GameObject ChargeScreenInstance => chargeScreen.Instance;
        internal GameObject ChargeBodyInstance => chargeBody.Instance;
        internal GameObject HornCallAreaInstance => hornCallArea;
        internal GameObject HornCallBuffInstance => hornCallBuff.Instance;
        internal GameObject FrenzyInstance => frenzy.Instance;

        /// <summary>지금 보이는(유지 중이거나 사라지는 중인) 벽 균열 수. 테스트용.</summary>
        internal int WallCrackPlayingCount
        {
            get
            {
                var count = 0;
                foreach (var crack in wallCracks)
                {
                    if (crack != null && crack.IsPlaying)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        private Transform BodyAnchor => bodyAnchor != null ? bodyAnchor : transform;

        private Transform WeaponAnchor => IsOtherPlayer && thirdPersonWeaponAnchor != null ? thirdPersonWeaponAnchor : weaponAnchor;

        private bool IsOtherPlayer => locality != null && !locality.IsLocalPlayer;

        private void Awake()
        {
            Initialize();
        }

        /// <summary>
        /// EmberKitDriver를 듣기 시작한다. 이미 스킬 상태가 있으면 바로 붙는다. 두 번째부터는 아무 일도 하지 않는다.
        /// 씬에서는 Awake가 부른다(Awake가 불리지 않는 EditMode 테스트용으로 연다).
        /// </summary>
        internal void Initialize()
        {
            if (driver != null)
            {
                return;
            }

            driver = GetComponent<EmberKitDriver>();
            locality = GetComponent<PlayerLocality>();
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

        private void OnEnable()
        {
            // 꺼져 있는 동안에는 LateUpdate가 돌지 않아 켜짐을 따라가지 못했다. 그 사이 걸린 호령은 걸린 순간을 못 봤으므로
            // 다시 켠 프레임에 그 자리에서 늦게 띄우지 않게 지금 값으로 맞춘다. 걸린 횟수(#234)도 함께 맞춘다.
            hornCallWasActive = kit != null && kit.IsHornCallActive;
            hornCallSeenCount = kit != null ? kit.HornCallApplyCount : 0;
        }

        private void OnDisable()
        {
            ClearAll();
        }

        private void LateUpdate()
        {
            UpdatePersistent();
        }

        /// <summary>
        /// 지속 표시(돌진, 방울 호령 버프, 폭주)를 지금 스킬 상태에 맞추고, 방울 호령이 새로 켜졌으면 범위를 한 번 띄운다.
        /// 씬에서는 LateUpdate가 매 프레임 부른다.
        /// </summary>
        internal void UpdatePersistent()
        {
            var active = this != null && enabled && gameObject.activeInHierarchy && kit != null;
            var charging = active && kit.IsCharging;
            var hornCallNow = kit != null && kit.IsHornCallActive;
            var hornCallOn = active && hornCallNow;
            var hornCallOnSelf = hornCallOn && kit.IsHornCallOnSelf;
            var frenzyOn = active && kit.IsFrenzyActive;

            if (instances.Toggle(ref chargeScreen, charging))
            {
                chargeScreen.Instance = SpawnAttached(chargeScreenPrefab, screenAnchor);
            }

            if (instances.Toggle(ref chargeBody, charging))
            {
                chargeBody.Instance = SpawnAttached(chargeBodyPrefab, BodyAnchor);
                if (chargeBody.Instance != null)
                {
                    var visibility = chargeBody.Instance.GetComponent<OwnZoomVisibility>();
                    if (visibility == null)
                    {
                        visibility = chargeBody.Instance.AddComponent<OwnZoomVisibility>();
                    }

                    visibility.showWhenBodyVisible = chargeBodyShownInOwnThirdPerson;
                }
            }

            // 보이지 않는 동안(active false)에도 켜짐을 따라가 두므로, 다시 보일 때 이미 켜져 있던 호령은 띄우지 않는다.
            // LateUpdate가 돌지 않는 동안(컴포넌트가 꺼짐) 걸린 것은 OnEnable이 맞춘다.
            // 앞 효과가 남아 있는 채로 다시 걸리면 켜짐이 끊기지 않으므로 걸린 횟수도 함께 본다(#234).
            var hornCallCount = kit != null ? kit.HornCallApplyCount : 0;
            if (hornCallOn && (!hornCallWasActive || hornCallCount != hornCallSeenCount))
            {
                ShowHornCallArea();
            }

            hornCallWasActive = hornCallNow;
            hornCallSeenCount = hornCallCount;

            if (instances.Toggle(ref hornCallBuff, hornCallOnSelf))
            {
                hornCallBuff.Instance = SpawnAttached(hornCallBuffPrefab, screenAnchor);
            }

            // 켜져 있는 동안 내 캐릭터인지가 바뀌면(접속하자마자 이미 폭주 중) 보이는 무기로 옮겨 다시 띄운다.
            if (frenzy.Instance != null && frenzy.Instance.transform.parent != WeaponAnchor)
            {
                instances.Toggle(ref frenzy, false);
            }

            if (instances.Toggle(ref frenzy, frenzyOn))
            {
                frenzy.Instance = SpawnAttached(frenzyPrefab, WeaponAnchor);
            }
        }

        private void OnKitChanged(EmberKitDriver changed)
        {
            Detach();
            kit = changed.View;
            if (kit != null)
            {
                kit.ChargePushed += OnChargePushed;
                kit.ChargeWallHit += OnChargeWallHit;
            }

            // 붙기 전에 이미 켜져 있던 호령은 걸린 순간을 못 봤으므로 범위를 띄우지 않는다.
            hornCallWasActive = kit != null && kit.IsHornCallActive;
            hornCallSeenCount = kit != null ? kit.HornCallApplyCount : 0;

            UpdatePersistent();
        }

        private void Detach()
        {
            if (kit != null)
            {
                kit.ChargePushed -= OnChargePushed;
                kit.ChargeWallHit -= OnChargeWallHit;
            }

            kit = null;
            ClearAll();
        }

        private void ClearAll()
        {
            instances.Clear();
            wallCracks.Clear();
            chargeScreen = default;
            chargeBody = default;
            hornCallArea = null;
            hornCallBuff = default;
            frenzy = default;
        }

        private void OnChargePushed(Transform targetTransform)
        {
            if (this == null || !enabled || !gameObject.activeInHierarchy || targetTransform == null)
            {
                return;
            }

            instances.Spawn(pushedPrefab, targetTransform.position, Quaternion.identity, targetTransform, this);
        }

        // 범위를 쓴 자리에 한 번 띄운다. 앞의 것이 아직 보이면 지우고 새로 띄운다(겹쳐 보이지 않게).
        private void ShowHornCallArea()
        {
            instances.Despawn(hornCallArea);
            hornCallArea = instances.Spawn(hornCallAreaPrefab, BodyAnchor.position, Quaternion.identity, null, this);
            FeedbackInstances.SetRadius(hornCallArea, kit.HornCallRadius);
        }

        private void OnChargeWallHit(Vector3 point, Vector3 normal)
        {
            ShowWallCrack(point, normal);
        }

        /// <summary>
        /// 벽 균열을 point에, 면 법선 normal(벽에서 바깥쪽)의 반대쪽으로 투영하게 띄운다. ChargeWallHit마다 부른다(테스트용으로 연다).
        /// </summary>
        internal void ShowWallCrack(Vector3 point, Vector3 normal)
        {
            if (this == null || !enabled || !gameObject.activeInHierarchy || wallCrackPrefab == null
                || !(normal.sqrMagnitude > 1e-6f))
            {
                return;
            }

            // +Z(투영 방향)가 면 안쪽을 보게 한다. 면이 수평이면 위 기준을 바꾼다.
            var up = Mathf.Abs(normal.normalized.y) < 0.99f ? Vector3.up : Vector3.forward;
            var rotation = Quaternion.LookRotation(-normal, up);

            var crack = TakeWallCrack();
            if (crack != null)
            {
                crack.Play(point, rotation);
                return;
            }

            var instance = instances.Spawn(wallCrackPrefab, point, rotation, null, this);
            if (instance.TryGetComponent<FeedbackDecalFade>(out crack))
            {
                wallCracks.Add(crack);
                crack.Play(point, rotation);
            }
        }

        // 다시 쓸 벽 균열: 다 사라져 꺼진 것, 없고 개수가 찼으면 가장 오래된 것. 새로 띄워야 하면 null.
        private FeedbackDecalFade TakeWallCrack()
        {
            wallCracks.RemoveAll(crack => crack == null);
            var index = wallCracks.FindIndex(crack => !crack.IsPlaying);
            if (index < 0 && wallCracks.Count >= Mathf.Max(1, wallCrackMaxCount))
            {
                index = 0;
            }

            if (index < 0)
            {
                return null;
            }

            var taken = wallCracks[index];
            wallCracks.RemoveAt(index);
            wallCracks.Add(taken);
            return taken;
        }

        private GameObject SpawnAttached(GameObject prefab, Transform anchor)
        {
            return anchor != null ? instances.Spawn(prefab, anchor.position, anchor.rotation, anchor, this) : null;
        }
    }
}
