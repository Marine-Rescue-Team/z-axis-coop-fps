using System;
using System.Collections.Generic;
using Game.Core;
using Game.MatchFlow;
using Game.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Dev.CharacterTest
{
    /// <summary>
    /// 캐릭터 시험 씬(#70, #112)의 연결부. 이동, 사격, 스킬, 수치를 하나씩 확인하는 곳이다.
    /// 실제 한 판은 Scenes/Match/Match.unity에서 한다. 이 씬의 시험용 키, 표적, 표시는 그 씬에 넣지 않는다.
    /// 플레이어(EmberPlayer)와 거점(GateLink)은 MatchRunner와 EmberPlayer가 잇고, 여기서는 표적과 아군만 잇는다.
    /// <para>
    /// 표적: 새 판마다 처음 자리로 옮기고 그 판의 유닛 목록에 적 유닛을 만들어 잇는다. 쓰러지면 몇 초 뒤 제자리(쓰러진 자리)에서 되살아난다.
    /// 적 표적은 붉은 사람 크기 캡슐(CharacterController와 UnitMotorDriver가 있어 돌진에 밀린다)이다.
    /// 사격장의 Range_10m, Range_30m, Range_60m 표적은 바닥의 노란 사격 지점(firingSpot)에서 그 거리에 있다(거리별 피해 #99 확인용). 서로 가리지 않게 방향을 조금씩 틀어 두었다.
    /// 60m 표적은 소총 사거리(60m) 끝이라, 사격 지점 판을 0.4m로 작게 해 판 위 어디서 쏘아도 명중 거리가 사거리 안(약 59.8m 이하)이 되게 했다.
    /// 마지막 한 발의 결과, 맞은 부위, 거리, 실제 피해를 표시한다.
    /// </para>
    /// <para>
    /// 아군: 서 있는 아군 한 명(ally). 새 판마다(EmberPlayer.KitChanged) 플레이어 편 유닛을 만들어 잇고, 엠버와 같은 무기·스킬 수치로 만든
    /// Hero를 EmberPlayer.AddAlly로 방울 호령 대상 후보에 더한다. 접속한 플레이어가 아니라서(Match.AddPlayer를 쓰지 않는다)
    /// 패배 판정(전원 쓰러짐)에 들어가지 않는다. 스스로 움직이거나 쏘지 않는다. 호령이 걸린 동안의 이동·재장전 배율을 표시한다.
    /// </para>
    /// <para>
    /// 지형 시험물: 계단(한 칸 0.2m × 0.35m, 2m 단상까지), 0.6m 턱과 2m 턱(떨어지기), 앉아야 지나가는 낮은 천장(밑면 1.5m).
    /// 씬에 놓인 상자일 뿐 여기서 잇지 않는다. 플레이어의 높이, 땅에 닿음, 앉음 상태를 표시한다.
    /// </para>
    /// <para>
    /// 상자는 Prefabs/Crates/의 나무상자(WoodenCrate)와 선물 상자(GiftCrate) 프리팹이다(#97). 부서지면 5초 뒤 제자리에 다시 생기고(DestructibleLink),
    /// 새 판마다 MatchRunner가 되살린다. 여기서는 목록에 체력과 재생성까지 남은 시간을 보이기만 한다.
    /// </para>
    /// 시험용 키: K 플레이어 쓰러뜨림, B 거점 체력 0, Enter 재시작, G 궁극기 게이지 가득(일반 공격 피해를 넣은 것으로 친다),
    /// T 스킬 쿨타임 초기화 모드 켜고 끄기(#154. 켜진 동안 스킬 1·2의 재사용 대기를 매 프레임 0으로 만든다. 궁극기와 게이지는 그대로). 시험용 표시를 OnGUI로 그린다. 조준점은 플레이어 프리팹의 PlayerCrosshair가 그린다(#134).
    /// <para>
    /// 최소 HUD(MatchHud 프리팹, #166)도 이 씬에 있다. 이 씬에는 웨이브가 없어 내 체력(왼쪽 아래)과 거점(위 가운데)만 보인다.
    /// 시험용 표시는 그 두 줄을 비우고 사이에 그린다(PanelRect). 내용이 그 사이에 다 들어가지 않는 작은 화면에서는
    /// 표시 전체를 줄여 그려 마지막 줄까지 보이게 한다(PanelScale).
    /// </para>
    /// </summary>
    public sealed class CharacterTestBootstrap : MonoBehaviour
    {
        private static readonly Color AliveColor = new Color(0.85f, 0.25f, 0.2f);
        private static readonly Color DownedColor = new Color(0.3f, 0.3f, 0.3f);

        [SerializeField] private MatchRunner runner;
        [SerializeField] private EmberPlayer player;
        [SerializeField] private List<UnitLink> targets = new List<UnitLink>();

        [SerializeField, Min(1)] private int targetHealth = 100;

        [Tooltip("표적이 쓰러진 뒤 되살아나기까지의 초.")]
        [SerializeField, Min(0f)] private float targetReviveDelay = 3f;

        [Tooltip("사격장의 사격 지점. 거리별 표적은 여기서 10m, 30m, 60m에 있다. 표시에 플레이어와의 거리를 보인다.")]
        [SerializeField] private Transform firingSpot;

        [Tooltip("서 있는 아군(방울 호령 확인용). 비우면 아군 없이 진행한다.")]
        [SerializeField] private UnitLink ally;

        [Tooltip("아군 유닛의 최대 체력. 임시 값.")]
        [SerializeField, Min(1)] private int allyHealth = 100;

        [Tooltip("시험용 표시가 화면 위쪽에서 비워 두는 높이(1920×1080 기준 픽셀). HUD의 거점 막대 줄이 들어간다.")]
        [SerializeField, Min(0f)] private float hudTopReserve = 80f;

        [Tooltip("시험용 표시가 화면 아래쪽에서 비워 두는 높이(1920×1080 기준 픽셀). HUD의 내 체력 막대 줄이 들어간다.")]
        [SerializeField, Min(0f)] private float hudBottomReserve = 80f;

        // 시험용 표시의 왼쪽 여백, 폭, 최대 높이. 화면 픽셀(화면 크기에 맞춰 늘리지 않는다).
        private const float PanelLeft = 10f;
        private const float PanelWidth = 680f;
        private const float PanelMaxHeight = 1000f;

        // 시험용 표시의 오른쪽 끝이 화면 가운데(조준점)에서 떨어져 있어야 하는 거리(화면 픽셀)와, 줄여 그릴 때의 가장 작은 배율.
        private const float CrosshairClearance = 40f;
        private const float PanelMinScale = 0.25f;

        // HUD가 크기 값의 기준으로 삼는 화면(MatchHud.ReferenceWidth, ReferenceHeight와 같다).
        private const float HudReferenceWidth = 1920f;
        private const float HudReferenceHeight = 1080f;

        // 지금 판의 표적 유닛에 붙인 색 바꾸기 핸들러. 재시작하면 이전 판 유닛에서 떼어낸다.
        private readonly List<TargetColorHandlers> colorHandlers = new List<TargetColorHandlers>();
        private readonly List<Vector3> targetStartPositions = new List<Vector3>();

        // 표적 몸의 렌더러(색을 바꾸는 대상). 씬에 놓인 것만 Awake에서 담는다.
        // 플레이 중에 붙는 표시(체력바 등, UnitOverheadFeedback)는 칠하지 않는다.
        private readonly List<Renderer[]> targetRenderers = new List<Renderer[]>();

        // 목록 표시용. 씬의 파괴 가능한 물체를 이름 순으로 들고 있는다.
        private readonly List<DestructibleLink> crates = new List<DestructibleLink>();

        private UnitLink playerLink;
        private UnitMotorDriver playerMotor;
        private PlayerWeapon weapon;
        private PlayerLook look;
        private string lastShot = "-";
        private int shotCount;

        // 표적이 받은 마지막 피해. 사격(PlayerWeapon.Shot)은 피해를 준 뒤에 알리므로 그 한 발의 피해를 표시에 붙인다.
        private Unit lastDamagedTarget;
        private int lastDamageAmount;

        // 지금 판의 아군 Hero. 판에 붙기 전이거나 ally를 비웠으면 null.
        private Hero allyHero;

        // 자동 부활까지 남은 시간을 보이려고 플레이어가 마지막으로 쓰러진 시각을 기록한다(판이 끝나면 판의 타이머는 멈춘다).
        private float playerDownedTime;
        private Unit subscribedPlayer;

        // 스킬 쿨타임 초기화 모드(T 키). 기본은 꺼짐. 판을 다시 시작해도 그대로 둔다.
        private bool skillCooldownReset;

        // 시험용 표시의 내용 높이(줄이지 않은 픽셀). 그릴 때마다 재서 다음 그리기의 배율에 쓴다.
        private float panelContentHeight;

        private void Awake()
        {
            playerLink = player.GetComponent<UnitLink>();
            playerMotor = player.GetComponent<UnitMotorDriver>();
            weapon = player.GetComponent<PlayerWeapon>();
            look = player.GetComponent<PlayerLook>();
            foreach (var target in targets)
            {
                targetStartPositions.Add(target.transform.position);
                targetRenderers.Add(target.GetComponentsInChildren<Renderer>());
            }

            crates.AddRange(FindObjectsByType<DestructibleLink>(FindObjectsSortMode.None));
            crates.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            // MatchRunner는 자기 Start에서 판을 만든다. 그보다 먼저 듣기 시작한다.
            runner.MatchCreated += OnMatchCreated;
            player.KitChanged += OnKitChanged;
            weapon.Shot += OnShot;
            if (runner.Current != null)
            {
                OnMatchCreated(runner);
            }

            if (player.Kit != null)
            {
                OnKitChanged(player);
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

            if (player != null)
            {
                player.KitChanged -= OnKitChanged;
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

            if (keyboard.tKey.wasPressedThisFrame)
            {
                skillCooldownReset = !skillCooldownReset;
            }

            if (skillCooldownReset && kit != null)
            {
                // 매 프레임 그 판의 Kit에서 읽으므로 재시작한 새 판에도 적용된다. 켜져 있는 효과는 끊지 않는다(Ability.ResetCooldown).
                var abilities = kit.Hero.Abilities;
                abilities.Get(AbilitySlot.Skill1).ResetCooldown();
                abilities.Get(AbilitySlot.Skill2).ResetCooldown();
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

                var renderers = targetRenderers[i];
                var handlers = new TargetColorHandlers(unit,
                    _ => SetColor(renderers, DownedColor),
                    _ => SetColor(renderers, AliveColor),
                    OnTargetDamaged);
                unit.Downed += handlers.Downed;
                unit.Revived += handlers.Revived;
                unit.Damaged += handlers.Damaged;
                colorHandlers.Add(handlers);
                SetColor(renderers, AliveColor);
            }
        }

        /// <summary>
        /// 새 판의 Kit이 만들어졌다(방울 호령 후보가 엠버 하나로 비워진 뒤). 아군 유닛을 새로 만들어 잇고 후보에 더한다.
        /// 아군의 Hero는 엠버와 같은 무기·스킬 수치로 만든 EmberKit의 것이다. 그 Kit은 시간을 흘리지 않아 스킬을 쓰지 않는다.
        /// </summary>
        private void OnKitChanged(EmberPlayer changed)
        {
            allyHero = null;
            var kit = changed.Kit;
            var match = changed.Match;
            if (ally == null || kit == null || match == null)
            {
                return;
            }

            var position = ally.transform.position;
            var definition = new UnitDefinition(allyHealth, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            var unit = match.Registry.Create(definition, Team.Player,
                new System.Numerics.Vector3(position.x, position.y, position.z));
            ally.Bind(unit);
            allyHero = new EmberKit(match.Registry, unit, kit.Hero.Attack.Definition, kit.Definition,
                Array.Empty<Hero>).Hero;
            changed.AddAlly(allyHero);
        }

        private void OnTargetDamaged(Unit unit, DamageInfo damage)
        {
            lastDamagedTarget = unit;
            lastDamageAmount = damage.Amount;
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
                handlers.Unit.Damaged -= handlers.Damaged;
            }

            colorHandlers.Clear();
        }

        private void OnShot(PlayerWeapon shooter, PlayerShot shot)
        {
            shotCount++;
            var damagedTarget = lastDamagedTarget;
            var damage = lastDamageAmount;
            lastDamagedTarget = null;
            if (!shot.HitPoint.HasValue)
            {
                lastShot = "miss";
                return;
            }

            var result = shot.Result.HasValue ? shot.Result.Value.ToString() : "no target";
            var damageText = shot.Result == AttackHitResult.Applied && damagedTarget != null
                ? "  DAMAGE " + damage + " (" + shot.Zone + ")"
                : string.Empty;
            lastShot = result + damageText + "  " + ColliderOwnerName(shot.Collider) + " at "
                       + shot.Distance.ToString("0.0") + "m";
        }

        // 머리·몸 콜라이더는 자식 오브젝트라 이름이 같다(Head, Body). 표적 이름을 앞에 붙인다.
        private static string ColliderOwnerName(Collider hit)
        {
            var link = hit.GetComponentInParent<UnitLink>();
            return link != null && link.gameObject != hit.gameObject ? link.name + "/" + hit.name : hit.name;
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

        /// <summary>
        /// 시험용 표시의 화면 사각형(GUI 좌표). HUD가 쓰는 위·아래 줄을 비운다.
        /// 비우는 높이는 기준 픽셀이고 HUD와 같은 배율(폭과 높이 중 좁은 쪽 비율)로 늘리고 줄인다.
        /// </summary>
        public static Rect PanelRect(float screenWidth, float screenHeight, float topReserve, float bottomReserve)
        {
            var scale = Mathf.Max(0f, Mathf.Min(screenWidth / HudReferenceWidth, screenHeight / HudReferenceHeight));
            var top = topReserve * scale;
            var bottom = screenHeight - bottomReserve * scale;
            return new Rect(PanelLeft, top, PanelWidth, Mathf.Clamp(bottom - top, 0f, PanelMaxHeight));
        }

        /// <summary>
        /// 시험용 표시를 그리는 배율(1 이하). 내용 높이가 사각형보다 크면 다 들어가게 줄이고,
        /// 사각형의 오른쪽 끝이 화면 가운데의 조준점에 닿지 않게 줄인다. 1920×1080에서는 1이다.
        /// </summary>
        public static float PanelScale(float screenWidth, Rect panel, float contentHeight)
        {
            var byWidth = (screenWidth * 0.5f - CrosshairClearance - panel.x) / panel.width;
            var byHeight = contentHeight > 0f ? panel.height / contentHeight : 1f;
            return Mathf.Clamp(Mathf.Min(byWidth, byHeight), PanelMinScale, 1f);
        }

        private void OnGUI()
        {
            var match = runner.Current;
            if (match == null)
            {
                return;
            }

            // 사각형의 왼쪽 위를 그대로 두고 줄여 그린다. 줄인 만큼 그리는 높이를 늘려 화면에서는 같은 사각형 높이를 쓴다.
            var panel = PanelRect(Screen.width, Screen.height, hudTopReserve, hudBottomReserve);
            var scale = PanelScale(Screen.width, panel, panelContentHeight);
            var previousMatrix = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(scale, scale), panel.position);
            panel.height /= scale;
            GUILayout.BeginArea(panel, GUI.skin.box);
            GUILayout.Label("Character test scene   WASD: move   Space: jump   LCtrl: crouch   Mouse: look   LMB: fire   R: reload");
            GUILayout.Label("LShift: horn charge   E: horn call   Q: frenzy (full gauge)");
            GUILayout.Label("Dev: K down player   B base HP to 0   G fill gauge   T skill cooldown reset ["
                            + (skillCooldownReset ? "ON" : "off") + "]   Enter restart   Esc unlock cursor"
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

            if (playerMotor != null)
            {
                var position = player.transform.position;
                GUILayout.Label("Player pos (" + position.x.ToString("0.0") + ", " + position.y.ToString("0.00") + ", "
                                + position.z.ToString("0.0") + ")   grounded " + (playerMotor.IsGrounded ? "yes" : "no")
                                + "   crouched " + (playerMotor.IsCrouched ? "YES" : "no")
                                + "   (stairs 0.2x0.35m, ledges 0.6m / 2m, low ceiling 1.5m)");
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

            if (ally != null)
            {
                GUILayout.Label(AllyLabel(kit));
            }

            GUILayout.Space(4f);
            if (firingSpot != null)
            {
                var offset = player.transform.position - firingSpot.position;
                offset.y = 0f;
                var rangeText = attack != null ? attack.Definition.Range.ToString("0.#") + "m" : "-";
                GUILayout.Label("Firing spot (yellow pad): player " + offset.magnitude.ToString("0.0")
                                + "m away   targets Range_10m / Range_30m / Range_60m   rifle max range " + rangeText
                                + " (beyond: OutOfRange, no damage)");
            }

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

            if (Event.current.type == EventType.Repaint)
            {
                panelContentHeight = GUILayoutUtility.GetLastRect().yMax + GUI.skin.box.padding.bottom;
            }

            GUILayout.EndArea();
            GUI.matrix = previousMatrix;
        }

        private string AllyLabel(EmberKit kit)
        {
            var allyUnit = ally.Unit;
            if (allyHero == null || allyUnit == null)
            {
                return ally.name + "  (not bound)";
            }

            var buffed = kit != null && Contains(kit.HornCallTargets, allyHero);
            var distance = kit != null
                ? System.Numerics.Vector3.Distance(allyUnit.Position, kit.Hero.Unit.Position).ToString("0.0") + "m"
                : "-";
            return ally.name + "  HP " + allyUnit.CurrentHealth + " / " + allyUnit.MaxHealth
                   + "   distance " + distance
                   + (kit != null ? " (horn call radius " + kit.Definition.HornCallRadius.ToString("0.#") + "m)" : string.Empty)
                   + "   horn call " + (buffed ? "ON" : "off")
                   + "   move x" + allyHero.MoveSpeedMultiplier.ToString("0.00")
                   + "   reload x" + allyHero.Attack.ReloadSpeedMultiplier.ToString("0.00");
        }

        private static bool Contains(IReadOnlyList<Hero> heroes, Hero hero)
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

        private static void AbilityLabel(string label, AbilitySet abilities, AbilitySlot slot)
        {
            var ability = abilities.Get(slot);
            GUILayout.Label(label + ": " + (abilities.CanUse(slot) ? "READY" : "-")
                            + "   active " + ability.ActiveRemaining.ToString("0.0")
                            + "   cooldown " + ability.CooldownRemaining.ToString("0.0"));
        }

        private readonly struct TargetColorHandlers
        {
            public readonly Unit Unit;
            public readonly Action<Unit> Downed;
            public readonly Action<Unit> Revived;
            public readonly Action<Unit, DamageInfo> Damaged;

            public TargetColorHandlers(Unit unit, Action<Unit> downed, Action<Unit> revived,
                Action<Unit, DamageInfo> damaged)
            {
                Unit = unit;
                Downed = downed;
                Revived = revived;
                Damaged = damaged;
            }
        }
    }
}
