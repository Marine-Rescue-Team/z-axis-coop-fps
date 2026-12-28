using System;
using Game.Core;
using Game.Data;
using UnityEngine;

namespace Game.Runtime
{
    /// <summary>
    /// 맵 물체 하나와 코어 Destructible(파괴 가능한 물체) 하나를 잇는다. 이 오브젝트의 콜라이더(자식 포함)를 맞히면 그 Destructible이 피해 대상이다.
    /// 부서지면(Destructible.Broken) 그 즉시 자기와 자식의 콜라이더와 렌더러를 끈다. 그래서 같은 프레임의 돌진 이동과 사격에 막히지 않는다.
    /// 새 Destructible을 Bind하면 다시 켠다. 새 판마다 MatchRunner가 씬의 모든 DestructibleLink에 ResetNew를 부른다.
    /// 끄고 켜는 콜라이더와 렌더러는 처음 Bind할 때 찾아 둔다(나중에 붙은 표시 프리팹은 건드리지 않는다).
    /// <para>
    /// 재생성(#97): 연결된 물체가 부서지면 재생성 대기(초)를 센다. 다 세면 같은 자리에 체력이 가득 찬 새 Destructible을 Bind한다
    /// (코어 Destructible은 한 번 부서지면 끝인 물체이고, 다시 생기는 것은 새 물체다. 그래서 표시와 돌진은 Bound와 Destructible로 그대로 따라간다).
    /// 그때 이 물체의 콜라이더 자리에 유닛(연결된 UnitLink 아래의 켜진 콜라이더, 트리거 제외)이 겹쳐 있으면 비켜날 때까지 기다린다.
    /// 쓰러진 적·플레이어는 몸 콜라이더가 꺼져 있어(DownedBodyColliders) 막지 않는다.
    /// 시간은 Update(Time.deltaTime)로 흐른다. 판이 끝나도 멈추지 않는다. 다른 Bind(ResetNew 포함)나 Unbind는 기다리던 재생성을 취소한다.
    /// 이미 부서진 물체를 Bind하면 재생성을 세지 않는다(재생성은 연결된 동안 부서졌을 때만).
    /// </para>
    /// <para>
    /// 수치는 definition 에셋(Data/Crates/)에서 읽는다. 비어 있으면 인스펙터의 Max Health와 재생성 대기 DefaultRespawnDelay(5초)를 쓴다.
    /// </para>
    /// <para>
    /// 네트워크(#200, Mirror는 쓰지 않는다). 서버는 위의 규칙을 그대로 돌리고, 클라는 받은 값만 적용한다(BindReplica, ApplyHealth, ApplyBroken).
    /// 클라의 Destructible은 받은 값을 되풀이하는 사본이라 표시와 콜라이더는 혼자 할 때와 같은 길로 바뀐다. 재생성은 세지 않는다.
    /// 다시 나타날 때 내 화면에서 유닛이 겹쳐 있으면(서버가 보는 자리는 지연만큼 다르다) 비켜난 뒤에 콜라이더를 켠다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DestructibleLink : MonoBehaviour, IDamageableSource
    {
        /// <summary>definition 에셋이 없을 때의 재생성 대기, 초. 기획서 v0.9.1의 5초(임시).</summary>
        public const float DefaultRespawnDelay = 5f;

        private static readonly Collider[] OverlapResults = new Collider[32];

        [Tooltip("이 물체의 종류(체력, 재생성 대기). Data/Crates/의 WoodenCrate나 GiftCrate. 비우면 아래 Max Health와 재생성 대기 5초를 쓴다.")]
        [SerializeField] private DestructibleDefinitionAsset definition;

        [Tooltip("Definition이 비어 있을 때만 쓰는 최대 체력.")]
        [SerializeField, Min(1)] private int maxHealth = 50;

        private Collider[] colliders;
        private Renderer[] renderers;
        private bool respawnPending;
        private float respawnRemaining;
        private bool collidersOff;

        // 클라 쪽: 서버의 값을 받는 물체인지, 서버가 마지막으로 알린 체력, 콜라이더를 켜려고 자리가 비기를 기다리는 중인지.
        private bool isReplica;
        private int receivedHealth;
        private bool collidersPending;

        /// <summary>연결된 물체. 연결 전·해제 후 null.</summary>
        public Destructible Destructible { get; private set; }

        /// <summary>표시 코드(피드백)가 보는 연결된 물체의 사건. 연결 전·해제 후 null. Bind마다 새로 만들어진다(Bound 전에).</summary>
        public IDestructibleView View { get; private set; }

        /// <summary>피해 대상. 연결된 물체와 같다.</summary>
        public IDamageable Damageable => Destructible;

        /// <summary>부서져서 재생성을 기다리는 중인지. 자리가 막혀 기다리는 동안도 true.</summary>
        public bool IsRespawnPending => respawnPending;

        /// <summary>재생성까지 남은 초. 기다리지 않으면 0. 0인데 IsRespawnPending이면 자리가 비기를 기다리는 중이다.</summary>
        public float RespawnRemaining => respawnPending ? Mathf.Max(0f, respawnRemaining) : 0f;

        /// <summary>Bind 직후. 표시(DestructibleFeedback)가 이걸 듣고 새 물체에 붙는다. 재생성도 Bind라 이 이벤트가 온다.</summary>
        public event Action<DestructibleLink> Bound;

        /// <summary>Unbind 직후. 연결돼 있었을 때만 올린다. 듣는 쪽은 이미 Destructible이 null인 상태를 본다.</summary>
        public event Action<DestructibleLink> Unbound;

        /// <summary>
        /// 자리 확인을 바꿔 끼운다. 테스트용. null이면 물리 겹침으로 확인한다(IsOccupiedByUnit).
        /// </summary>
        internal Func<DestructibleLink, bool> OccupancyOverride { get; set; }

        /// <summary>
        /// 연결한다. 이미 다른 물체에 연결돼 있으면 바꾼다(이때 Unbound는 올리지 않고 Bound만 올린다).
        /// 콜라이더와 렌더러는 새 물체가 부서지지 않았으면 켜고, 이미 부서졌으면 끈다. 기다리던 재생성은 취소한다.
        /// </summary>
        public void Bind(Destructible destructible)
        {
            if (destructible == null)
            {
                throw new ArgumentNullException(nameof(destructible));
            }

            Release();
            Destructible = destructible;
            View = new CoreDestructibleView(destructible);
            destructible.Broken += OnBroken;
            SetPartsEnabled(!destructible.IsBroken);
            Bound?.Invoke(this);
        }

        /// <summary>종류 데이터(없으면 인스펙터의 최대 체력)로 체력이 가득 찬 새 Destructible을 만들어 Bind한다(새 판에서 되살리기).</summary>
        public void ResetNew()
        {
            Bind(CurrentDefinition().CreateDestructible());
        }

        /// <summary>연결을 푼다. 콜라이더와 렌더러는 다시 켠다. 기다리던 재생성은 취소한다. 연결돼 있지 않으면 아무 일도 하지 않는다.</summary>
        public void Unbind()
        {
            if (!Release())
            {
                return;
            }

            SetPartsEnabled(true);
            Unbound?.Invoke(this);
        }

        // ---- 클라 쪽(#200) ----

        /// <summary>서버의 물체가 새로 생겼거나(새 판, 재생성) 접속해서 처음 받았다. 이미 부서진 물체면 부서지는 표시 없이 꺼진 채로 둔다.</summary>
        public void BindReplica(int serverMaxHealth, int health)
        {
            isReplica = true;
            receivedHealth = health;
            var copy = new Destructible(serverMaxHealth);
            copy.TakeDamage(new DamageInfo(serverMaxHealth - health, DamageKind.NormalAttack));
            Bind(copy);
        }

        /// <summary>서버의 물체가 피해를 받아 체력이 health가 됐다.</summary>
        public void ApplyHealth(int health)
        {
            if (isReplica)
            {
                receivedHealth = health;
                Destructible.TakeDamage(new DamageInfo(Destructible.CurrentHealth - health, DamageKind.NormalAttack));
            }
        }

        /// <summary>서버의 물체가 부서졌다. 내 화면에서 이미 부서졌으면(PredictBreak, 피해) 표시를 다시 내지 않는다.</summary>
        public void ApplyBroken()
        {
            if (isReplica)
            {
                receivedHealth = 0;
                Destructible.Break();
            }
        }

        /// <summary>내 돌진이 닿았다. 서버의 답을 기다리지 않고 내 화면에서 먼저 부순다. 서버의 물체면 아무 일도 하지 않는다.</summary>
        public void PredictBreak()
        {
            if (isReplica)
            {
                Destructible.Break();
            }
        }

        /// <summary>서버가 내 돌진의 보고를 처리했다. 받아들였으면 부서진 것을 이미 받았다. 아니면 내 화면에서 먼저 부순 것을 되돌린다.</summary>
        public void SettlePrediction()
        {
            if (isReplica && Destructible.IsBroken && receivedHealth > 0)
            {
                BindReplica(Destructible.MaxHealth, receivedHealth);
            }
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>
        /// 재생성 대기를 deltaTime초 흘린다. 다 셌고 자리가 비어 있으면 그 자리에서 새 물체로 다시 생긴다(ResetNew).
        /// 씬에서는 Update가 부른다(Update가 불리지 않는 EditMode 테스트용으로 연다).
        /// </summary>
        internal void Tick(float deltaTime)
        {
            if (collidersPending && !IsOccupied())
            {
                collidersPending = false;
                SetCollidersEnabled(true);
            }

            if (!respawnPending)
            {
                return;
            }

            respawnRemaining -= deltaTime;
            if (respawnRemaining > 0f)
            {
                return;
            }

            if (IsOccupied())
            {
                return;
            }

            ResetNew();
        }

        private bool IsOccupied()
        {
            return OccupancyOverride != null ? OccupancyOverride(this) : IsOccupiedByUnit();
        }

        /// <summary>
        /// 이 물체의 콜라이더(꺼져 있어도 모양대로) 자리에 유닛이 겹쳐 있는지. 유닛은 연결된 UnitLink 아래의 켜진 콜라이더다(트리거 제외).
        /// 박스, 구, 캡슐 콜라이더는 모양대로, 그 밖의 콜라이더는 메시 경계 상자로 본다.
        /// </summary>
        internal bool IsOccupiedByUnit()
        {
            CacheParts();
            foreach (var part in colliders)
            {
                if (part == null || part.isTrigger)
                {
                    continue;
                }

                var count = OverlapPart(part);
                var occupied = false;
                for (var i = 0; i < count && !occupied; i++)
                {
                    var hit = OverlapResults[i];
                    if (hit == null || hit.transform.IsChildOf(transform))
                    {
                        continue;
                    }

                    var unitLink = hit.GetComponentInParent<UnitLink>();
                    occupied = unitLink != null && unitLink.Unit != null;
                }

                // 정적 버퍼가 콜라이더를 붙잡아 두지 않게 비운다.
                Array.Clear(OverlapResults, 0, count);
                if (occupied)
                {
                    return true;
                }
            }

            return false;
        }

        private static int OverlapPart(Collider part)
        {
            const int layers = Physics.AllLayers;
            const QueryTriggerInteraction triggers = QueryTriggerInteraction.Ignore;
            var partTransform = part.transform;
            var scale = partTransform.lossyScale;
            var absScale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            switch (part)
            {
                case BoxCollider box:
                    return Physics.OverlapBoxNonAlloc(partTransform.TransformPoint(box.center),
                        Vector3.Scale(box.size, absScale) * 0.5f, OverlapResults, partTransform.rotation, layers,
                        triggers);
                case SphereCollider sphere:
                    return Physics.OverlapSphereNonAlloc(partTransform.TransformPoint(sphere.center),
                        sphere.radius * Mathf.Max(absScale.x, Mathf.Max(absScale.y, absScale.z)), OverlapResults,
                        layers, triggers);
                case CapsuleCollider capsule:
                {
                    var axis = capsule.direction == 0 ? Vector3.right
                        : capsule.direction == 1 ? Vector3.up : Vector3.forward;
                    var axisScale = capsule.direction == 0 ? absScale.x
                        : capsule.direction == 1 ? absScale.y : absScale.z;
                    var radiusScale = capsule.direction == 0 ? Mathf.Max(absScale.y, absScale.z)
                        : capsule.direction == 1 ? Mathf.Max(absScale.x, absScale.z)
                        : Mathf.Max(absScale.x, absScale.y);
                    var radius = capsule.radius * radiusScale;
                    var half = Mathf.Max(0f, capsule.height * axisScale * 0.5f - radius);
                    var center = partTransform.TransformPoint(capsule.center);
                    var worldAxis = partTransform.rotation * axis;
                    return Physics.OverlapCapsuleNonAlloc(center - worldAxis * half, center + worldAxis * half,
                        radius, OverlapResults, layers, triggers);
                }
                case MeshCollider mesh when mesh.sharedMesh != null:
                {
                    var bounds = mesh.sharedMesh.bounds;
                    return Physics.OverlapBoxNonAlloc(partTransform.TransformPoint(bounds.center),
                        Vector3.Scale(bounds.extents, absScale), OverlapResults, partTransform.rotation, layers,
                        triggers);
                }
                default:
                    return 0;
            }
        }

        private DestructibleDefinition CurrentDefinition()
        {
            return definition != null
                ? definition.ToDefinition()
                : new DestructibleDefinition(maxHealth, DefaultRespawnDelay);
        }

        // 연결을 풀기만 하고 알리지 않는다. 기다리던 재생성도 취소한다. 연결돼 있었으면 true.
        private bool Release()
        {
            respawnPending = false;
            respawnRemaining = 0f;
            if (Destructible == null)
            {
                return false;
            }

            Destructible.Broken -= OnBroken;
            Destructible = null;
            View = null;
            return true;
        }

        private void OnBroken(Destructible broken)
        {
            SetPartsEnabled(false);
            if (isReplica)
            {
                return;
            }

            respawnPending = true;
            respawnRemaining = CurrentDefinition().RespawnDelay;
        }

        private void CacheParts()
        {
            if (colliders == null)
            {
                colliders = GetComponentsInChildren<Collider>(true);
                renderers = GetComponentsInChildren<Renderer>(true);
            }
        }

        private void SetPartsEnabled(bool enabledNow)
        {
            CacheParts();
            collidersPending = isReplica && enabledNow && collidersOff && IsOccupied();
            SetCollidersEnabled(enabledNow && !collidersPending);
            foreach (var part in renderers)
            {
                if (part != null)
                {
                    part.enabled = enabledNow;
                }
            }
        }

        private void SetCollidersEnabled(bool enabledNow)
        {
            collidersOff = !enabledNow;
            foreach (var part in colliders)
            {
                if (part != null)
                {
                    part.enabled = enabledNow;
                }
            }
        }

        private void OnDestroy()
        {
            Release();
        }
    }
}
