using System.Collections.Generic;
using Game.Core;
using Game.Data;
using Game.Enemies;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Waves.Tests
{
    /// <summary>
    /// 임시 보스 셋의 데이터(#198)가 기획서 "보스 수치 (초안)"의 3명 기준 값과 같은지, 그 값으로 공격이 기획대로 도는지.
    /// </summary>
    public class BossEnemyTypeAssetTests
    {
        private const string Folder = "Assets/Game/Data/Enemies/";

        private static EnemyTypeAsset Load(string name)
        {
            var asset = AssetDatabase.LoadAssetAtPath<EnemyTypeAsset>(Folder + name + ".asset");
            Assert.That(asset, Is.Not.Null, name);
            return asset;
        }

        // 체력, 이동 속도, 멈추는 거리, 피해, 공격 간격, 탄창, 재장전, 사거리, 즉시 명중.
        [TestCase("ToySoldierType", "toy-soldier", 6000, 3.5f, 6f, 45, 1.2f, 6, 2.5f, 15f, true)]
        [TestCase("TreeManType", "tree-man", 7000, 3f, 14f, 30, 1.5f, 0, 0f, 25f, false)]
        [TestCase("FakeSantaType", "fake-santa", 12000, 2f, 18f, 10, 0.2f, 25, 3f, 40f, true)]
        public void BossData_MatchesDesignTable(string name, string id, int health, float speed, float stopDistance,
            int damage, float interval, int magazine, float reload, float range, bool hitscan)
        {
            var type = Load(name);
            var unit = type.Unit.ToDefinition();
            var attack = type.Attack.ToDefinition();
            var settings = type.ToRangedHarasserSettings();

            Assert.That(type.Id, Is.EqualTo(id));
            Assert.That(unit.MaxHealth, Is.EqualTo(health));
            Assert.That(unit.Movement.MaxSpeed, Is.EqualTo(speed));
            Assert.That(unit.ImmuneToStun, Is.True);
            Assert.That(unit.ImmuneToPush, Is.True);
            Assert.That(unit.RemoveOnDowned, Is.False);
            Assert.That(unit.AutoRevive, Is.False);
            Assert.That(settings.PreferredDistance, Is.EqualTo(stopDistance));
            Assert.That(settings.DistanceTolerance, Is.Zero);
            Assert.That(settings.StopsToAttack, Is.False);
            Assert.That(attack.Damage, Is.EqualTo(damage));
            Assert.That(attack.FireInterval, Is.EqualTo(interval).Within(1e-6f));
            Assert.That(attack.MagazineSize, Is.EqualTo(magazine));
            Assert.That(attack.ReloadTime, Is.EqualTo(reload));
            Assert.That(attack.Range, Is.EqualTo(range));
            Assert.That(type.Hitscan, Is.EqualTo(hitscan));

            // 보스는 원거리 연결부로 움직이고 쏜다. 총(즉시 명중)은 투척물이 없다.
            Assert.That(type.Prefab.GetComponent<RangedHarasserDriver>(), Is.Not.Null);
            Assert.That(type.ProjectilePrefab == null, Is.EqualTo(hitscan));
        }

        // 키다리(#357): 12m에서 서고, 사거리(16m)를 벗어나야 다시 다가가며, 서서 0.5초 겨눈 뒤 던진다.
        [Test]
        public void Lanky_StandsStillToThrow()
        {
            var type = Load("LankyType");
            var settings = type.ToRangedHarasserSettings();

            Assert.That(settings.StopsToAttack, Is.True);
            Assert.That(settings.AimTime, Is.EqualTo(0.5f));
            Assert.That(settings.PreferredDistance, Is.EqualTo(12f));
            Assert.That(settings.PreferredDistance + settings.DistanceTolerance,
                Is.EqualTo(type.Attack.ToDefinition().Range));
        }

        // 쫓기 시작하는 거리, 포기하는 거리, 거점 피해(#353). 기획이 정하기 전의 임시 값이다.
        [TestCase("ToySoldierType", 12f, 18f, 15)]
        [TestCase("TreeManType", 16f, 22f, 15)]
        [TestCase("FakeSantaType", 20f, 28f, 3)]
        public void Bosses_FocusTheGate_AndChaseNearbyPlayers(string name, float start, float giveUp, int gateDamage)
        {
            var type = Load(name);
            var focus = type.ToGateFocusSettings();

            Assert.That(focus, Is.Not.Null);
            Assert.That(focus.ChaseStartDistance, Is.EqualTo(start));
            Assert.That(focus.ChaseGiveUpDistance, Is.EqualTo(giveUp));
            Assert.That(focus.GateDamage, Is.EqualTo(gateDamage));
            // 멈추는 거리보다 멀리서 쫓기 시작해야 다가간다.
            Assert.That(start, Is.GreaterThan(type.ToRangedHarasserSettings().PreferredDistance));
        }

        [Test]
        public void Lanky_DoesNotFocusTheGate()
        {
            Assert.That(Load("LankyType").ToGateFocusSettings(), Is.Null);
        }

        [Test]
        public void TreeMan_ThrowsSingleProjectileWithoutAreaOrKnockback()
        {
            var type = Load("TreeManType");
            var settings = type.ToRangedHarasserSettings();

            Assert.That(type.ProjectilePrefab.GetComponent<EnemyProjectile>(), Is.Not.Null);
            Assert.That(settings.BlastRadius, Is.LessThanOrEqualTo(1f));
            Assert.That(settings.KnockbackDistance, Is.Zero);
            Assert.That(type.Attack.ToDefinition().Falloff, Is.Null);
            // 전구는 하나만 맞힌다(범위 피해 없음). 키다리의 폭발은 그대로 범위 피해다.
            Assert.That(settings.SingleTarget, Is.True);
            Assert.That(Load("LankyType").ToRangedHarasserSettings().SingleTarget, Is.False);
        }

        // 머리 위 체력바는 보스용 변형(눈금 1000마다)이라 6000/7000/12000에서 6/7/12칸이다.
        [TestCase("ToySoldierType", 5)]
        [TestCase("TreeManType", 6)]
        [TestCase("FakeSantaType", 11)]
        public void Bosses_UseBossHealthBar_WithFewTicks(string name, int expectedTicks)
        {
            var type = Load(name);
            var overhead = type.Prefab.GetComponent<Game.Runtime.Feedback.UnitOverheadFeedback>();
            Assert.That(overhead, Is.Not.Null, name);
            var bar = (GameObject)new SerializedObject(overhead).FindProperty("alivePrefab").objectReferenceValue;
            Assert.That(bar.name, Is.EqualTo("FB_Unit_HealthBar_Boss"));
            var perTick = new SerializedObject(bar.GetComponent<Game.Runtime.Feedback.UnitHealthBar>())
                .FindProperty("healthPerTick").intValue;
            Assert.That(perTick, Is.EqualTo(1000));
            // UnitHealthBar가 놓는 눈금 수: (최대 체력 - 1) / 눈금 간격.
            Assert.That((type.Unit.ToDefinition().MaxHealth - 1) / perTick, Is.EqualTo(expectedTicks));
        }

        [Test]
        public void Bosses_AreLargerThanRegularEnemies()
        {
            var regular = new[] { Load("PotbellyType"), Load("LankyType") };
            foreach (var name in new[] { "ToySoldierType", "TreeManType", "FakeSantaType" })
            {
                var boss = Load(name).Prefab.GetComponent<CharacterController>();
                foreach (var enemy in regular)
                {
                    var body = enemy.Prefab.GetComponent<CharacterController>();
                    Assert.That(boss.height, Is.GreaterThan(body.height), name);
                    Assert.That(boss.radius, Is.GreaterThan(body.radius), name);
                }
            }
        }

        // 기획서: 5m 안 45, 멀수록 줄어 15m에서 15, 그 밖은 없음.
        [TestCase(0f, 45)]
        [TestCase(5f, 45)]
        [TestCase(10f, 30)]
        [TestCase(12.5f, 23)]
        [TestCase(15f, 15)]
        [TestCase(15.01f, 0)]
        [TestCase(20f, 0)]
        public void ToySoldier_DamageByDistance(float distance, int expected)
        {
            var registry = new UnitRegistry();
            var definition = Load("ToySoldierType").Attack.ToDefinition();
            var owner = registry.Create(new UnitDefinition(100, false, false, 0f, RevivePointRule.DownedPosition, 1f),
                Team.Enemy, System.Numerics.Vector3.Zero);
            var player = registry.Create(new UnitDefinition(1000, false, false, 0f, RevivePointRule.DownedPosition, 1f),
                Team.Player, System.Numerics.Vector3.Zero);
            var attack = new Attack(owner, definition);

            var result = attack.ApplyHit(player, distance);

            Assert.That(result, Is.EqualTo(expected > 0 ? AttackHitResult.Applied : AttackHitResult.OutOfRange));
            Assert.That(player.MaxHealth - player.CurrentHealth, Is.EqualTo(expected));
        }

        // 두뇌에 보이는 플레이어를 사거리 안에 계속 두고 쏜 시각을 모은다.
        private static List<float> FireTimes(string name, float distance, float duration)
        {
            const float step = 0.01f;
            var type = Load(name);
            var registry = new UnitRegistry();
            var owner = registry.Create(type.Unit.ToDefinition(), Team.Enemy, System.Numerics.Vector3.Zero);
            var brain = new RangedHarasserBrain(owner, new Attack(owner, type.Attack.ToDefinition()),
                type.ToRangedHarasserSettings());
            var times = new List<float>();
            var time = 0f;
            brain.Thrown += (_, _, _) => times.Add(time);
            var target = new System.Numerics.Vector3(0f, 0f, distance);
            for (var i = 0; i < Mathf.RoundToInt(duration / step); i++)
            {
                time = i * step;
                Assert.That(brain.Tick(step, target, true).State, Is.EqualTo(RangedHarasserState.Hold));
            }

            return times;
        }

        private static void AssertGaps(List<float> times, IReadOnlyList<float> expectedGaps)
        {
            Assert.That(times.Count, Is.GreaterThan(expectedGaps.Count));
            for (var i = 0; i < expectedGaps.Count; i++)
            {
                Assert.That(times[i + 1] - times[i], Is.EqualTo(expectedGaps[i]).Within(0.025f), $"{i + 1}번째 간격");
            }
        }

        [Test]
        public void ToySoldier_FiresSixShotsEvery1Point2Seconds_ThenReloads2Point5Seconds()
        {
            var times = FireTimes("ToySoldierType", 5f, 12f);

            // 여섯 발은 1.2초 간격, 여섯 번째 다음 발은 재장전 2.5초 뒤(재장전이 간격보다 길다).
            AssertGaps(times, new[] { 1.2f, 1.2f, 1.2f, 1.2f, 1.2f, 2.5f, 1.2f });
        }

        [Test]
        public void FakeSanta_FiresFivePerSecond_25RoundsThenReloads3Seconds()
        {
            var times = FireTimes("FakeSantaType", 18f, 9f);
            var gaps = new List<float>();
            for (var i = 0; i < 24; i++)
            {
                gaps.Add(0.2f);
            }

            gaps.Add(3f);
            gaps.Add(0.2f);
            AssertGaps(times, gaps);
        }

        [Test]
        public void TreeMan_ThrowsEvery1Point5SecondsWithoutReload()
        {
            var times = FireTimes("TreeManType", 14f, 10f);

            AssertGaps(times, new[] { 1.5f, 1.5f, 1.5f, 1.5f, 1.5f, 1.5f });
        }
    }
}
