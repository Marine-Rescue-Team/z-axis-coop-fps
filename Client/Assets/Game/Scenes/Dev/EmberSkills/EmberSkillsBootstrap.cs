using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Dev.EmberSkills
{
    /// <summary>
    /// 엠버 스킬 시험 씬(#28). 씬에는 이 컴포넌트 하나만 두고, 카메라, 바닥, 빛, 엠버, 표적, 아군은 실행할 때 만든다.
    /// WASD 이동(월드 기준, W = +Z), 마우스 왼쪽을 누르고 있으면 연사, R 재장전,
    /// Left Shift 뿔 들이받기(카메라 정면), E 방울 호령, Q 붉은 코 폭주.
    /// 개발용: G 게이지 가득, F 아군을 반경 안/밖으로 옮기기, K 아군 쓰러뜨리기/되살리기, B 엠버 쓰러뜨리기/되살리기.
    /// 엠버와 적 표적은 UnitMotorDriver(CharacterController)로 움직인다. 아군은 움직이지 않는다.
    /// 스킬 시간은 EmberKitDriver가 흘린다. 이 부트스트랩은 kit.Tick을 부르지 않는다.
    /// 임시 위치 동기화: 매 LateUpdate 오브젝트 위치를 Unit.Position에 옮긴다(나중에 UnitLink가 맡는다).
    /// </summary>
    public class EmberSkillsBootstrap : MonoBehaviour
    {
        [SerializeField] private AttackDefinitionAsset rifle;
        [SerializeField] private EmberKitAsset emberKit;

        [Tooltip("레이캐스트 최대 거리, m. 사거리보다 길게 둬서 사거리 밖 명중도 코어가 거르게 한다.")]
        [SerializeField] private float rayLength = 200f;

        private readonly RaycastHit[] shotHits = new RaycastHit[16];

        private const int IgnoreRaycastLayer = 2;
        private static readonly Vector3 EmberStartPosition = new Vector3(0f, 1f, -10f);
        private static readonly Vector3 CameraOffset = new Vector3(0f, 3f, -6f);
        private static readonly Vector3 AllyNearPosition = new Vector3(-3f, 1f, -7f);
        private static readonly Vector3 AllyFarPosition = new Vector3(-12f, 1f, 15f);

        private readonly UnitRegistry registry = new UnitRegistry();
        private readonly List<Hero> heroes = new List<Hero>();
        private readonly List<EmberSkillsTarget> targets = new List<EmberSkillsTarget>();
        private Camera viewCamera;
        private EmberKit kit;
        private Hero ember;
        private Hero ally;
        private GameObject emberObject;
        private UnitMotorDriver emberMotor;
        private EmberKitDriver kitDriver;
        private EmberSkillsTarget allyView;
        private bool allyFar;
        private string lastResult = "-";

        private void Start()
        {
            if (rifle == null || emberKit == null)
            {
                Debug.LogError("EmberSkillsBootstrap: rifle 또는 emberKit 에셋이 비어 있다.", this);
                enabled = false;
                return;
            }

            AttackDefinition rifleDefinition;
            EmberKitDefinition kitDefinition;
            try
            {
                rifleDefinition = rifle.ToDefinition();
                kitDefinition = emberKit.ToDefinition();
            }
            catch (System.ArgumentException exception)
            {
                Debug.LogError("EmberSkillsBootstrap: 에셋 값이 범위를 벗어났다. " + exception.Message, this);
                enabled = false;
                return;
            }

            var playerDefinition = new UnitDefinition(250, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);

            CreateLight();
            CreateFloor();

            var emberUnit = registry.Create(playerDefinition, Team.Player, ToNumerics(EmberStartPosition));
            kit = new EmberKit(registry, emberUnit, rifleDefinition, kitDefinition, () => heroes);
            ember = kit.Hero;
            heroes.Add(ember);
            var emberView = CreateBody("Ember", EmberStartPosition, emberUnit, new Color(0.75f, 0.45f, 0.2f));
            emberObject = emberView.gameObject;
            emberObject.layer = IgnoreRaycastLayer; // 카메라에서 쏜 레이가 자기 몸에 막히지 않게 한다.
            emberMotor = AddMotor(emberObject, emberUnit);
            kitDriver = emberObject.AddComponent<EmberKitDriver>();
            kitDriver.Bind(kit, emberMotor);

            var allyUnit = registry.Create(playerDefinition, Team.Player, ToNumerics(AllyNearPosition));
            var allyGauge = new UltimateGauge(registry, allyUnit, 1);
            ally = new Hero(allyUnit, new Attack(allyUnit, rifleDefinition), allyGauge,
                new AbilitySet(allyUnit, allyGauge, null, null, null, 0f));
            heroes.Add(ally);
            allyView = CreateBody("Ally", AllyNearPosition, allyUnit, new Color(0.25f, 0.55f, 0.95f));

            // 쓰러지면 3초 뒤 제자리에서 되살아나는 적 표적. 밀려날 수 있게 이동을 붙인다.
            var targetDefinition = new UnitDefinition(100, removeOnDowned: false, autoRevive: true,
                autoReviveDelay: 3f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            CreateTarget(targetDefinition, new Vector3(-3f, 1f, 0f));
            CreateTarget(targetDefinition, new Vector3(0f, 1f, -4f));
            CreateTarget(targetDefinition, new Vector3(4f, 1f, 10f));

            CreateCamera();
        }

        private void Update()
        {
            var deltaTime = Time.deltaTime;
            registry.Tick(deltaTime);
            ember.Attack.Tick(deltaTime);
            ally.Attack.Tick(deltaTime);

            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                HandleKeys(keyboard);
            }
            else
            {
                emberMotor.SetIntent(MoveIntent.None);
            }

            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.isPressed && ember.Attack.TryFire())
            {
                Shoot(mouse.position.ReadValue());
            }
        }

        private void LateUpdate()
        {
            if (kit == null)
            {
                return;
            }

            // 임시 위치 동기화. 판정(돌진, 호령 반경)은 Unit.Position으로 한다.
            ember.Unit.Position = ToNumerics(emberObject.transform.position);
            foreach (var target in targets)
            {
                target.Unit.Position = ToNumerics(target.transform.position);
            }

            viewCamera.transform.position = emberObject.transform.position + CameraOffset;
        }

        private void HandleKeys(Keyboard keyboard)
        {
            var x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
            var z = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
            emberMotor.SetIntent(new MoveIntent(new System.Numerics.Vector3(x, 0f, z), keyboard.spaceKey.isPressed));

            if (keyboard.rKey.wasPressedThisFrame)
            {
                ember.Attack.StartReload();
            }

            if (keyboard.leftShiftKey.wasPressedThisFrame)
            {
                lastResult = "Charge: " + (kitDriver.UseSkill1(viewCamera.transform.forward) ? "used" : "blocked");
            }

            if (keyboard.eKey.wasPressedThisFrame)
            {
                lastResult = "Horn call: " + (kitDriver.UseSkill2() ? "used" : "blocked");
            }

            if (keyboard.qKey.wasPressedThisFrame)
            {
                lastResult = "Frenzy: " + (kitDriver.UseUltimate() ? "used" : "blocked");
            }

            if (keyboard.gKey.wasPressedThisFrame)
            {
                // 일반 공격 피해로 치고 게이지에 넣는다. 폭주 중에는 막혀서 차지 않는다.
                ember.Gauge.Charge(new DamageInfo(ember.Gauge.Max, DamageKind.NormalAttack, ember.Unit));
            }

            if (keyboard.fKey.wasPressedThisFrame)
            {
                allyFar = !allyFar;
                var position = allyFar ? AllyFarPosition : AllyNearPosition;
                ally.Unit.Position = ToNumerics(position);
                allyView.transform.position = position;
            }

            if (keyboard.kKey.wasPressedThisFrame)
            {
                ToggleDowned(ally.Unit);
            }

            if (keyboard.bKey.wasPressedThisFrame)
            {
                ToggleDowned(ember.Unit);
            }
        }

        private static void ToggleDowned(Unit unit)
        {
            if (unit.State == UnitLifeState.Alive)
            {
                unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.TerrainDevice));
            }
            else
            {
                unit.Revive(unit.Position, unit.MaxHealth);
            }
        }

        private void Shoot(Vector2 screenPosition)
        {
            // 플레이어 무기와 같은 판정(유닛의 몸은 선언된 캡슐, #237).
            var ray = viewCamera.ScreenPointToRay(screenPosition);
            if (!PlayerWeapon.FindHit(ray, rayLength, Physics.DefaultRaycastLayers, emberObject.transform, shotHits,
                    out var hitCollider, out var hitPoint, out _))
            {
                lastResult = "miss";
                return;
            }

            var target = hitCollider.GetComponent<EmberSkillsTarget>();
            if (target == null || target.Unit == null)
            {
                lastResult = "miss (" + hitCollider.name + ")";
                return;
            }

            // 사거리는 카메라가 아니라 엠버에서 잰다.
            var distance = Vector3.Distance(emberObject.transform.position, hitPoint);
            var result = ember.Attack.ApplyHit(target.Unit, distance);
            lastResult = result + " " + target.name + " at " + distance.ToString("0.0") + "m";
        }

        private void OnGUI()
        {
            if (kit == null)
            {
                return;
            }

            var abilities = ember.Abilities;
            GUILayout.BeginArea(new Rect(10f, 10f, 560f, 640f), GUI.skin.box);
            GUILayout.Label("WASD: move   Hold LMB: fire   R: reload   LShift: charge   E: horn call   Q: frenzy");
            GUILayout.Label("Dev: G fill gauge   F ally near/far   K ally down/up   B ember down/up");
            GUILayout.Label("Gauge: " + ember.Gauge.Current + " / " + ember.Gauge.Max
                            + (ember.Gauge.ChargeBlocked ? "   (blocked)" : string.Empty));
            GUILayout.Label("Shared gap: " + abilities.SharedGapRemaining.ToString("0.00") + " / "
                            + abilities.SharedGap.ToString("0.00"));
            AbilityLabel("Charge (LShift)", abilities, AbilitySlot.Skill1);
            AbilityLabel("Horn call (E)", abilities, AbilitySlot.Skill2);
            AbilityLabel("Frenzy (Q)", abilities, AbilitySlot.Ultimate);
            GUILayout.Label("Charging: " + (kit.IsCharging ? "YES" : "no")
                            + "   direction (" + kit.ChargeDirection.X.ToString("0.00") + ", "
                            + kit.ChargeDirection.Z.ToString("0.00") + ")");
            GUILayout.Label("Ember move: hero x" + ember.MoveSpeedMultiplier.ToString("0.00")
                            + "   effective x" + kit.EffectiveMoveSpeedMultiplier.ToString("0.00")
                            + "   motor x" + emberMotor.SpeedMultiplier.ToString("0.00"));
            GUILayout.Label("Horn call targets: " + kit.HornCallTargets.Count);
            GUILayout.Space(6f);
            HeroLabel("Ember", ember);
            HeroLabel("Ally (" + (allyFar ? "far" : "near") + ")", ally);
            GUILayout.Space(6f);
            GUILayout.Label("Last: " + lastResult);
            foreach (var target in targets)
            {
                var unit = target.Unit;
                GUILayout.Label(target.name + "  HP " + unit.CurrentHealth + " / " + unit.MaxHealth
                                + (unit.State == UnitLifeState.Downed ? "  DOWNED" : string.Empty));
            }

            GUILayout.EndArea();
        }

        private static void AbilityLabel(string label, AbilitySet abilities, AbilitySlot slot)
        {
            var ability = abilities.Get(slot);
            GUILayout.Label(label + ": " + (abilities.CanUse(slot) ? "READY" : "-")
                            + "   active " + ability.ActiveRemaining.ToString("0.0")
                            + "   cooldown " + ability.CooldownRemaining.ToString("0.0"));
        }

        private static void HeroLabel(string label, Hero hero)
        {
            var attack = hero.Attack;
            GUILayout.Label(label + "  HP " + hero.Unit.CurrentHealth + " / " + hero.Unit.MaxHealth
                            + (hero.Unit.State == UnitLifeState.Downed ? "  DOWNED" : string.Empty)
                            + "   Ammo " + attack.Ammo + " / " + attack.Definition.MagazineSize
                            + (attack.IsReloading ? " RELOADING" : string.Empty));
            GUILayout.Label("   damage x" + attack.DamageMultiplier.ToString("0.00")
                            + "   fire rate x" + attack.FireRateMultiplier.ToString("0.00")
                            + "   reload x" + attack.ReloadSpeedMultiplier.ToString("0.00")
                            + "   move x" + hero.MoveSpeedMultiplier.ToString("0.00"));
        }

        private void CreateCamera()
        {
            var cameraObject = new GameObject("Camera") { tag = "MainCamera" };
            cameraObject.transform.SetPositionAndRotation(EmberStartPosition + CameraOffset,
                Quaternion.Euler(15f, 0f, 0f));
            viewCamera = cameraObject.AddComponent<Camera>();
            viewCamera.farClipPlane = 300f;
        }

        private static void CreateLight()
        {
            var lightObject = new GameObject("Light");
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var directional = lightObject.AddComponent<Light>();
            directional.type = LightType.Directional;
        }

        private static void CreateFloor()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            floor.transform.localScale = new Vector3(10f, 1f, 10f);
            floor.transform.position = new Vector3(0f, 0f, 10f);
        }

        private void CreateTarget(UnitDefinition definition, Vector3 position)
        {
            var unit = registry.Create(definition, Team.Enemy, ToNumerics(position));
            var target = CreateBody("Target" + (targets.Count + 1), position, unit, new Color(0.85f, 0.25f, 0.2f));
            AddMotor(target.gameObject, unit);

            // 돌진의 밀어내기(공용 Knockback)가 유닛의 오브젝트를 UnitLink로 찾는다.
            target.gameObject.AddComponent<UnitLink>().Bind(unit);
            targets.Add(target);
        }

        private UnitMotorDriver AddMotor(GameObject body, Unit unit)
        {
            // 캡슐 기본 콜라이더 대신 CharacterController(RequireComponent로 함께 붙는다)를 콜라이더로 쓴다.
            var capsuleCollider = body.GetComponent<CapsuleCollider>();
            if (capsuleCollider != null)
            {
                DestroyImmediate(capsuleCollider);
            }

            var motor = body.AddComponent<UnitMotorDriver>();
            motor.Initialize(unit.Definition.Movement);
            return motor;
        }

        private static EmberSkillsTarget CreateBody(string objectName, Vector3 position, Unit unit, Color color)
        {
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = objectName;
            body.transform.position = position;
            var target = body.AddComponent<EmberSkillsTarget>();
            target.Bind(unit, color);
            return target;
        }

        private static System.Numerics.Vector3 ToNumerics(Vector3 value)
        {
            return new System.Numerics.Vector3(value.x, value.y, value.z);
        }
    }
}
