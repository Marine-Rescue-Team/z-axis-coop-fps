using System.Collections.Generic;
using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEngine;

namespace Game.Runtime.Tests
{
    /// <summary>모두를 같은 별로 보이기(#355). 콜라이더와 내 캐릭터는 그대로이고, 끝나거나 쓰러지면 원래대로 돌아온다.</summary>
    public class UnitDisguiseTests
    {
        private readonly List<GameObject> objects = new List<GameObject>();
        private UnitDisguise disguise;
        private GameObject shape;

        [SetUp]
        public void SetUp()
        {
            disguise = NewObject("Disguise").AddComponent<UnitDisguise>();
            shape = NewObject("Shape");
        }

        [TearDown]
        public void TearDown()
        {
            disguise.Hide();
            foreach (var item in objects)
            {
                if (item != null)
                {
                    Object.DestroyImmediate(item);
                }
            }

            objects.Clear();
        }

        [Test]
        public void HidesEveryOtherUnit_NotMe_AndRestores()
        {
            var enemy = AddUnit(Team.Enemy, out var enemyBody);
            AddUnit(Team.Player, out var allyBody);
            var me = AddUnit(Team.Player, out var myBody);
            me.gameObject.AddComponent<PlayerLocality>().IsLocalPlayer = true;

            var warning = GameObject.CreatePrimitive(PrimitiveType.Quad);
            warning.transform.SetParent(enemy.transform, false);
            warning.AddComponent<DisguiseExempt>();

            disguise.Show(shape);
            disguise.Refresh();
            Assert.That(warning.GetComponent<Renderer>().forceRenderingOff, Is.False);
            Assert.That(enemyBody.forceRenderingOff && allyBody.forceRenderingOff, Is.True);
            Assert.That(myBody.forceRenderingOff, Is.False);
            Assert.That(enemy.GetComponentInChildren<Collider>().enabled, Is.True);
            Assert.That(disguise.Count, Is.EqualTo(2));

            // 나중에 붙은 표시(체력바)도 가린다.
            var bar = GameObject.CreatePrimitive(PrimitiveType.Quad);
            bar.transform.SetParent(enemy.transform, false);
            disguise.Refresh();
            Assert.That(bar.GetComponent<Renderer>().forceRenderingOff, Is.True);

            disguise.Hide();
            Assert.That(enemyBody.forceRenderingOff || allyBody.forceRenderingOff
                        || bar.GetComponent<Renderer>().forceRenderingOff, Is.False);
            Assert.That(disguise.Count, Is.Zero);
        }

        [Test]
        public void DownedOrUnbound_IsRestored_WhileOthersStayHidden()
        {
            var downed = AddUnit(Team.Enemy, out var downedBody);
            var pooled = AddUnit(Team.Enemy, out var pooledBody);
            AddUnit(Team.Enemy, out var other);
            disguise.Show(shape);
            disguise.Refresh();

            downed.Unit.TakeDamage(new DamageInfo(1000, DamageKind.NormalAttack));
            pooled.Unbind();
            pooled.gameObject.SetActive(false);
            disguise.Refresh();

            Assert.That(downedBody.forceRenderingOff || pooledBody.forceRenderingOff, Is.False);
            Assert.That(other.forceRenderingOff, Is.True);
            Assert.That(disguise.Count, Is.EqualTo(1));
        }

        private UnitLink AddUnit(Team team, out Renderer body)
        {
            var root = NewObject("Unit");
            var part = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            part.transform.SetParent(root.transform, false);
            body = part.GetComponent<Renderer>();
            var link = root.AddComponent<UnitLink>();
            link.Bind(new UnitRegistry().Create(
                new UnitDefinition(100, false, false, 0f, RevivePointRule.DownedPosition, 1f), team, default));
            return link;
        }

        private GameObject NewObject(string name)
        {
            var item = new GameObject(name);
            objects.Add(item);
            return item;
        }
    }
}
