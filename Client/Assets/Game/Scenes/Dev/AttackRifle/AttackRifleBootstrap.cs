using System.Collections.Generic;
using Game.Core;
using Game.Data;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Dev.AttackRifle
{
    /// <summary>
    /// 돌격소총 시험 씬(#26). 씬에는 이 컴포넌트 하나만 두고, 카메라, 바닥, 빛, 표적은 실행할 때 만든다.
    /// 마우스 왼쪽을 누르고 있으면 연사하고, 마우스 위치로 레이캐스트해서 맞은 표적에 피해를 준다. R은 재장전.
    /// 판정(레이캐스트)은 여기서, 쏠 수 있는지와 피해량은 Game.Core의 Attack이 정한다.
    /// </summary>
    public class AttackRifleBootstrap : MonoBehaviour
    {
        [SerializeField] private AttackDefinitionAsset rifle;

        [Tooltip("레이캐스트 최대 거리, m. 사거리보다 길게 둬서 사거리 밖 명중도 코어가 거르게 한다.")]
        [SerializeField] private float rayLength = 200f;

        private static readonly Vector3 CameraPosition = new Vector3(0f, 1.6f, -10f);

        private readonly UnitRegistry registry = new UnitRegistry();
        private readonly List<AttackRifleTarget> targets = new List<AttackRifleTarget>();
        private Camera viewCamera;
        private Attack attack;
        private string lastResult = "-";
        private int shotCount;

        private void Start()
        {
            if (rifle == null)
            {
                Debug.LogError("AttackRifleBootstrap: rifle(AttackDefinitionAsset)이 비어 있다.", this);
                enabled = false;
                return;
            }

            AttackDefinition rifleDefinition;
            try
            {
                rifleDefinition = rifle.ToDefinition();
            }
            catch (System.ArgumentException exception)
            {
                Debug.LogError("AttackRifleBootstrap: rifle 값이 범위를 벗어났다. " + exception.Message, this);
                enabled = false;
                return;
            }

            var playerDefinition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            var ember = registry.Create(playerDefinition, Team.Player, ToNumerics(CameraPosition));
            attack = new Attack(ember, rifleDefinition);

            CreateCamera();
            CreateLight();
            CreateFloor();

            // 쓰러지면 3초 뒤 제자리에서 되살아나는 적 표적. 마지막 하나는 사거리(60m) 밖에 둔다.
            var targetDefinition = new UnitDefinition(100, removeOnDowned: false, autoRevive: true,
                autoReviveDelay: 3f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            CreateTarget(targetDefinition, new Vector3(-3f, 1f, 5f));
            CreateTarget(targetDefinition, new Vector3(0f, 1f, 15f));
            CreateTarget(targetDefinition, new Vector3(4f, 1f, 30f));
            CreateTarget(targetDefinition, new Vector3(0f, 3f, 70f));
        }

        private void Update()
        {
            var deltaTime = Time.deltaTime;
            registry.Tick(deltaTime);
            attack.Tick(deltaTime);

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
            {
                attack.StartReload();
            }

            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.isPressed && attack.TryFire())
            {
                shotCount++;
                Shoot(mouse.position.ReadValue());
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

            var target = hit.collider.GetComponent<AttackRifleTarget>();
            if (target == null || target.Unit == null)
            {
                lastResult = "miss (" + hit.collider.name + ")";
                return;
            }

            var result = attack.ApplyHit(target.Unit, hit.distance);
            lastResult = result + " " + target.name + " at " + hit.distance.ToString("0.0") + "m";
        }

        private void OnGUI()
        {
            if (attack == null)
            {
                return;
            }

            GUILayout.BeginArea(new Rect(10f, 10f, 420f, 400f), GUI.skin.box);
            GUILayout.Label("Hold LMB: fire   R: reload");
            GUILayout.Label("Ammo: " + attack.Ammo + " / " + attack.Definition.MagazineSize
                            + (attack.IsReloading ? "   RELOADING" : string.Empty));
            GUILayout.Label("Shots: " + shotCount + "   Last hit: " + lastResult);
            foreach (var target in targets)
            {
                var unit = target.Unit;
                GUILayout.Label(target.name + "  HP " + unit.CurrentHealth + " / " + unit.MaxHealth
                                + (unit.State == UnitLifeState.Downed ? "  DOWNED" : string.Empty));
            }

            GUILayout.EndArea();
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
            floor.transform.position = new Vector3(0f, 0f, 30f);
        }

        private void CreateTarget(UnitDefinition definition, Vector3 position)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Target" + (targets.Count + 1);
            cube.transform.position = position;
            cube.transform.localScale = new Vector3(1f, 2f, 1f);

            var unit = registry.Create(definition, Team.Enemy, ToNumerics(position));
            var target = cube.AddComponent<AttackRifleTarget>();
            target.Bind(unit);
            targets.Add(target);
        }

        private static System.Numerics.Vector3 ToNumerics(Vector3 value)
        {
            return new System.Numerics.Vector3(value.x, value.y, value.z);
        }
    }
}
