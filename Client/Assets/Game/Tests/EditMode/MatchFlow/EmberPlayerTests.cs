using Game.Core;
using Game.Data;
using Game.Runtime;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Game.MatchFlow.Tests
{
    // EditMode에서는 Awake·Start가 불리지 않는다. Attach로 붙고 Restart로 판을 만든다.
    public class EmberPlayerTests
    {
        private MatchFlowTestObjects objects;
        private MatchRunner runner;
        private EmberPlayer ember;
        private PlayerWeapon weapon;
        private EmberKitDriver kitDriver;
        private PlayerMoveInput moveInput;
        private PlayerSkillInput skillInput;
        private PlayerLook look;
        private EmberKitAsset kitAsset;
        private AttackDefinitionAsset rifleAsset;

        [SetUp]
        public void SetUp()
        {
            objects = new MatchFlowTestObjects();
            runner = objects.NewGameObject("Match").AddComponent<MatchRunner>();

            var player = objects.NewGameObject("Ember");
            look = player.AddComponent<PlayerLook>();
            moveInput = player.AddComponent<PlayerMoveInput>();
            weapon = player.AddComponent<PlayerWeapon>();
            skillInput = player.AddComponent<PlayerSkillInput>();
            ember = player.AddComponent<EmberPlayer>();
            kitDriver = player.GetComponent<EmberKitDriver>();
            // 이 PC의 플레이어. 프리팹과 RequireComponent로 붙는 PlayerLocality는 기본이 남의 캐릭터다.
            player.GetComponent<PlayerLocality>().IsLocalPlayer = true;

            kitAsset = objects.Add(ScriptableObject.CreateInstance<EmberKitAsset>());
            rifleAsset = objects.Add(ScriptableObject.CreateInstance<AttackDefinitionAsset>());
            MatchFlowTestObjects.Set(ember, "rifle", rifleAsset);
            MatchFlowTestObjects.Set(ember, "kit", kitAsset);
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();

            // EditMode의 DestroyImmediate는 OnDestroy를 부르지 않으므로 EmberPlayer가 넣은 정적 뷰를 직접 비운다.
            MatchViews.LocalAbilities = null;
        }

        [Test]
        public void Attach_ThenNewMatch_BindsPlayerAndSharesOneAttack()
        {
            var changed = 0;
            ember.KitChanged += _ => changed++;
            ember.Attach(runner);
            Assert.That(ember.Kit, Is.Null);

            runner.Restart();

            Assert.That(changed, Is.EqualTo(1));
            Assert.That(ember.Kit, Is.Not.Null);
            Assert.That(ember.Match, Is.SameAs(runner.Current));
            Assert.That(ember.GetComponent<UnitLink>().Unit, Is.SameAs(runner.Player));
            Assert.That(ember.Kit.Hero.Unit, Is.SameAs(runner.Player));
            Assert.That(weapon.Attack, Is.SameAs(ember.Kit.Hero.Attack));
            Assert.That(kitDriver.Kit, Is.SameAs(ember.Kit));
        }

        // 남의 캐릭터(같은 엠버 프리팹)를 하나 더 만든다. 입력 컴포넌트는 켜진 채로 두어, 판이 켜 주지 않는지 본다.
        private EmberPlayer NewOtherEmber(out PlayerMoveInput otherMove, out PlayerWeapon otherWeapon, out PlayerSkillInput otherSkill)
        {
            var other = objects.NewGameObject("OtherEmber");
            otherMove = other.AddComponent<PlayerMoveInput>();
            otherWeapon = other.AddComponent<PlayerWeapon>();
            otherSkill = other.AddComponent<PlayerSkillInput>();
            var otherEmber = other.AddComponent<EmberPlayer>();
            MatchFlowTestObjects.Set(otherEmber, "rifle", rifleAsset);
            MatchFlowTestObjects.Set(otherEmber, "kit", kitAsset);
            Assert.That(other.GetComponent<PlayerLocality>().IsLocalPlayer, Is.False);
            return otherEmber;
        }

        [Test]
        public void OtherPlayersEmber_DoesNotTakeTheLocalPlayersUnitOrHud()
        {
            // 시험에서는 엠버가 여럿일 수 있다. 판의 플레이어 유닛과 HUD는 내 캐릭터 것이다.
            var other = NewOtherEmber(out _, out _, out _);
            ember.Attach(runner);
            other.Attach(runner);

            runner.Restart();

            Assert.That(ember.GetComponent<UnitLink>().Unit, Is.SameAs(runner.Player));
            Assert.That(other.GetComponent<UnitLink>().Unit, Is.Null);
            Assert.That(other.Kit, Is.Null);
            Assert.That(other.Match, Is.Null);
            Assert.That(UnitLink.TryFind(runner.Player, out var found), Is.True);
            Assert.That(found.gameObject, Is.SameAs(ember.gameObject));
            Assert.That(MatchViews.LocalAbilities, Is.Not.Null);
            Assert.That(ember.Kit, Is.Not.Null);
        }

        [Test]
        public void OtherPlayersEmber_BecomingLocal_BindsToTheMatchAndEnablesInput()
        {
            // 네트워크가 만든 뒤 내 캐릭터로 정하는 순서(만들기 → 판이 이미 있음 → 내 캐릭터로 정함).
            runner.Restart();
            var other = NewOtherEmber(out var otherMove, out var otherWeapon, out var otherSkill);
            other.Attach(runner);
            Assert.That(other.Kit, Is.Null);

            // 한 PC의 내 캐릭터는 하나다. SetUp의 엠버를 먼저 내려놓는다.
            ember.GetComponent<PlayerLocality>().IsLocalPlayer = false;
            other.GetComponent<PlayerLocality>().IsLocalPlayer = true;

            Assert.That(other.Kit, Is.Not.Null);
            Assert.That(other.GetComponent<UnitLink>().Unit, Is.SameAs(runner.Player));
            Assert.That(otherMove.enabled, Is.True);
            Assert.That(otherWeapon.enabled, Is.True);
            Assert.That(otherSkill.enabled, Is.True);

            // 다시 남의 캐릭터가 되면 입력과 무기를 끈다.
            other.GetComponent<PlayerLocality>().IsLocalPlayer = false;
            Assert.That(otherMove.enabled, Is.False);
            Assert.That(otherWeapon.enabled, Is.False);
            Assert.That(otherSkill.enabled, Is.False);
        }

        // 유닛 연결의 LateUpdate(오브젝트 위치를 Unit.Position에 옮김)를 한 번 돈다. EditMode에서는 Unity가 부르지 않는다.
        private static void RunLinkLateUpdate(EmberPlayer player)
        {
            typeof(UnitLink).GetMethod("LateUpdate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(player.GetComponent<UnitLink>(), null);
        }

        [Test]
        public void SwitchingLocalPlayer_ReleasesTheOldOne_AndBindsTheNewOne()
        {
            // A를 내려놓고 B를 내 캐릭터로 정하면 B가 판의 플레이어 유닛·Kit·HUD를 갖고, A는 아무것도 하지 않는다.
            var other = NewOtherEmber(out var otherMove, out var otherWeapon, out var otherSkill);
            ember.Attach(runner);
            other.Attach(runner);
            runner.Restart();
            var player = runner.Player;
            var firstView = MatchViews.LocalAbilities;
            Assert.That(ember.GetComponent<UnitLink>().Unit, Is.SameAs(player));

            ember.GetComponent<PlayerLocality>().IsLocalPlayer = false;

            Assert.That(ember.GetComponent<UnitLink>().Unit, Is.Null, "내려놓은 엠버는 유닛 연결을 푼다");
            Assert.That(ember.Kit, Is.Null);
            Assert.That(ember.Match, Is.Null);
            Assert.That(kitDriver.Kit, Is.Null);
            Assert.That(kitDriver.enabled, Is.False);
            Assert.That(MatchViews.LocalAbilities, Is.Null, "자기가 넣은 HUD 뷰를 비운다");
            Assert.That(UnitLink.TryFind(player, out _), Is.False);

            // 내려놓은 엠버를 옮겨도 유닛 위치를 쓰지 않는다.
            var before = player.Position;
            ember.transform.position += new Vector3(7f, 0f, 3f);
            RunLinkLateUpdate(ember);
            Assert.That(player.Position, Is.EqualTo(before));

            other.GetComponent<PlayerLocality>().IsLocalPlayer = true;

            Assert.That(UnitLink.TryFind(player, out var found), Is.True);
            Assert.That(found.gameObject, Is.SameAs(other.gameObject));
            Assert.That(other.Kit, Is.Not.Null);
            Assert.That(other.Kit.Hero.Unit, Is.SameAs(player));
            Assert.That(MatchViews.LocalAbilities, Is.Not.Null.And.Not.SameAs(firstView), "HUD는 B의 뷰다");
            Assert.That(otherMove.enabled && otherWeapon.enabled && otherSkill.enabled, Is.True);

            // 새 판에서도 B만 붙고, 판 상태가 바뀌어도 A의 스킬 시간은 다시 켜지지 않는다.
            runner.Restart();
            Assert.That(UnitLink.TryFind(runner.Player, out found), Is.True);
            Assert.That(found.gameObject, Is.SameAs(other.gameObject));
            Assert.That(ember.Kit, Is.Null);
            Assert.That(ember.GetComponent<UnitLink>().Unit, Is.Null);
            Assert.That(kitDriver.enabled, Is.False);
        }

        [Test]
        public void DemoteWithNobodyLocal_ThenPromoteAgain_BindsWithAFreshKit()
        {
            ember.Attach(runner);
            runner.Restart();
            var oldKit = ember.Kit;
            var locality = ember.GetComponent<PlayerLocality>();

            locality.IsLocalPlayer = false;
            Assert.That(ember.Kit, Is.Null);
            Assert.That(ember.GetComponent<UnitLink>().Unit, Is.Null);
            Assert.That(PlayerLocality.Local, Is.Null);

            locality.IsLocalPlayer = true;
            Assert.That(PlayerLocality.Local, Is.SameAs(locality));
            Assert.That(ember.Kit, Is.Not.Null.And.Not.SameAs(oldKit));
            Assert.That(ember.GetComponent<UnitLink>().Unit, Is.SameAs(runner.Player));
            Assert.That(weapon.Attack, Is.SameAs(ember.Kit.Hero.Attack));
            Assert.That(MatchViews.LocalAbilities, Is.Not.Null);
            Assert.That(moveInput.enabled && weapon.enabled && skillInput.enabled && kitDriver.enabled, Is.True);
        }

        [Test]
        public void Attach_WhenMatchAlreadyExists_BindsImmediately()
        {
            runner.Restart();

            ember.Attach(runner);

            Assert.That(ember.Kit, Is.Not.Null);
            Assert.That(weapon.Attack, Is.SameAs(ember.Kit.Hero.Attack));
        }

        [Test]
        public void NewMatch_MovesObjectToPlayerSpawn()
        {
            ember.transform.position = new Vector3(30f, 5f, 30f);
            ember.Attach(runner);

            runner.Restart();

            var spawn = runner.Player.Position;
            Assert.That(ember.transform.position, Is.EqualTo(new Vector3(spawn.X, spawn.Y, spawn.Z)));
        }

        [Test]
        public void Frenzy_MultipliesWeaponDamageAndFireRate()
        {
            ember.Attach(runner);
            runner.Restart();
            var gauge = ember.Kit.Hero.Gauge;
            gauge.Charge(new DamageInfo(gauge.Max, DamageKind.NormalAttack, runner.Player));

            Assert.That(kitDriver.UseUltimate(), Is.True);

            var definition = kitAsset.ToDefinition();
            Assert.That(weapon.Attack.DamageMultiplier, Is.EqualTo(definition.FrenzyDamageMultiplier));
            Assert.That(weapon.Attack.FireRateMultiplier, Is.EqualTo(definition.FrenzyFireRateMultiplier));
        }

        [Test]
        public void HornCall_MultipliesWeaponReloadSpeed()
        {
            ember.Attach(runner);
            runner.Restart();

            Assert.That(kitDriver.UseSkill2(), Is.True);
            ember.Kit.Tick(ember.Kit.Definition.HornCallWindUp);

            Assert.That(weapon.Attack.ReloadSpeedMultiplier,
                Is.EqualTo(kitAsset.ToDefinition().HornCallReloadSpeedMultiplier));
        }

        [Test]
        public void WeaponHit_ChargesGauge()
        {
            ember.Attach(runner);
            runner.Restart();
            var enemyDefinition = new UnitDefinition(100, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            var enemy = runner.Current.Registry.Create(enemyDefinition, Team.Enemy, default);

            Assert.That(weapon.Attack.ApplyHit(enemy, 1f), Is.EqualTo(AttackHitResult.Applied));

            Assert.That(ember.Kit.Hero.Gauge.Current, Is.EqualTo(weapon.Attack.Definition.Damage));
        }

        [Test]
        public void MatchEnded_DisablesActionInput_KeepsLook_RestartEnablesAndResetsKit()
        {
            ember.Attach(runner);
            runner.Restart();
            var firstKit = ember.Kit;
            var gauge = firstKit.Hero.Gauge;
            gauge.Charge(new DamageInfo(gauge.Max, DamageKind.NormalAttack, runner.Player));

            var match = runner.Current;
            match.Base.TakeDamage(new DamageInfo(match.Base.CurrentDurability, DamageKind.NormalAttack));

            Assert.That(match.IsEnded, Is.True);
            Assert.That(moveInput.enabled, Is.False);
            Assert.That(weapon.enabled, Is.False);
            Assert.That(skillInput.enabled, Is.False);
            Assert.That(kitDriver.enabled, Is.False);
            Assert.That(look.enabled, Is.True);

            runner.Restart();

            Assert.That(moveInput.enabled, Is.True);
            Assert.That(weapon.enabled, Is.True);
            Assert.That(skillInput.enabled, Is.True);
            Assert.That(kitDriver.enabled, Is.True);
            Assert.That(ember.Kit, Is.Not.SameAs(firstKit));
            Assert.That(ember.Kit.Hero.Gauge.Current, Is.Zero);
            Assert.That(weapon.Attack, Is.SameAs(ember.Kit.Hero.Attack));
        }

        [Test]
        public void OldMatchEnding_AfterRestart_DoesNotDisableInput()
        {
            ember.Attach(runner);
            runner.Restart();
            var oldMatch = runner.Current;
            runner.Restart();

            oldMatch.Base.TakeDamage(new DamageInfo(oldMatch.Base.CurrentDurability, DamageKind.NormalAttack));

            Assert.That(weapon.enabled, Is.True);
            Assert.That(moveInput.enabled, Is.True);
        }

        // HUD가 읽는 내 스킬 뷰(#212): 새 판마다 그 판의 Hero로 새로 넣고, 이름은 kit 에셋에서 온다.
        [Test]
        public void NewMatch_PutsLocalAbilitiesView_AndRestartRebindsToNewHero()
        {
            ember.Attach(runner);
            runner.Restart();

            var first = MatchViews.LocalAbilities;
            Assert.That(first, Is.Not.Null);
            Assert.That(first.Get(AbilitySlot.Skill1).Name, Is.EqualTo(kitAsset.Names.Of(AbilitySlot.Skill1)));
            Assert.That(first.Get(AbilitySlot.Ultimate).Name, Is.EqualTo(kitAsset.Names.Of(AbilitySlot.Ultimate)));
            Assert.That(first.GaugeMax, Is.EqualTo(ember.Kit.Hero.Gauge.Max));
            Assert.That(kitDriver.UseSkill2(), Is.True);
            Assert.That(first.Get(AbilitySlot.Skill2).IsActive, Is.True);

            runner.Restart();

            var second = MatchViews.LocalAbilities;
            Assert.That(second, Is.Not.Null.And.Not.SameAs(first));
            Assert.That(second.Get(AbilitySlot.Skill2).IsActive, Is.False);
            Assert.That(second.Get(AbilitySlot.Skill2).CanUse, Is.True);
            Assert.That(kitDriver.UseSkill2(), Is.True);
            Assert.That(second.Get(AbilitySlot.Skill2).IsActive, Is.True);
        }

        [Test]
        public void KitAssetMissingOnRestart_ClearsLocalAbilitiesView()
        {
            ember.Attach(runner);
            runner.Restart();
            Assert.That(MatchViews.LocalAbilities, Is.Not.Null);
            MatchFlowTestObjects.Set(ember, "kit", null);
            LogAssert.Expect(LogType.Error, new Regex("EmberPlayer"));

            runner.Restart();

            Assert.That(MatchViews.LocalAbilities, Is.Null);
        }

        [Test]
        public void Destroyed_ClearsOwnLocalAbilitiesView_ButNotAnotherView()
        {
            ember.Attach(runner);
            runner.Restart();
            var onDestroy = typeof(EmberPlayer).GetMethod("OnDestroy",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

            onDestroy.Invoke(ember, null);
            Assert.That(MatchViews.LocalAbilities, Is.Null);

            // 다른 곳(예: 네트워크 쪽)이 넣은 뷰는 건드리지 않는다.
            runner.Restart();
            var other = new CoreAbilitiesView(ember.Kit.Hero, default);
            MatchViews.LocalAbilities = other;
            onDestroy.Invoke(ember, null);
            Assert.That(MatchViews.LocalAbilities, Is.SameAs(other));
        }

        [Test]
        public void KitAssetMissingOnRestart_ClearsKit_ButStillBindsPlayer()
        {
            ember.Attach(runner);
            runner.Restart();
            Assert.That(kitDriver.UseSkill2(), Is.True);
            var changed = 0;
            ember.KitChanged += e => changed++;
            MatchFlowTestObjects.Set(ember, "kit", null);
            LogAssert.Expect(LogType.Error, new Regex("EmberPlayer"));

            runner.Restart();

            Assert.That(changed, Is.EqualTo(1));
            Assert.That(ember.Kit, Is.Null);
            Assert.That(kitDriver.Kit, Is.Null);
            Assert.That(kitDriver.UseSkill2(), Is.False);
            Assert.That(ember.Match, Is.SameAs(runner.Current));
            Assert.That(ember.GetComponent<UnitLink>().Unit, Is.SameAs(runner.Player));
            Assert.That(ember.GetComponent<UnitMotorDriver>().SpeedMultiplier, Is.EqualTo(1f));
            Assert.That(weapon.enabled, Is.True);
        }

        [Test]
        public void AddAlly_BeforeKit_Throws()
        {
            ember.Attach(runner);
            var registry = new UnitRegistry();
            var unit = registry.Create(TestAllyDefinition(), Team.Player, System.Numerics.Vector3.Zero);

            Assert.Throws<System.InvalidOperationException>(() => ember.AddAlly(CreateAllyHero(registry, unit)));
        }

        [Test]
        public void AddAlly_InRange_ReceivesHornCall_AndIsClearedOnNewMatch()
        {
            ember.Attach(runner);
            runner.Restart();
            var ally = CreateAllyHero(runner.Current.Registry, CreateAllyUnit(runner.Current, 3f));

            Assert.That(ember.AddAlly(ally), Is.True);
            Assert.That(ember.AddAlly(ally), Is.False);
            Assert.That(kitDriver.UseSkill2(), Is.True);
            ember.Kit.Tick(ember.Kit.Definition.HornCallWindUp);

            var definition = kitAsset.ToDefinition();
            Assert.That(ember.Kit.HornCallTargets, Has.Member(ally));
            Assert.That(ally.MoveSpeedMultiplier, Is.EqualTo(definition.HornCallMoveSpeedMultiplier));
            Assert.That(ally.Attack.ReloadSpeedMultiplier, Is.EqualTo(definition.HornCallReloadSpeedMultiplier));

            // 새 판에서는 후보가 엠버 하나로 돌아간다. 이전 판의 아군(반경 안, 살아 있음)도 다시 더하지 않으면 걸리지 않는다.
            runner.Restart();
            Assert.That(kitDriver.UseSkill2(), Is.True);
            ember.Kit.Tick(ember.Kit.Definition.HornCallWindUp);
            Assert.That(ember.Kit.HornCallTargets, Has.No.Member(ally));
            Assert.That(ember.Kit.HornCallTargets, Has.Count.EqualTo(1));
        }

        [Test]
        public void AddAlly_DoesNotCountAsConnectedPlayer()
        {
            ember.Attach(runner);
            runner.Restart();
            var allyUnit = CreateAllyUnit(runner.Current, 3f);
            ember.AddAlly(CreateAllyHero(runner.Current.Registry, allyUnit));

            allyUnit.TakeDamage(new DamageInfo(allyUnit.CurrentHealth, DamageKind.TerrainDevice));
            runner.Player.TakeDamage(new DamageInfo(runner.Player.CurrentHealth, DamageKind.TerrainDevice));

            Assert.That(runner.Current.ConnectedPlayerCount, Is.EqualTo(1));
            Assert.That(runner.Current.State, Is.EqualTo(MatchState.InProgress));
        }

        [Test]
        public void AddAlly_OutOfHornCallRadius_IsNotBuffed()
        {
            ember.Attach(runner);
            runner.Restart();
            var radius = kitAsset.ToDefinition().HornCallRadius;
            var ally = CreateAllyHero(runner.Current.Registry, CreateAllyUnit(runner.Current, radius + 1f));
            ember.AddAlly(ally);

            Assert.That(kitDriver.UseSkill2(), Is.True);
            ember.Kit.Tick(ember.Kit.Definition.HornCallWindUp);

            Assert.That(ember.Kit.HornCallTargets, Has.No.Member(ally));
            Assert.That(ally.MoveSpeedMultiplier, Is.EqualTo(1f));
        }

        // ---- 플레이 중 수치 조정(#158) ----

        private static void SetFloat(Object asset, string property, float value)
        {
            // 인스펙터 편집과 같은 경로다. 에셋의 OnValidate가 불려 EmberPlayer가 진행 중인 판에 반영한다.
            var serialized = new SerializedObject(asset);
            serialized.FindProperty(property).floatValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        [Test]
        public void KitAssetEdited_AppliesToCurrentKit_KeepsKitAndState()
        {
            ember.Attach(runner);
            runner.Restart();
            var kit = ember.Kit;
            var attack = weapon.Attack;
            runner.Player.TakeDamage(new DamageInfo(10, DamageKind.NormalAttack));
            var health = runner.Player.CurrentHealth;
            Assert.That(kitDriver.UseSkill2(), Is.True);
            var hornCall = kit.Hero.Abilities.Get(AbilitySlot.Skill2);

            SetFloat(kitAsset, "pushDistance", 7f);
            SetFloat(kitAsset, "chargeCooldown", 3f);

            Assert.That(ember.Kit, Is.SameAs(kit));
            Assert.That(weapon.Attack, Is.SameAs(attack));
            Assert.That(kit.Definition.PushDistance, Is.EqualTo(7f));
            Assert.That(kit.Hero.Abilities.Get(AbilitySlot.Skill1).Definition.Cooldown, Is.EqualTo(3f));
            Assert.That(runner.Player.CurrentHealth, Is.EqualTo(health));
            Assert.That(hornCall.IsActive, Is.True);
        }

        [Test]
        public void RifleAssetEdited_AppliesToCurrentAttack()
        {
            ember.Attach(runner);
            runner.Restart();
            var attack = weapon.Attack;
            Assert.That(attack.TryFire(), Is.True);
            var ammo = attack.Ammo;

            SetFloat(rifleAsset, "range", 12f);

            Assert.That(weapon.Attack, Is.SameAs(attack));
            Assert.That(attack.Definition.Range, Is.EqualTo(12f));
            Assert.That(attack.Ammo, Is.EqualTo(ammo));
        }

        [Test]
        public void KitAssetEdited_OutOfRange_KeepsLastValidValues_WarnsOnce_ThenAppliesWhenValidAgain()
        {
            ember.Attach(runner);
            runner.Restart();
            var kit = ember.Kit;
            var before = kit.Definition;
            var warnings = 0;
            void Count(string message, string stackTrace, LogType type)
            {
                if (type == LogType.Warning && message.StartsWith("EmberPlayer:"))
                {
                    warnings++;
                }
            }

            Application.logMessageReceived += Count;
            try
            {
                // 돌진 속도 0은 범위 밖이다(치는 도중의 값). 여러 번 바뀌어도 경고는 한 번이다.
                SetFloat(kitAsset, "chargeSpeed", 0f);
                SetFloat(kitAsset, "pushDistance", 9f);
                SetFloat(kitAsset, "chargeSpeed", -1f);

                Assert.That(kit.Definition, Is.SameAs(before));
                Assert.That(warnings, Is.EqualTo(1));

                SetFloat(kitAsset, "chargeSpeed", 25f);

                Assert.That(kit.Definition.ChargeSpeed, Is.EqualTo(25f));
                Assert.That(kit.Definition.PushDistance, Is.EqualTo(9f));
                Assert.That(warnings, Is.EqualTo(1));
            }
            finally
            {
                Application.logMessageReceived -= Count;
            }
        }

        [Test]
        public void AssetEdited_BeforeMatch_OrAfterPlayerDestroyed_DoesNothing()
        {
            Assert.DoesNotThrow(() => SetFloat(kitAsset, "pushDistance", 4f));

            ember.Attach(runner);
            runner.Restart();
            Object.DestroyImmediate(ember.gameObject);

            Assert.DoesNotThrow(() => SetFloat(kitAsset, "pushDistance", 5f));
        }

        private static UnitDefinition TestAllyDefinition()
        {
            return new UnitDefinition(100, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
        }

        // 플레이어(판의 출발 위치)에서 +x로 offset만큼 떨어진 플레이어 편 유닛. 접속한 플레이어로 넣지 않는다.
        private Unit CreateAllyUnit(Game.Core.Match match, float offset)
        {
            var position = runner.Player.Position + new System.Numerics.Vector3(offset, 0f, 0f);
            return match.Registry.Create(TestAllyDefinition(), Team.Player, position);
        }

        // 엠버와 같은 수치의 EmberKit에서 Hero만 쓴다(시험 씬의 서 있는 아군과 같다).
        private Hero CreateAllyHero(UnitRegistry registry, Unit unit)
        {
            return new EmberKit(registry, unit,
                objects.Add(ScriptableObject.CreateInstance<AttackDefinitionAsset>()).ToDefinition(),
                kitAsset.ToDefinition(), System.Array.Empty<Hero>).Hero;
        }
    }
}
