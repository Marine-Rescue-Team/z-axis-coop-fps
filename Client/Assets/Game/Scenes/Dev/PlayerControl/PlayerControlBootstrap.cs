using System;
using System.Collections.Generic;
using Game.Core;
using Game.MatchFlow;
using Game.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Dev.PlayerControl
{
    /// <summary>
    /// 플레이어 조작 시험 씬(#25)의 연결부. MatchRunner가 판을 만들면 플레이어 오브젝트를 runner.Player에 잇고,
    /// 표적마다 적 유닛을 그 판의 유닛 목록에 만들어 잇는다. 표적은 쓰러지면 3초 뒤 제자리에서 되살아난다.
    /// 시험용 표시(탄, 재장전, 마지막 명중, 표적 체력, 조준점)를 OnGUI로 그린다.
    /// K: 플레이어를 쓰러뜨린다. 팀 부활 지점(MatchRunner의 playerRevivePoint)에서 되살아나며 오브젝트도 그리로 옮겨진다.
    /// </summary>
    public sealed class PlayerControlBootstrap : MonoBehaviour
    {
        private static readonly Color AliveColor = new Color(0.85f, 0.25f, 0.2f);
        private static readonly Color DownedColor = new Color(0.3f, 0.3f, 0.3f);

        [SerializeField] private MatchRunner runner;
        [SerializeField] private UnitLink player;
        [SerializeField] private PlayerWeapon weapon;
        [SerializeField] private PlayerLook look;
        [SerializeField] private List<UnitLink> targets = new List<UnitLink>();

        [Tooltip("표적이 쓰러진 뒤 되살아나기까지의 초.")]
        [SerializeField, Min(0f)] private float targetReviveDelay = 3f;

        // 지금 판의 표적 유닛에 붙인 색 바꾸기 핸들러. 재시작하면 이전 판 유닛에서 떼어낸다.
        private readonly List<TargetColorHandlers> colorHandlers = new List<TargetColorHandlers>();

        private string lastShot = "-";
        private int shotCount;

        private void Awake()
        {
            // MatchRunner는 자기 Start에서 판을 만든다. 그보다 먼저 듣기 시작한다.
            runner.MatchCreated += OnMatchCreated;
            weapon.Shot += OnShot;
            if (runner.Current != null)
            {
                OnMatchCreated(runner);
            }
        }

        private void OnDestroy()
        {
            if (runner != null)
            {
                runner.MatchCreated -= OnMatchCreated;
            }

            if (weapon != null)
            {
                weapon.Shot -= OnShot;
            }

            RemoveColorHandlers();
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            var unit = player.Unit;
            if (keyboard != null && keyboard.kKey.wasPressedThisFrame && unit != null)
            {
                // 시험용 피해. 종류는 임시로 일반 공격.
                unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack));
            }
        }

        private void OnMatchCreated(MatchRunner matchRunner)
        {
            // 플레이어 정의의 이동 수치는 MatchRunner가 넘기지 않아 MotorSettings.Default(엠버 기본값)다.
            player.Bind(matchRunner.Player);
            RemoveColorHandlers();

            var targetDefinition = new UnitDefinition(100, removeOnDowned: false, autoRevive: true,
                autoReviveDelay: targetReviveDelay, revivePoint: RevivePointRule.DownedPosition,
                reviveHealthRatio: 1f);
            var registry = matchRunner.Current.Registry;
            foreach (var target in targets)
            {
                var position = target.transform.position;
                var unit = registry.Create(targetDefinition, Team.Enemy,
                    new System.Numerics.Vector3(position.x, position.y, position.z));
                target.Bind(unit);

                var renderers = target.GetComponentsInChildren<Renderer>();
                var handlers = new TargetColorHandlers(unit,
                    _ => SetColor(renderers, DownedColor),
                    _ => SetColor(renderers, AliveColor));
                unit.Downed += handlers.Downed;
                unit.Revived += handlers.Revived;
                colorHandlers.Add(handlers);
                SetColor(renderers, AliveColor);
            }
        }

        private void RemoveColorHandlers()
        {
            foreach (var handlers in colorHandlers)
            {
                handlers.Unit.Downed -= handlers.Downed;
                handlers.Unit.Revived -= handlers.Revived;
            }

            colorHandlers.Clear();
        }

        private void OnShot(PlayerWeapon shooter, PlayerShot shot)
        {
            shotCount++;
            if (!shot.HitPoint.HasValue)
            {
                lastShot = "miss";
                return;
            }

            var result = shot.Result.HasValue ? shot.Result.Value.ToString() : "no target";
            lastShot = result + "  " + shot.Collider.name + " at " + shot.Distance.ToString("0.0") + "m";
        }

        private static void SetColor(Renderer[] renderers, Color color)
        {
            foreach (var targetRenderer in renderers)
            {
                if (targetRenderer != null)
                {
                    targetRenderer.material.color = color;
                }
            }
        }

        private void OnGUI()
        {
            DrawCrosshair();

            GUILayout.BeginArea(new Rect(10f, 10f, 460f, 420f), GUI.skin.box);
            GUILayout.Label("WASD/Arrows: move   Space: jump   Mouse: look   LMB: fire   R: reload");
            GUILayout.Label("K: down player (auto revive at team revive point)");
            var playerUnit = player.Unit;
            if (playerUnit != null)
            {
                GUILayout.Label("Player HP " + playerUnit.CurrentHealth + " / " + playerUnit.MaxHealth
                                + "   " + playerUnit.State
                                + (playerUnit.IsInvincible ? "   INVINCIBLE" : string.Empty));
            }

            GUILayout.Label("Esc: unlock cursor   Click: lock again"
                            + (look != null && !look.IsCursorLocked ? "   [CURSOR UNLOCKED]" : string.Empty));

            var attack = weapon.Attack;
            if (attack != null)
            {
                GUILayout.Label("Ammo: " + attack.Ammo + " / " + attack.Definition.MagazineSize
                                + (attack.IsReloading ? "   RELOADING" : string.Empty)
                                + "   Range: " + attack.Definition.Range + "m");
            }

            GUILayout.Label("Shots: " + shotCount + "   Last: " + lastShot);
            foreach (var target in targets)
            {
                var unit = target.Unit;
                if (unit == null)
                {
                    continue;
                }

                var distance = Vector3.Distance(player.transform.position, target.transform.position);
                GUILayout.Label(target.name + "  HP " + unit.CurrentHealth + " / " + unit.MaxHealth
                                + (unit.State == UnitLifeState.Downed ? "  DOWNED" : string.Empty)
                                + "   " + distance.ToString("0") + "m");
            }

            GUILayout.EndArea();
        }

        private readonly struct TargetColorHandlers
        {
            public readonly Unit Unit;
            public readonly Action<Unit> Downed;
            public readonly Action<Unit> Revived;

            public TargetColorHandlers(Unit unit, Action<Unit> downed, Action<Unit> revived)
            {
                Unit = unit;
                Downed = downed;
                Revived = revived;
            }
        }

        private static void DrawCrosshair()
        {
            const float size = 12f;
            const float thickness = 2f;
            var center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            GUI.DrawTexture(new Rect(center.x - size * 0.5f, center.y - thickness * 0.5f, size, thickness),
                Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(center.x - thickness * 0.5f, center.y - size * 0.5f, thickness, size),
                Texture2D.whiteTexture);
        }
    }
}
