using System;
using System.Collections.Generic;
using Game.Core;
using Game.MatchFlow;
using Game.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Dev.EmberMatch
{
    /// <summary>
    /// 엠버 한 판 개발용 씬(#70)의 연결부. 플레이어(EmberPlayer)와 거점(GateLink)은 MatchRunner와 EmberPlayer가 잇고,
    /// 여기서는 표적만 잇는다. 새 판마다 표적을 처음 자리로 옮기고 그 판의 유닛 목록에 적 유닛을 만들어 잇는다.
    /// 표적은 쓰러지면 몇 초 뒤 제자리(쓰러진 자리)에서 되살아난다.
    /// 적 표적은 붉은 사람 크기 캡슐(CharacterController와 UnitMotorDriver가 있어 돌진에 밀린다), 파괴 가능한 물체는 갈색 상자다(#77).
    /// 상자는 Prefabs/Crates/의 나무상자(WoodenCrate)와 선물 상자(GiftCrate) 프리팹이다(#97). 부서지면 5초 뒤 제자리에 다시 생기고(DestructibleLink),
    /// 새 판마다 MatchRunner가 되살린다. 여기서는 목록에 체력과 재생성까지 남은 시간을 보이기만 한다.
    /// 개발용 키: K 플레이어 쓰러뜨림, B 거점 체력 0, Enter 재시작, G 궁극기 게이지 가득(일반 공격 피해를 넣은 것으로 친다). 시험용 표시와 조준점을 OnGUI로 그린다.
    /// 맵, 적, 웨이브, HUD가 들어오면 이 씬에 붙이고 이 표시는 지운다.
    /// </summary>
    public sealed class EmberMatchBootstrap : MonoBehaviour
    {
        private static readonly Color AliveColor = new Color(0.85f, 0.25f, 0.2f);
        private static readonly Color DownedColor = new Color(0.3f, 0.3f, 0.3f);

        [SerializeField] private MatchRunner runner;
        [SerializeField] private EmberPlayer player;
        [SerializeField] private List<UnitLink> targets = new List<UnitLink>();

        [SerializeField, Min(1)] private int targetHealth = 100;

        [Tooltip("표적이 쓰러진 뒤 되살아나기까지의 초.")]
        [SerializeField, Min(0f)] private float targetReviveDelay = 3f;

        // 지금 판의 표적 유닛에 붙인 색 바꾸기 핸들러. 재시작하면 이전 판 유닛에서 떼어낸다.
        private readonly List<TargetColorHandlers> colorHandlers = new List<TargetColorHandlers>();
        private readonly List<Vector3> targetStartPositions = new List<Vector3>();

        // 목록 표시용. 씬의 파괴 가능한 물체를 이름 순으로 들고 있는다.
        private readonly List<DestructibleLink> crates = new List<DestructibleLink>();

        private UnitLink playerLink;
        private PlayerWeapon weapon;
        private PlayerLook look;
        private string lastShot = "-";
        private int shotCount;

        // 자동 부활까지 남은 시간을 보이려고 플레이어가 마지막으로 쓰러진 시각을 기록한다(판이 끝나면 판의 타이머는 멈춘다).
        private float playerDownedTime;
        private Unit subscribedPlayer;

        private void Awake()
        {
            playerLink = player.GetComponent<UnitLink>();
            weapon = player.GetComponent<PlayerWeapon>();
            look = player.GetComponent<PlayerLook>();
            foreach (var target in targets)
            {
                targetStartPositions.Add(target.transform.position);
            }

            crates.AddRange(FindObjectsByType<DestructibleLink>(FindObjectsSortMode.None));
            crates.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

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
            SubscribePlayer(null);
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            var match = runner.Current;
            if (keyboard == null || match == null)
            {
                return;
            }

            var unit = runner.Player;
            if (keyboard.kKey.wasPressedThisFrame && unit != null)
            {
                // 시험용 피해. 종류는 임시로 지형 장치(게이지와 무관하게).
                unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.TerrainDevice));
            }

            if (keyboard.bKey.wasPressedThisFrame && !match.Base.IsDestroyed)
            {
                // 실제로 거점을 깎는 것은 적의 공격이다. 종류는 임시로 일반 공격.
                match.Base.TakeDamage(new DamageInfo(match.Base.CurrentDurability, DamageKind.NormalAttack));
            }

            var kit = player.Kit;
            if (keyboard.gKey.wasPressedThisFrame && kit != null)
            {
                // 일반 공격 피해를 입힌 것으로 치고 게이지에 넣는다. 폭주 중에는 막혀서 차지 않는다.
                var gauge = kit.Hero.Gauge;
                gauge.Charge(new DamageInfo(gauge.Max, DamageKind.NormalAttack, kit.Hero.Unit));
            }

            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            {
                runner.Restart();
            }
        }

        private void OnMatchCreated(MatchRunner matchRunner)
        {
            SubscribePlayer(matchRunner.Player);
            RemoveColorHandlers();

            var targetDefinition = new UnitDefinition(targetHealth, removeOnDowned: false, autoRevive: true,
                autoReviveDelay: targetReviveDelay, revivePoint: RevivePointRule.DownedPosition,
                reviveHealthRatio: 1f);
            var registry = matchRunner.Current.Registry;
            for (var i = 0; i < targets.Count; i++)
            {
                var target = targets[i];
                Teleport(target, targetStartPositions[i]);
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

        private void SubscribePlayer(Unit unit)
        {
            if (subscribedPlayer != null)
            {
                subscribedPlayer.Downed -= OnPlayerDowned;
            }

            subscribedPlayer = unit;
            if (unit != null)
            {
                unit.Downed += OnPlayerDowned;
            }
        }

        private void OnPlayerDowned(Unit unit)
        {
            playerDownedTime = Time.time;
        }

        private static void Teleport(UnitLink target, Vector3 position)
        {
            var controller = target.GetComponent<CharacterController>();
            var controllerWasEnabled = controller != null && controller.enabled;
            if (controllerWasEnabled)
            {
                controller.enabled = false;
            }

            target.transform.position = position;

            if (controllerWasEnabled)
            {
                controller.enabled = true;
            }

            var motor = target.GetComponent<UnitMotorDriver>();
            if (motor != null)
            {
                motor.ResetMotion();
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

            var match = runner.Current;
            if (match == null)
            {
                return;
            }

            GUILayout.BeginArea(new Rect(10f, 10f, 620f, 900f), GUI.skin.box);
            GUILayout.Label("WASD: move   Space: jump   Mouse: look   LMB: fire   R: reload");
            GUILayout.Label("LShift: horn charge   E: horn call   Q: frenzy (full gauge)");
            GUILayout.Label("Dev: K down player   B base HP to 0   G fill gauge   Enter restart   Esc unlock cursor"
                            + (look != null && !look.IsCursorLocked ? "   [CURSOR UNLOCKED]" : string.Empty));
            GUILayout.Space(4f);

            GUILayout.Label("Match: " + match.State + "   End reason: " + match.EndReason
                            + (match.IsEnded ? "   (input off, Enter to restart)" : string.Empty));
            GUILayout.Label("Base: " + match.Base.CurrentDurability + " / " + match.Base.MaxDurability);

            var unit = playerLink.Unit;
            if (unit != null)
            {
                var reviveText = string.Empty;
                if (unit.State == UnitLifeState.Downed && unit.Definition.AutoRevive
                    && match.State == MatchState.InProgress)
                {
                    var reviveIn = Mathf.Max(0f, unit.Definition.AutoReviveDelay - (Time.time - playerDownedTime));
                    reviveText = "   revive in " + reviveIn.ToString("0.0") + "s";
                }

                GUILayout.Label("Player HP " + unit.CurrentHealth + " / " + unit.MaxHealth + "   " + unit.State
                                + (unit.IsInvincible
                                    ? "   INVINCIBLE " + unit.InvincibleRemaining.ToString("0.0") + "s"
                                    : string.Empty)
                                + reviveText);
            }

            var attack = weapon.Attack;
            if (attack != null)
            {
                GUILayout.Label("Ammo: " + attack.Ammo + " / " + attack.Definition.MagazineSize
                                + (attack.IsReloading ? "   RELOADING" : string.Empty)
                                + "   damage x" + attack.DamageMultiplier.ToString("0.00")
                                + "   fire rate x" + attack.FireRateMultiplier.ToString("0.00")
                                + "   reload x" + attack.ReloadSpeedMultiplier.ToString("0.00"));
            }

            var kit = player.Kit;
            if (kit != null)
            {
                var hero = kit.Hero;
                var abilities = hero.Abilities;
                GUILayout.Label("Gauge: " + hero.Gauge.Current + " / " + hero.Gauge.Max
                                + (hero.Gauge.ChargeBlocked ? "   (blocked)" : string.Empty)
                                + "   shared gap " + abilities.SharedGapRemaining.ToString("0.0"));
                AbilityLabel("Horn charge (LShift)", abilities, AbilitySlot.Skill1);
                AbilityLabel("Horn call (E)", abilities, AbilitySlot.Skill2);
                AbilityLabel("Frenzy (Q)", abilities, AbilitySlot.Ultimate);
                GUILayout.Label("Charging: " + (kit.IsCharging ? "YES" : "no")
                                + "   Horn call: " + (abilities.Get(AbilitySlot.Skill2).IsActive ? "ON" : "off")
                                + "   Frenzy: " + (abilities.Get(AbilitySlot.Ultimate).IsActive ? "ON" : "off")
                                + "   move x" + kit.EffectiveMoveSpeedMultiplier.ToString("0.00"));
            }

            GUILayout.Space(4f);
            GUILayout.Label("Shots: " + shotCount + "   Last: " + lastShot);
            foreach (var target in targets)
            {
                var targetUnit = target.Unit;
                if (targetUnit == null)
                {
                    continue;
                }

                GUILayout.Label("Enemy  " + target.name + "  HP " + targetUnit.CurrentHealth + " / "
                                + targetUnit.MaxHealth
                                + (targetUnit.State == UnitLifeState.Downed ? "  DOWNED" : string.Empty));
            }

            foreach (var crate in crates)
            {
                var destructible = crate != null ? crate.Destructible : null;
                if (destructible == null)
                {
                    continue;
                }

                var respawnText = !crate.IsRespawnPending ? string.Empty
                    : crate.RespawnRemaining > 0f ? "  respawn in " + crate.RespawnRemaining.ToString("0.0") + "s"
                    : "  respawn waiting (spot occupied)";
                GUILayout.Label("Crate(destructible)  " + crate.name + "  HP " + destructible.CurrentHealth + " / "
                                + destructible.MaxHealth + (destructible.IsBroken ? "  BROKEN" : string.Empty)
                                + respawnText);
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
    }
}
