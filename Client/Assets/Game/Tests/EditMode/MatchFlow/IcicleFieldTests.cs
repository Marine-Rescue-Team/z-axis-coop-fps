using System.Reflection;
using Game.Core;
using Game.Data;
using Game.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.MatchFlow.Tests
{
    /// <summary>고드름이 판에 맞춰 돌고 떨어진 자리에 피해를 주는지(#359).</summary>
    public class IcicleFieldTests
    {
        private static readonly Vector3 Ground = new Vector3(100f, 0f, 0f);

        private MatchFlowTestObjects objects;
        private IcicleSettingsAsset settings;
        private IcicleField field;
        private IcicleLink[] links;
        private Match match;

        [SetUp]
        public void SetUp()
        {
            objects = new MatchFlowTestObjects();
            settings = objects.Add(ScriptableObject.CreateInstance<IcicleSettingsAsset>());
            var root = objects.NewGameObject("Icicles");
            links = new[] { AddLink(root, Vector3.zero), AddLink(root, Ground) };
            field = root.AddComponent<IcicleField>();
            typeof(IcicleField).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(field, null);
            match = new Match(1000);
        }

        [TearDown]
        public void TearDown()
        {
            objects.DestroyAll();
        }

        [Test]
        public void Landing_HurtsPlayersEnemiesAndBossesAlike_NotTheGate()
        {
            var player = match.AddPlayer(Define(1000), At(1f, 0f).ToNumerics());
            var enemy = Enemy(1000, At(-1f, 0f));
            var boss = Enemy(7000, At(0f, 2.4f));
            var outside = Enemy(1000, At(2.6f, 0f));
            var upstairs = Enemy(1000, new Vector3(100f, 6.3f, 0f));
            match.Start();
            Drop();

            Assert.That(player.CurrentHealth, Is.EqualTo(850));
            Assert.That(enemy.CurrentHealth, Is.EqualTo(850));
            Assert.That(boss.CurrentHealth, Is.EqualTo(6850));
            Assert.That(outside.CurrentHealth, Is.EqualTo(1000));
            Assert.That(upstairs.CurrentHealth, Is.EqualTo(1000));
            Assert.That(match.Base.CurrentDurability, Is.EqualTo(1000));
        }

        [Test]
        public void Landing_IsTerrainDamageWithoutAttacker()
        {
            var enemy = Enemy(1000, At(0f, 0f));
            match.AddPlayer(Define(1000), Vector3.zero.ToNumerics());
            match.Start();
            DamageInfo? taken = null;
            match.Registry.UnitDamaged += (unit, damage) => taken = ReferenceEquals(unit, enemy) ? damage : taken;
            Drop();

            // 궁극기는 공격자가 있는 일반 공격 피해로만 찬다.
            Assert.That(taken.Value.Kind, Is.EqualTo(DamageKind.TerrainDevice));
            Assert.That(taken.Value.Attacker, Is.Null);
        }

        [Test]
        public void NothingRuns_UntilTheMatchIsInProgress_AndANewMatchStartsOver()
        {
            match.AddPlayer(Define(1000), Vector3.zero.ToNumerics());
            field.Step(null, 1, 10f);
            field.Step(match, 1, 10f);
            Assert.That(links[0].Icicle.State, Is.EqualTo(IcicleState.Off));

            match.Start();
            field.Step(match, 1, 1f);
            Assert.That(links[0].Icicle.State, Is.EqualTo(IcicleState.Forming));

            var next = new Match(1000);
            field.Step(next, 1, 1f);
            Assert.That(links[0].Icicle.State, Is.EqualTo(IcicleState.Off));
        }

        [Test]
        public void MatchLostByTheFall_SparesTheRest_AndTurnsEverythingOff()
        {
            var player = match.AddPlayer(Define(100), At(0f, 0f).ToNumerics());
            // 혼자면 쓰러져도 지지 않으므로, 이미 쓰러진 동료를 한 명 둔다.
            var other = match.AddPlayer(Define(100), new Vector3(-500f, 0f, 0f).ToNumerics());
            var enemy = Enemy(1000, At(1f, 0f));
            match.Start();
            other.TakeDamage(new DamageInfo(100, DamageKind.NormalAttack));
            field.Step(match, 1, 5f);
            links[1].Icicle.TakeDamage(new DamageInfo(1000, DamageKind.NormalAttack));
            field.Step(match, 1, 0.8f);

            Assert.That(player.State, Is.EqualTo(UnitLifeState.Downed));
            Assert.That(match.State, Is.EqualTo(MatchState.Lost));
            Assert.That(enemy.CurrentHealth, Is.EqualTo(1000));

            field.Step(match, 1, 0.1f);
            Assert.That(links[0].Icicle.State, Is.EqualTo(IcicleState.Off));
            Assert.That(links[1].Icicle.State, Is.EqualTo(IcicleState.Off));
        }

        [Test]
        public void MatchEndingDuringTheWarning_ClearsIt_WithoutDamage()
        {
            var player = match.AddPlayer(Define(1000), At(0f, 0f).ToNumerics());
            match.Start();
            field.Step(match, 1, 5f);
            links[1].Icicle.TakeDamage(new DamageInfo(1000, DamageKind.NormalAttack));
            match.Base.TakeDamage(new DamageInfo(1000, DamageKind.NormalAttack));
            field.Step(match, 1, 1f);

            Assert.That(links[1].Icicle.State, Is.EqualTo(IcicleState.Off));
            Assert.That(player.CurrentHealth, Is.EqualTo(1000));
        }

        [Test]
        public void Rounds_TurnSpotsOnAndOff()
        {
            var data = new SerializedObject(settings);
            var rounds = data.FindProperty("rounds");
            rounds.arraySize = 2;
            SetSpots(rounds.GetArrayElementAtIndex(0), 2);
            SetSpots(rounds.GetArrayElementAtIndex(1), 1, 2);
            data.ApplyModifiedPropertiesWithoutUndo();
            match.AddPlayer(Define(1000), Vector3.zero.ToNumerics());
            match.Start();

            field.Step(match, 1, 1f);
            Assert.That(links[0].Icicle.State, Is.EqualTo(IcicleState.Off));
            Assert.That(links[1].Icicle.State, Is.EqualTo(IcicleState.Forming));

            // 줄보다 뒤의 라운드는 마지막 줄을 쓴다.
            field.Step(match, 3, 1f);
            Assert.That(links[0].Icicle.State, Is.EqualTo(IcicleState.Forming));
            Assert.That(links[1].Icicle.Elapsed, Is.EqualTo(2f).Within(1e-4f));
        }

        [Test]
        public void HitCollider_IsOnOnlyWhenReady()
        {
            match.AddPlayer(Define(1000), Vector3.zero.ToNumerics());
            match.Start();
            var hit = links[1].GetComponent<Collider>();
            field.Step(match, 1, 1f);
            Assert.That(hit.enabled, Is.False);
            field.Step(match, 1, 5f);
            Assert.That(hit.enabled, Is.True);
            links[1].Icicle.TakeDamage(new DamageInfo(1000, DamageKind.NormalAttack));
            Assert.That(hit.enabled, Is.False);
        }

        private void Drop()
        {
            field.Step(match, 1, 5f);
            links[1].Icicle.TakeDamage(new DamageInfo(1000, DamageKind.NormalAttack));
            field.Step(match, 1, 0.8f);
            Assert.That(links[1].Icicle.State, Is.EqualTo(IcicleState.Regrowing));
        }

        private Unit Enemy(int health, Vector3 position)
        {
            return match.Registry.Create(Define(health), Team.Enemy, position.ToNumerics());
        }

        private static UnitDefinition Define(int health)
        {
            return new UnitDefinition(health, removeOnDowned: false, autoRevive: false, autoReviveDelay: 0f,
                RevivePointRule.TeamRevivePoint, reviveHealthRatio: 1f);
        }

        private static Vector3 At(float x, float z) => Ground + new Vector3(x, 0f, z);

        private static void SetSpots(SerializedProperty round, params int[] spots)
        {
            var list = round.FindPropertyRelative("spots");
            list.arraySize = spots.Length;
            for (var i = 0; i < spots.Length; i++)
            {
                list.GetArrayElementAtIndex(i).intValue = spots[i];
            }
        }

        private IcicleLink AddLink(GameObject root, Vector3 ground)
        {
            var spot = GameObject.CreatePrimitive(PrimitiveType.Cube);
            spot.transform.SetParent(root.transform, false);
            spot.transform.position = ground;
            var link = spot.AddComponent<IcicleLink>();
            MatchFlowTestObjects.Set(link, "settings", settings);
            MatchFlowTestObjects.Set(link, "hitCollider", spot.GetComponent<Collider>());
            MatchFlowTestObjects.Set(link, "ground", spot.transform);
            return link;
        }
    }
}
