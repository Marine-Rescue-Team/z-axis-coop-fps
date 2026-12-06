using System.Collections.Generic;
using Game.Core;
using Game.Data;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Dev.EmberSkills
{
    /// <summary>
    /// 엠버 스킬 시험 씬(#28). 씬에는 이 컴포넌트 하나만 두고, 카메라, 바닥, 빛, 표적, 아군은 실행할 때 만든다.
    /// 마우스 왼쪽을 누르고 있으면 연사, R 재장전, 2 방울 호령, Q 붉은 코 폭주.
    /// 개발용: G 게이지 가득, F 아군을 반경 안/밖으로 옮기기, K 아군 쓰러뜨리기/되살리기, B 엠버 쓰러뜨리기/되살리기.
    /// 판정(레이캐스트)은 여기서, 쏠 수 있는지와 피해량, 게이지, 스킬 효과는 Game.Core가 정한다.
    /// 이동(#24)이 없어 이동 속도 배율은 화면에 보여 주기만 한다.
    /// </summary>
    public class EmberSkillsBootstrap : MonoBehaviour
    {
        [SerializeField] private AttackDefinitionAsset rifle;
        [SerializeField] private EmberKitAsset emberKit;

        [Tooltip("레이캐스트 최대 거리, m. 사거리보다 길게 둬서 사거리 밖 명중도 코어가 거르게 한다.")]
        [SerializeField] private float rayLength = 200f;

        private static readonly Vector3 CameraPosition = new Vector3(0f, 1.6f, -10f);
        private static readonly Vector3 AllyNearPosition = new Vector3(-3f, 1f, -6f);
        private static readonly Vector3 AllyFarPosition = new Vector3(-12f, 1f, 10f);

        private readonly UnitRegistry registry = new UnitRegistry();
        private readonly List<Hero> heroes = new List<Hero>();
        private readonly List<EmberSkillsTarget> targets = new List<EmberSkillsTarget>();
        private Camera viewCamera;
        private EmberKit kit;
        private Hero ember;
        private Hero ally;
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

            var emberUnit = registry.Create(playerDefinition, Team.Player, ToNumerics(CameraPosition));
            kit = new EmberKit(registry, emberUnit, rifleDefinition, kitDefinition, () => heroes);
            ember = kit.Hero;
            heroes.Add(ember);

            var allyUnit = registry.Create(playerDefinition, Team.Player, ToNumerics(AllyNearPosition));
            var allyGauge = new UltimateGauge(registry, allyUnit, 1);
            ally = new Hero(allyUnit, new Attack(allyUnit, rifleDefinition), allyGauge,
                new AbilitySet(allyUnit, allyGauge, null, null, null, 0f));
            heroes.Add(ally);

            CreateCamera();
            CreateLight();
            CreateFloor();
            allyView = CreateBody(PrimitiveType.Capsule, "Ally", AllyNearPosition, allyUnit,
                new Color(0.25f, 0.55f, 0.95f));

            // 쓰러지면 3초 뒤 제자리에서 되살아나는 적 표적.
            var targetDefinition = new UnitDefinition(100, removeOnDowned: false, autoRevive: true,
                autoReviveDelay: 3f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            CreateTarget(targetDefinition, new Vector3(-3f, 1f, 5f));
            CreateTarget(targetDefinition, new Vector3(0f, 1f, 15f));
            CreateTarget(targetDefinition, new Vector3(4f, 1f, 30f));
        }

        private void Update()
        {
            var deltaTime = Time.deltaTime;
            registry.Tick(deltaTime);
            ember.Abilities.Tick(deltaTime);
            ember.Attack.Tick(deltaTime);
            ally.Attack.Tick(deltaTime);

            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                HandleKeys(keyboard);
            }

            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.isPressed && ember.Attack.TryFire())
            {
                Shoot(mouse.position.ReadValue());
            }
        }

        private void HandleKeys(Keyboard keyboard)
        {
            if (keyboard.rKey.wasPressedThisFrame)
            {
                ember.Attack.StartReload();
            }

            if (keyboard.digit2Key.wasPressedThisFrame)
            {
                lastResult = "Horn call: " + (ember.Abilities.TryUse(AbilitySlot.Skill2) ? "used" : "blocked");
            }

            if (keyboard.qKey.wasPressedThisFrame)
            {
                lastResult = "Frenzy: " + (ember.Abilities.TryUse(AbilitySlot.Ultimate) ? "used" : "blocked");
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
            var ray = viewCamera.ScreenPointToRay(screenPosition);
            if (!Physics.Raycast(ray, out var hit, rayLength))
            {
                lastResult = "miss";
                return;
            }

            var target = hit.collider.GetComponent<EmberSkillsTarget>();
            if (target == null || target.Unit == null)
            {
                lastResult = "miss (" + hit.collider.name + ")";
                return;
            }

            var result = ember.Attack.ApplyHit(target.Unit, hit.distance);
            lastResult = result + " " + target.name + " at " + hit.distance.ToString("0.0") + "m";
        }

        private void OnGUI()
        {
            if (kit == null)
            {
                return;
            }

            var abilities = ember.Abilities;
            GUILayout.BeginArea(new Rect(10f, 10f, 520f, 560f), GUI.skin.box);
            GUILayout.Label("Hold LMB: fire   R: reload   2: horn call   Q: frenzy");
            GUILayout.Label("Dev: G fill gauge   F ally near/far   K ally down/up   B ember down/up");
            GUILayout.Label("Gauge: " + ember.Gauge.Current + " / " + ember.Gauge.Max
                            + (ember.Gauge.ChargeBlocked ? "   (blocked)" : string.Empty));
            GUILayout.Label("Shared gap: " + abilities.SharedGapRemaining.ToString("0.00") + " / "
                            + abilities.SharedGap.ToString("0.00"));
            AbilityLabel("Horn call (2)", abilities, AbilitySlot.Skill2);
            AbilityLabel("Frenzy (Q)", abilities, AbilitySlot.Ultimate);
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
            cameraObject.transform.SetPositionAndRotation(CameraPosition, Quaternion.identity);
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
            floor.transform.position = new Vector3(0f, 0f, 20f);
        }

        private void CreateTarget(UnitDefinition definition, Vector3 position)
        {
            var unit = registry.Create(definition, Team.Enemy, ToNumerics(position));
            var target = CreateBody(PrimitiveType.Cube, "Target" + (targets.Count + 1), position, unit,
                new Color(0.85f, 0.25f, 0.2f));
            target.transform.localScale = new Vector3(1f, 2f, 1f);
            targets.Add(target);
        }

        private static EmberSkillsTarget CreateBody(PrimitiveType shape, string objectName, Vector3 position,
            Unit unit, Color color)
        {
            var body = GameObject.CreatePrimitive(shape);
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
