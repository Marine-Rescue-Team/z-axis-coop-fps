using System.Collections;
using System.Reflection;
using Game.Core;
using Game.Data;
using Game.MatchFlow;
using Game.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Game.PlayMode.Tests
{
    /// <summary>컨베이어(#360)가 도는 동안 벨트 위의 적만 미는지 실제 이동으로 확인한다. 벨트는 x -3~3, z 5~25이고 +Z로 민다.</summary>
    public class ConveyorPlayTests : PlayTestFixture
    {
        [UnityTest]
        public IEnumerator Running_PushesOnlyEnemiesOnTheBelt()
        {
            TestStage.Floor();
            var link = CreateConveyor();
            yield return SpawnEmber(new Vector3(0f, 0.1f, 8f));
            var onBelt = TestStage.Enemy(Runner, new Vector3(2f, 0.1f, 8f));
            var beside = TestStage.Enemy(Runner, new Vector3(5f, 0f, 8f));
            var boss = TestStage.Enemy(Runner, new Vector3(-2f, 0.1f, 8f), 1000, true);
            yield return WaitSeconds(0.5f);
            var emberStart = Ember.transform.position;

            // 켜기 전에는 밀리지 않는다.
            Assert.That(onBelt.transform.position.z, Is.EqualTo(8f).Within(0.05f));
            link.Damageable.TakeDamage(new DamageInfo(1, DamageKind.NormalAttack, Ember.PlayerUnit));
            Assert.That(link.Conveyor.State, Is.EqualTo(ConveyorState.Running));
            yield return WaitSeconds(2f);

            Assert.That(onBelt.transform.position.z, Is.EqualTo(14f).Within(0.3f), "초당 3m로 밀린다");
            Assert.That(beside.transform.position.z, Is.EqualTo(8f).Within(0.05f), "벨트 밖");
            Assert.That(boss.transform.position.z, Is.EqualTo(8f).Within(0.05f), "밀리지 않는 적");
            Assert.That(Vector3.Distance(Ember.transform.position, emberStart), Is.LessThan(0.05f), "플레이어");

            // 벨트 끝을 지나면 더 밀리지 않는다.
            yield return WaitUntil(() => link.Conveyor.State == ConveyorState.Cooldown, 8f, "멈춤");
            Assert.That(onBelt.transform.position.z, Is.EqualTo(25f).Within(0.3f));
        }

        [UnityTest]
        public IEnumerator MatchEnding_StopsTheBelt()
        {
            TestStage.Floor();
            var link = CreateConveyor();
            yield return SpawnEmber(new Vector3(0f, 0.1f, 8f));
            link.Damageable.TakeDamage(new DamageInfo(1, DamageKind.NormalAttack, Ember.PlayerUnit));
            Runner.Current.Base.TakeDamage(new DamageInfo(Runner.Current.Base.MaxDurability, DamageKind.NormalAttack));
            yield return WaitFrames(2);

            Assert.That(Runner.Current.IsEnded, Is.True);
            Assert.That(link.Conveyor.State, Is.EqualTo(ConveyorState.Ready));
        }

        private static ConveyorLink CreateConveyor()
        {
            var root = new GameObject("Conveyors");
            root.SetActive(false);
            var belt = TestStage.Box("Belt", new Vector3(0f, 0.05f, 15f), new Vector3(6f, 0.1f, 20f));
            belt.transform.SetParent(root.transform);
            var panel = TestStage.Box("Panel", new Vector3(8f, 1f, 15f), Vector3.one);
            panel.transform.SetParent(root.transform);
            var link = panel.AddComponent<ConveyorLink>();
            Put(link, "settings", ScriptableObject.CreateInstance<ConveyorSettingsAsset>());
            Put(link, "belt", belt.transform);
            root.AddComponent<ConveyorField>();
            root.SetActive(true);
            return link;
        }

        private static void Put(ConveyorLink link, string field, Object value)
        {
            typeof(ConveyorLink).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(link, value);
        }
    }
}
