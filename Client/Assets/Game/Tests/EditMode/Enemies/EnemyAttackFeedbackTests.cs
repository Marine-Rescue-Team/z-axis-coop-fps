using System.Linq;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Enemies.Tests
{
    /// <summary>적의 공격 표시(#199). 실제 프리팹에 표시가 이어져 있는지와 내밀기를 본다.</summary>
    public class EnemyAttackFeedbackTests
    {
        private const string Folder = "Assets/Game/Prefabs/Enemies/";

        [TestCase("Potbelly")]
        [TestCase("Lanky")]
        [TestCase("ToySoldier")]
        [TestCase("TreeMan")]
        [TestCase("FakeSanta")]
        public void EnemyPrefab_HasEveryEffect(string name)
        {
            var feedback = Load(name).GetComponent<EnemyAttackFeedback>();
            Assert.That(feedback, Is.Not.Null);
            var data = new SerializedObject(feedback);
            foreach (var field in new[] { "visual", "hitPrefab", "muzzleFlashPrefab", "tracerPrefab" })
            {
                Assert.That(data.FindProperty(field).objectReferenceValue, Is.Not.Null, field);
            }
        }

        [TestCase("LankyProjectile", true)]
        [TestCase("TreeManBulb", false)]
        public void ProjectilePrefab_HasABlast_ThatRemovesItself(string name, bool showsRadius)
        {
            var data = new SerializedObject(Load(name).GetComponent<EnemyProjectile>());
            var blast = (GameObject)data.FindProperty("blastPrefab").objectReferenceValue;

            Assert.That(blast.GetComponent<FeedbackLifetime>().Lifetime, Is.GreaterThan(0f));
            Assert.That(blast.GetComponentsInChildren<IFeedbackRadius>(true).Any(), Is.EqualTo(showsRadius));
            Assert.That(blast.GetComponentInChildren<Collider>(true), Is.Null);
        }

        [Test]
        public void Melee_LungesForward_AndComesBack()
        {
            var enemy = Object.Instantiate(Load("Potbelly"));
            try
            {
                var feedback = enemy.GetComponent<EnemyAttackFeedback>();
                var data = new SerializedObject(feedback);
                data.FindProperty("hitPrefab").objectReferenceValue = null;
                data.ApplyModifiedPropertiesWithoutUndo();
                var visual = enemy.transform.Find("Visual");
                var rest = visual.localPosition;

                feedback.Show(new EnemyAttackView { Kind = EnemyAttackKind.Melee, To = Vector3.forward });
                feedback.Step(0.1f);
                Assert.That(visual.localPosition.z, Is.GreaterThan(rest.z + 0.1f));

                // 도중에 또 때려도 제자리는 처음 자리다.
                feedback.Show(new EnemyAttackView { Kind = EnemyAttackKind.Melee, To = Vector3.forward });
                feedback.Step(1f);
                Assert.That(visual.localPosition, Is.EqualTo(rest));
            }
            finally
            {
                Object.DestroyImmediate(enemy);
            }
        }

        private static GameObject Load(string name)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".prefab");
        }
    }
}
