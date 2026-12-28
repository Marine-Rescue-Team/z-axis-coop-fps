using System;
using System.Collections.Generic;
using System.Linq;
using Game.Characters.Editor;
using Game.Core;
using Game.Runtime.Feedback;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools.Utils;
using Object = UnityEngine.Object;

namespace Game.Runtime.Tests
{
    // 쓰러질 때 몸을 래그돌로(#264): 프리팹 구성(뼈 수, 관절 연결, 평소 꺼짐, 레이어), 빌더(다시 만들기, 없는 뼈),
    // 상태 전환(쓰러짐·부활·연결 해제·다시 연결, 굳히기), 그래픽 없는 실행, 부활 뒤 자세 복원, 캐릭터와의 충돌 끄기, 여러 명.
    public class CharacterRagdollTests
    {
        private const string PrefabPath = "Assets/Game/Prefabs/EmberPlayer.prefab";
        private static readonly Vector3 Away = new Vector3(2000f, 0f, 2000f);

        private readonly List<GameObject> created = new List<GameObject>();
        private Func<bool> savedHasGraphics;
        private UnitRegistry registry;

        private static GameObject Prefab => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);

        [SetUp]
        public void SetUp()
        {
            savedHasGraphics = CharacterRagdoll.HasGraphics;
            CharacterRagdoll.HasGraphics = () => true;
            registry = new UnitRegistry();
        }

        [TearDown]
        public void TearDown()
        {
            CharacterRagdoll.HasGraphics = savedHasGraphics;
            foreach (var gameObject in created)
            {
                if (gameObject != null)
                {
                    Object.DestroyImmediate(gameObject);
                }
            }

            created.Clear();
        }

        private CharacterRagdoll NewEmber(Vector3 offset)
        {
            var instance = Object.Instantiate(Prefab, Away + offset, Quaternion.identity);
            created.Add(instance);
            var ragdoll = instance.GetComponent<CharacterRagdoll>();
            ragdoll.Initialize(); // 에디트 모드에서는 Awake가 불리지 않는다.
            Physics.SyncTransforms();
            return ragdoll;
        }

        private Unit Bind(CharacterRagdoll ragdoll, Team team = Team.Player, bool removeOnDowned = false)
        {
            var definition = new UnitDefinition(100, removeOnDowned, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            var unit = registry.Create(definition, team, ragdoll.transform.position.ToNumerics());
            ragdoll.GetComponent<UnitLink>().Bind(unit);
            return unit;
        }

        private static void Down(Unit unit)
        {
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.TerrainDevice));
        }

        private static IEnumerable<Collider> AllColliders(CharacterRagdoll ragdoll) => ragdoll.Colliders;

        private static void AssertStanding(CharacterRagdoll ragdoll)
        {
            Assert.That(ragdoll.IsActive, Is.False);
            Assert.That(ragdoll.Animator.enabled, Is.True);
            Assert.That(ragdoll.Bodies.All(b => b.isKinematic), Is.True);
            Assert.That(ragdoll.Bodies.All(b => b.interpolation == RigidbodyInterpolation.None), Is.True);
            Assert.That(AllColliders(ragdoll).All(c => !c.enabled), Is.True);
        }

        private static void AssertFallen(CharacterRagdoll ragdoll)
        {
            Assert.That(ragdoll.IsActive, Is.True);
            Assert.That(ragdoll.Animator.enabled, Is.False);
            Assert.That(ragdoll.Bodies.All(b => !b.isKinematic), Is.True);
            Assert.That(ragdoll.Bodies.All(b => b.collisionDetectionMode == CollisionDetectionMode.ContinuousDynamic), Is.True);
            Assert.That(AllColliders(ragdoll).All(c => c.enabled), Is.True);
        }

        [Test]
        public void Prefab_HasElevenRagdollBonesJoinedToTheirParents_AllOffByDefault()
        {
            var ragdoll = Prefab.GetComponent<CharacterRagdoll>();
            Assert.That(ragdoll, Is.Not.Null);
            Assert.That(ragdoll.Animator, Is.SameAs(Prefab.GetComponent<CharacterAnimationDriver>().Animator));
            Assert.That(ragdoll.Bodies.Select(b => b.name), Is.EqualTo(RagdollBuilder.EmberMapping.Select(s => s.Bone)));
            Assert.That(ragdoll.Bodies.Count, Is.EqualTo(11));
            Assert.That(ragdoll.Bodies.Sum(b => b.mass), Is.InRange(50f, 70f));

            foreach (var body in ragdoll.Bodies)
            {
                Assert.That(body.transform.IsChildOf(ragdoll.Animator.transform), Is.True, body.name);
                Assert.That(body.isKinematic, Is.True, body.name);
                Assert.That(body.interpolation, Is.EqualTo(RigidbodyInterpolation.None), body.name);
                Assert.That(body.gameObject.layer, Is.EqualTo(RagdollBuilder.IgnoreRaycastLayer), body.name);
                var colliders = RagdollBuilder.CollidersOf(body);
                Assert.That(colliders, Is.Not.Empty, body.name);
                Assert.That(colliders.All(c => !c.enabled && !c.isTrigger && c.gameObject.layer == RagdollBuilder.IgnoreRaycastLayer),
                    Is.True, body.name);
            }

            // 뿌리(골반)는 관절이 없고, 나머지는 하나씩 가장 가까운 조상 래그돌 뼈에 이어진다. 꺾임 범위는 low ≤ 0 ≤ high다.
            Assert.That(ragdoll.Bodies[0].GetComponent<Joint>(), Is.Null);
            foreach (var body in ragdoll.Bodies.Skip(1))
            {
                var joints = body.GetComponents<Joint>();
                Assert.That(joints.Length, Is.EqualTo(1), body.name);
                var joint = joints[0] as CharacterJoint;
                Assert.That(joint, Is.Not.Null, body.name);
                Assert.That(joint.connectedBody, Is.SameAs(body.transform.parent.GetComponentInParent<Rigidbody>(true)), body.name);
                Assert.That(ragdoll.Bodies, Has.Member(joint.connectedBody), body.name);
                Assert.That(joint.lowTwistLimit.limit, Is.LessThanOrEqualTo(0f), body.name);
                Assert.That(joint.highTwistLimit.limit, Is.GreaterThan(0f), body.name);
                Assert.That(joint.swing1Limit.limit, Is.GreaterThan(0f), body.name);
                Assert.That(joint.swing2Limit.limit, Is.GreaterThan(0f), body.name);
                Assert.That(joint.enableProjection, Is.True, body.name);
                Assert.That(joint.autoConfigureConnectedAnchor, Is.False, body.name);
                Assert.That(joint.connectedBody.transform.TransformPoint(joint.connectedAnchor),
                    Is.EqualTo(body.transform.position).Using(new Vector3EqualityComparer(1e-4f)), body.name);
            }

            // 손의 소켓(오른 아래팔 아래) 아래 놓인 소총(Ember_Rifle)이 자기 강체를 가진 손에 든 물건이다(쓰러지면 손을 놓는다, #269).
            // 충돌 범위는 무기 프리팹이 가진 상자(무기 로컬 축으로 메시를 감싼다)다. 소켓은 손의 자리일 뿐 강체·충돌체가 없다.
            // 렌더러는 판정 레이어가 아니라 몸 레이어 그대로다.
            var socket = Prefab.GetComponentsInChildren<Transform>(true).Single(t => t.name == "WeaponSocket");
            Assert.That(socket.IsChildOf(ragdoll.Bodies.Single(b => b.name == "CC_Base_R_Forearm").transform), Is.True);
            Assert.That(socket.GetComponent<Rigidbody>(), Is.Null);
            Assert.That(socket.GetComponent<Collider>(), Is.Null);
            Assert.That(socket.gameObject.layer, Is.EqualTo(0));
            Assert.That(ragdoll.HeldItems.Count, Is.EqualTo(1));
            var item = ragdoll.HeldItems[0];
            Assert.That(item.name, Is.EqualTo("Ember_Rifle"));
            Assert.That(item.transform.parent, Is.SameAs(socket));
            Assert.That(item.isKinematic, Is.True);
            Assert.That(item.interpolation, Is.EqualTo(RigidbodyInterpolation.None));
            Assert.That(item.mass, Is.EqualTo(RagdollBuilder.HeldItemMass));
            Assert.That(item.angularDamping, Is.EqualTo(RagdollBuilder.HeldItemAngularDamping));
            Assert.That(item.gameObject.layer, Is.EqualTo(RagdollBuilder.IgnoreRaycastLayer));
            Assert.That(item.GetComponent<Renderer>(), Is.Null);
            var box = item.GetComponent<BoxCollider>();
            Assert.That(box.enabled, Is.False);
            Assert.That(item.GetComponent<Joint>(), Is.Null);
            Assert.That(item.GetComponentsInChildren<Collider>(true), Is.EqualTo(new Collider[] { box }));

            // 상자는 무기 프리팹의 것이다(엠버 프리팹이 덮어쓰지 않는다). 무기 로컬 축의 메시 경계와 같다(길쭉하고 얇다).
            var weaponPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Weapons/Ember_Rifle.prefab");
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(box), Is.SameAs(weaponPrefab.GetComponent<BoxCollider>()));
            var fitted = new GameObject("Fit").AddComponent<BoxCollider>();
            created.Add(fitted.gameObject);
            var copy = Object.Instantiate(weaponPrefab);
            created.Add(copy);
            RagdollBuilder.FitHeldItemBox(copy.transform, fitted);
            Assert.That(box.size, Is.EqualTo(fitted.size).Using(new Vector3EqualityComparer(1e-5f)));
            Assert.That(box.center, Is.EqualTo(fitted.center).Using(new Vector3EqualityComparer(1e-5f)));
            Assert.That(box.size.z, Is.GreaterThan(box.size.y * 2f));
            Assert.That(box.size.y, Is.GreaterThan(box.size.x * 2f));
            Assert.That(Prefab.GetComponentsInChildren<Renderer>(true).Where(r => r.transform.IsChildOf(ragdoll.Animator.transform))
                .All(r => r.gameObject.layer == PlayerLocality.OtherBodyLayer), Is.True);
        }

        [Test]
        public void Prefab_RestPoseOverlapsAreExactlyTheIgnoredPairs()
        {
            // 기본 자세에서 관절로 잇지 않은 두 뼈의 충돌체가 겹치면 무너질 때 튄다. 그런 쌍은 모두 ignoredPairs에 있어야 한다.
            var ragdoll = NewEmber(Vector3.zero);
            var ignored = new HashSet<(Collider, Collider)>();
            for (var i = 0; i < ragdoll.IgnoredPairCount; i++)
            {
                var (a, b) = ragdoll.IgnoredPair(i);
                ignored.Add((a, b));
                ignored.Add((b, a));
            }

            // 손에 든 물건(자기 강체)은 쓰러질 때 몸 전체와 충돌을 끄므로 여기서는 뼈의 충돌체만 본다.
            var colliders = ragdoll.Colliders.Where(c => ragdoll.Bodies.Contains(c.GetComponentInParent<Rigidbody>())).ToList();
            Assert.That(colliders.Count, Is.EqualTo(ragdoll.Colliders.Count - 1));
            foreach (var collider in colliders)
            {
                collider.enabled = true;
            }

            var overlaps = new List<string>();
            for (var i = 0; i < colliders.Count; i++)
            {
                for (var j = i + 1; j < colliders.Count; j++)
                {
                    var a = colliders[i];
                    var b = colliders[j];
                    var bodyA = a.GetComponentInParent<Rigidbody>();
                    var bodyB = b.GetComponentInParent<Rigidbody>();
                    var joined = bodyA == bodyB || (bodyA.TryGetComponent<Joint>(out var ja) && ja.connectedBody == bodyB) ||
                                 (bodyB.TryGetComponent<Joint>(out var jb) && jb.connectedBody == bodyA);
                    if (joined || ignored.Contains((a, b)))
                    {
                        continue;
                    }

                    if (Physics.ComputePenetration(a, a.transform.position, a.transform.rotation, b, b.transform.position,
                            b.transform.rotation, out _, out _))
                    {
                        overlaps.Add(a.name + " x " + b.name);
                    }
                }
            }

            Assert.That(overlaps, Is.Empty);
        }

        [Test]
        public void Builder_RebuildsTheSameRagdollAndCanRunTwice()
        {
            // 프리팹이 빌더의 결과와 같다(손으로 고친 것이 없다). 두 번 돌려도 뼈마다 강체·관절이 하나씩이다.
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var expected = Prefab.GetComponent<CharacterRagdoll>();
                RagdollBuilder.Build(root, RagdollBuilder.EmberMapping);
                var rebuilt = RagdollBuilder.Build(root, RagdollBuilder.EmberMapping);
                Assert.That(rebuilt.Bodies.Count, Is.EqualTo(expected.Bodies.Count));
                Assert.That(rebuilt.IgnoredPairCount, Is.EqualTo(expected.IgnoredPairCount));
                Assert.That(root.GetComponentsInChildren<Rigidbody>(true).Length, Is.EqualTo(12)); // 뼈 11개와 손에 든 소총
                Assert.That(rebuilt.HeldItems.Count, Is.EqualTo(1));
                Assert.That(rebuilt.HeldItems[0].name, Is.EqualTo("Ember_Rifle"));
                Assert.That(root.GetComponentsInChildren<CharacterJoint>(true).Length, Is.EqualTo(10));
                for (var i = 0; i < rebuilt.Bodies.Count; i++)
                {
                    var built = RagdollBuilder.CollidersOf(rebuilt.Bodies[i]);
                    var saved = RagdollBuilder.CollidersOf(expected.Bodies[i]);
                    Assert.That(built.Count, Is.EqualTo(saved.Count), rebuilt.Bodies[i].name);
                    for (var c = 0; c < built.Count; c++)
                    {
                        Assert.That(built[c].GetType(), Is.EqualTo(saved[c].GetType()));
                        Assert.That(Shape(built[c]), Is.EqualTo(Shape(saved[c])).Using(Vector3EqualityComparer.Instance),
                            rebuilt.Bodies[i].name);
                    }

                    Assert.That(rebuilt.Bodies[i].mass, Is.EqualTo(expected.Bodies[i].mass));
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // 충돌체 크기를 비교할 값(상자 크기, 캡슐 반지름·높이·방향).
        private static Vector3 Shape(Collider collider)
        {
            switch (collider)
            {
                case BoxCollider box: return box.size;
                case CapsuleCollider capsule: return new Vector3(capsule.radius, capsule.height, capsule.direction);
                default: return Vector3.zero;
            }
        }

        [Test]
        public void Prefab_HipBoxIsTheFixedValue_CoveringTheButtNotTheTail()
        {
            // 골반 상자는 사람이 정한 값(꼬리는 빼고 엉덩이까지)이고, 빌더는 살 메시로 다시 재지 않고 그 값을 쓴다.
            var spec = RagdollBuilder.EmberMapping[0];
            Assert.That(spec.Shape, Is.EqualTo(RagdollShape.Box));
            var hip = Prefab.GetComponent<CharacterRagdoll>().Bodies[0].GetComponent<BoxCollider>();
            Assert.That(hip.center, Is.EqualTo(new Vector3(-0.004689193f, 0.012629336f, 0.11908185f)));
            Assert.That(hip.size, Is.EqualTo(new Vector3(0.4717102f, 0.36355984f, 0.36795485f)));
            Assert.That(hip.center, Is.EqualTo(spec.BoxCenter));
            Assert.That(hip.size, Is.EqualTo(spec.BoxSize));
        }

        [Test]
        public void Builder_MissingBone_Throws()
        {
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var mapping = new[] { new RagdollBoneSpec { Bone = "NoSuchBone", Shape = RagdollShape.MeshBox, Mass = 1f } };
                Assert.Throws<InvalidOperationException>(() => RagdollBuilder.Build(root, mapping));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [Test]
        public void Downed_FallsAndRevived_StandsBackInTheSamePose()
        {
            var ragdoll = NewEmber(Vector3.zero);
            var unit = Bind(ragdoll);
            AssertStanding(ragdoll);
            var bones = ragdoll.Bodies.Select(b => b.transform).ToArray();
            var positions = bones.Select(t => t.localPosition).ToArray();
            var rotations = bones.Select(t => t.localRotation).ToArray();
            var weapon = ragdoll.HeldItems.Single().transform;
            var weaponParent = weapon.parent;
            var weaponLocal = weapon.localPosition;

            Down(unit);
            AssertFallen(ragdoll);

            // 물리가 뼈를 옮긴 것처럼 흐트러뜨린다(관절이 늘어난 것 포함).
            foreach (var bone in bones)
            {
                bone.localPosition += new Vector3(0.1f, -0.2f, 0.05f);
                bone.localRotation *= Quaternion.Euler(30f, 45f, -20f);
            }

            unit.Revive(unit.Position + new System.Numerics.Vector3(3f, 0f, 0f), 100);
            AssertStanding(ragdoll);
            for (var i = 0; i < bones.Length; i++)
            {
                Assert.That(bones[i].localPosition, Is.EqualTo(positions[i]).Using(Vector3EqualityComparer.Instance), bones[i].name);
                Assert.That(Quaternion.Angle(bones[i].localRotation, rotations[i]), Is.LessThan(0.01f), bones[i].name);
            }

            // 몸은 부활 자리(UnitLink가 옮긴 오브젝트)에 그대로 서고, 무기는 손에 그대로 있다.
            Assert.That(ragdoll.transform.position, Is.EqualTo(Away + new Vector3(3f, 0f, 0f)).Using(Vector3EqualityComparer.Instance));
            Assert.That(ragdoll.Bodies[0].transform.position - ragdoll.transform.position,
                Is.EqualTo(Prefab.GetComponent<CharacterRagdoll>().Bodies[0].transform.position - Prefab.transform.position)
                    .Using(new Vector3EqualityComparer(1e-4f)));
            Assert.That(weapon.parent, Is.SameAs(weaponParent));
            Assert.That(weapon.localPosition, Is.EqualTo(weaponLocal).Using(Vector3EqualityComparer.Instance));

            // 다시 쓰러지고 일어나도 같다.
            Down(unit);
            AssertFallen(ragdoll);
            unit.Revive(unit.Position, 100);
            AssertStanding(ragdoll);
        }

        [Test]
        public void Downed_BodySkinBoundsFollowTheBones_UntilRevived()
        {
            // 스킨 메시 경계는 캡슐에 남는 뿌리 뼈를 따라가므로, 무너진 동안은 뼈로 다시 재야 멀리 굴러간 몸이 그려진다.
            var ragdoll = NewEmber(Vector3.zero);
            var skins = ragdoll.Animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.That(skins, Is.Not.Empty);
            var before = skins.Select(skin => skin.updateWhenOffscreen).ToArray();
            var unit = Bind(ragdoll);

            Down(unit);
            Assert.That(skins.All(skin => skin.updateWhenOffscreen), Is.True);

            unit.Revive(unit.Position, 100);
            Assert.That(skins.Select(skin => skin.updateWhenOffscreen).ToArray(), Is.EqualTo(before));
        }

        [Test]
        public void NoGraphics_DownedDoesNotFall()
        {
            CharacterRagdoll.HasGraphics = () => false;
            var ragdoll = NewEmber(Vector3.zero);
            var unit = Bind(ragdoll);
            Down(unit);
            AssertStanding(ragdoll);
            unit.Revive(unit.Position, 100);
            AssertStanding(ragdoll);
        }

        [Test]
        public void BindingAnAlreadyDownedUnit_Falls_AndUnbindOrNewUnit_StandsUp()
        {
            var ragdoll = NewEmber(Vector3.zero);
            var link = ragdoll.GetComponent<UnitLink>();
            var first = Bind(ragdoll);
            Down(first);
            AssertFallen(ragdoll);

            // 제거되지 않은 채 연결이 풀리면(판 재시작 등) 일어선다.
            link.Unbind();
            AssertStanding(ragdoll);

            // 이미 쓰러진 유닛을 연결하면 바로 무너진다. 새 유닛(살아 있는)을 연결하면 일어선다.
            link.Bind(first);
            AssertFallen(ragdoll);
            Bind(ragdoll);
            AssertStanding(ragdoll);
        }

        [Test]
        public void RemovedEnemy_StaysFallen_AndDownedBodyCollidersLeavesTheRagdollAlone()
        {
            // 쓰러지자마자 제거되는 적: 연결이 풀려도 무너진 채로 둔다. 몸 캡슐은 DownedBodyColliders가 끄고, 래그돌 충돌체는 켜진 채다.
            var ragdoll = NewEmber(Vector3.zero);
            var controller = ragdoll.GetComponent<CharacterController>();
            var unit = Bind(ragdoll, Team.Enemy, removeOnDowned: true);
            Down(unit);
            Assert.That(unit.IsRemoved, Is.True);
            Assert.That(ragdoll.GetComponent<UnitLink>().Unit, Is.Null);
            AssertFallen(ragdoll);
            Assert.That(controller.enabled, Is.False);
            Assert.That(ragdoll.Colliders.All(c => CharacterRagdoll.IsRagdollPart(c)), Is.True);

            // 같은 오브젝트에 새 유닛(풀 재사용): 일어서고 캡슐도 돌아온다.
            Bind(ragdoll, Team.Enemy);
            AssertStanding(ragdoll);
            Assert.That(controller.enabled, Is.True);
        }

        [Test]
        public void DownedEnemyThatRevives_RestoresItsCapsuleButNotTheRagdollColliders()
        {
            // DownedBodyColliders는 래그돌 충돌체를 기억했다 켜지 않는다(서 있는 몸에 충돌체가 남지 않는다).
            var ragdoll = NewEmber(Vector3.zero);
            var controller = ragdoll.GetComponent<CharacterController>();
            var unit = Bind(ragdoll, Team.Enemy);
            Down(unit);
            AssertFallen(ragdoll);
            Assert.That(controller.enabled, Is.False);
            unit.Revive(unit.Position, 100);
            AssertStanding(ragdoll);
            Assert.That(controller.enabled, Is.True);
        }

        [Test]
        public void Fallen_InheritsMovingSpeed_OrTipsBackwardWhenStanding()
        {
            var runner = NewEmber(Vector3.zero);
            var runnerUnit = Bind(runner);
            runner.Track(0.1f);
            runner.transform.position += new Vector3(0f, 0f, 0.5f); // 5 m/s 앞으로
            runner.Track(0.1f);
            Down(runnerUnit);
            foreach (var body in runner.Bodies)
            {
                Assert.That(body.linearVelocity, Is.EqualTo(new Vector3(0f, 0f, 5f)).Using(new Vector3EqualityComparer(1e-3f)), body.name);
            }

            // 순간 이동은 속도로 보지 않는다(maxInheritedSpeed까지만 이어받는다).
            var teleported = NewEmber(new Vector3(10f, 0f, 0f));
            var teleportedUnit = Bind(teleported);
            teleported.Track(0.1f);
            teleported.transform.position += new Vector3(0f, 0f, 30f);
            teleported.Track(0.1f);
            Down(teleportedUnit);
            Assert.That(teleported.Bodies[0].linearVelocity.z, Is.LessThan(0f)); // 서 있던 것으로 보고 뒤로 넘어간다.

            // 서 있던 몸: 발을 축으로 뒤로 넘어가기 시작한다(높은 뼈일수록 빠르다).
            var stander = NewEmber(new Vector3(20f, 0f, 0f));
            Down(Bind(stander));
            var hip = stander.Bodies[0];
            var head = stander.Bodies.Single(b => b.name == "CC_Base_Head");
            Assert.That(hip.linearVelocity.z, Is.LessThan(0f));
            Assert.That(head.linearVelocity.z, Is.LessThan(hip.linearVelocity.z));
            Assert.That(Mathf.Abs(head.linearVelocity.x), Is.LessThan(1e-3f));
        }

        private static void Down(Unit unit, Vector3 direction)
        {
            unit.TakeDamage(new DamageInfo(unit.CurrentHealth, DamageKind.NormalAttack, null, direction.ToNumerics()));
        }

        [Test]
        public void Fallen_ByDirectedHit_TipsTowardTheHitDirection_EachEmberItsOwn()
        {
            // #267: 쓰러뜨린 피해가 민 방향으로(뒤 대신) 발을 축으로 넘어간다. 여러 엠버가 동시에 각자의 방향으로.
            var directions = new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            var embers = new CharacterRagdoll[directions.Length];
            for (var i = 0; i < directions.Length; i++)
            {
                embers[i] = NewEmber(new Vector3(10f * i, 0f, 0f));
                // 위아래 성분은 버리고 수평 방향만 쓴다(위에서 아래로 비스듬히 쏜 총알).
                Down(Bind(embers[i]), directions[i] * 3f + Vector3.down);
            }

            for (var i = 0; i < directions.Length; i++)
            {
                var ember = embers[i];
                var feet = ember.transform.position.y;
                foreach (var body in ember.Bodies)
                {
                    var expected = directions[i] * (ember.HitTipRate * Mathf.Max(0f, body.position.y - feet));
                    Assert.That(body.linearVelocity, Is.EqualTo(expected).Using(new Vector3EqualityComparer(1e-3f)),
                        directions[i] + " " + body.name);
                }

                var head = ember.Bodies.Single(b => b.name == "CC_Base_Head");
                Assert.That(Vector3.Dot(head.linearVelocity, directions[i]), Is.GreaterThan(Vector3.Dot(ember.Bodies[0].linearVelocity, directions[i])));
                Assert.That(Vector3.Dot(ember.Bodies[0].linearVelocity, directions[i]), Is.GreaterThan(0.5f));
            }
        }

        [Test]
        public void Fallen_ByDirectedHitWhileRunning_KeepsRunningSpeedAndAddsTheHitTip()
        {
            var runner = NewEmber(Vector3.zero);
            var unit = Bind(runner);
            runner.Track(0.1f);
            runner.transform.position += new Vector3(0f, 0f, 0.5f); // 5 m/s 앞으로
            runner.Track(0.1f);
            Down(unit, Vector3.right); // 옆(왼쪽에서 온 공격이 오른쪽으로 민다)

            var feet = runner.transform.position.y;
            foreach (var body in runner.Bodies)
            {
                var expected = new Vector3(runner.HitTipRate * Mathf.Max(0f, body.position.y - feet), 0f, 5f);
                Assert.That(body.linearVelocity, Is.EqualTo(expected).Using(new Vector3EqualityComparer(1e-3f)), body.name);
            }
        }

        [Test]
        public void Fallen_ByHitWithoutHorizontalDirection_TipsBackwardAsBefore()
        {
            // 방향 없는 피해, 거의 위아래로만 민 피해는 예전처럼 서 있으면 뒤로 넘어간다.
            var plain = NewEmber(Vector3.zero);
            Down(Bind(plain));
            var vertical = NewEmber(new Vector3(10f, 0f, 0f));
            Down(Bind(vertical), Vector3.down);

            foreach (var ember in new[] { plain, vertical })
            {
                var hip = ember.Bodies[0];
                Assert.That(hip.linearVelocity.z, Is.LessThan(0f));
                Assert.That(Mathf.Abs(hip.linearVelocity.x), Is.LessThan(1e-3f));
            }

            Assert.That(vertical.Bodies[0].linearVelocity, Is.EqualTo(plain.Bodies[0].linearVelocity).Using(new Vector3EqualityComparer(1e-3f)));
        }

        [Test]
        public void Fallen_SettlesIntoAFrozenPose_AndStillStandsUpOnRevive()
        {
            var ragdoll = NewEmber(Vector3.zero);
            var unit = Bind(ragdoll);
            Down(unit);
            ragdoll.Settle(0.1f);
            Assert.That(ragdoll.IsResting, Is.False); // 아직 움직이는 중(뒤로 넘어가는 속도)

            // 쓰러지고 0.6초가 지난 뒤 모든 뼈(와 옆으로 누운 떨어진 총)가 멈춘 채 0.5초 이어지면 굳는다.
            foreach (var body in ragdoll.Bodies.Concat(ragdoll.HeldItems))
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            ragdoll.HeldItems[0].rotation = Quaternion.Euler(0f, 0f, 90f);

            for (var i = 0; i < 12; i++)
            {
                ragdoll.Settle(0.1f);
            }

            Assert.That(ragdoll.IsResting, Is.True);
            Assert.That(ragdoll.Bodies.All(b => b.isKinematic), Is.True);
            Assert.That(ragdoll.Colliders.All(c => c.enabled), Is.True);
            Assert.That(ragdoll.Animator.enabled, Is.False);

            unit.Revive(unit.Position, 100);
            AssertStanding(ragdoll);
            Assert.That(ragdoll.IsResting, Is.False);

            // 계속 움직여도 maxFallTime(5초)이 지나면 굳는다.
            Down(unit);
            for (var i = 0; i < 52; i++)
            {
                ragdoll.Bodies[0].linearVelocity = Vector3.up;
                ragdoll.Settle(0.1f);
            }

            Assert.That(ragdoll.IsResting, Is.True);
        }

        [Test]
        public void Fallen_IgnoresOwnCapsuleAndNearbyCharacters_EvenAfterTheyAreReEnabled()
        {
            var ragdoll = NewEmber(Vector3.zero);
            var other = NewEmber(new Vector3(1.5f, 0f, 0f));
            Bind(other);
            var otherController = other.GetComponent<CharacterController>();
            var far = NewEmber(new Vector3(10f, 0f, 0f));
            var unit = Bind(ragdoll);
            Down(unit);

            var own = ragdoll.GetComponent<CharacterController>();
            foreach (var part in ragdoll.Colliders)
            {
                Assert.That(Physics.GetIgnoreCollision(part, own), Is.True, part.name);
                Assert.That(Physics.GetIgnoreCollision(part, otherController), Is.True, part.name);
                Assert.That(Physics.GetIgnoreCollision(part, far.GetComponent<CharacterController>()), Is.False, part.name);
            }

            // 껐다 켠 캐릭터(부활 자리로 옮길 때 UnitLink가 그런다)는 다음 검사에서 다시 무시한다.
            otherController.enabled = false;
            otherController.enabled = true;
            Physics.SyncTransforms();
            ragdoll.IgnoreNearbyCharacters();
            Assert.That(ragdoll.Colliders.All(part => Physics.GetIgnoreCollision(part, otherController)), Is.True);

            // 다른 엠버는 제 몸대로다(쓰러지지 않았다).
            AssertStanding(other);
            AssertStanding(far);
        }

        [Test]
        public void Fallen_CharacterWalksThroughTheBody_NotOverIt()
        {
            // 무너진 몸(여기서는 서 있던 자세 그대로 켜진 충돌체)을 다른 캐릭터가 걸어 지나가도 막히거나 올라타지 않는다.
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.Add(floor);
            floor.transform.position = Away + new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            var ragdoll = NewEmber(Vector3.zero);
            ragdoll.GetComponent<CharacterController>().enabled = false; // 쓰러진 몸의 캡슐은 따로 두고 래그돌만 본다.
            CharacterController NewWalker()
            {
                var walker = new GameObject("Walker");
                created.Add(walker);
                walker.transform.position = Away + new Vector3(-2f, 0f, 0.1f);
                var controller = walker.AddComponent<CharacterController>();
                controller.center = new Vector3(0f, 0.9f, 0f);
                controller.height = 1.8f;
                controller.radius = 0.35f;
                Physics.SyncTransforms();
                return controller;
            }

            // 4m를 걸리고 (끝 x, 가장 높이 올라간 값)을 돌려준다. 먼저 바닥에 앉힌다(처음 움직일 때 피부 두께만큼 뜬다).
            (float endX, float rise) Walk(CharacterController controller)
            {
                for (var i = 0; i < 3; i++)
                {
                    controller.Move(new Vector3(0.001f, -0.1f, 0f));
                }

                var startY = controller.transform.position.y;
                var rise = 0f;
                for (var i = 0; i < 60; i++)
                {
                    controller.Move(new Vector3(0.1f, -0.05f, 0f));
                    rise = Mathf.Max(rise, controller.transform.position.y - startY);
                }

                return (controller.transform.position.x - Away.x, rise);
            }

            var walker = NewWalker();
            Down(Bind(ragdoll));
            ragdoll.IgnoreNearbyCharacters();
            var (endX, rise) = Walk(walker);
            Assert.That(endX, Is.GreaterThan(3.9f));
            Assert.That(rise, Is.LessThan(0.01f));

            // 대조: 충돌을 끄지 않은 캐릭터는 몸에 막히거나 올라탄다(이 시험이 부딪침을 볼 수 있다).
            walker.enabled = false;
            var control = NewWalker();
            foreach (var part in ragdoll.Colliders)
            {
                Physics.IgnoreCollision(part, control, false);
            }

            var (controlEndX, controlRise) = Walk(control);
            Assert.That(controlEndX < 3.9f || controlRise > 0.05f, Is.True, "control endX=" + controlEndX + " rise=" + controlRise);

            // 사격(기본 레이어)은 몸을 보지 않는다.
            var ray = new Ray(ragdoll.Bodies[0].transform.position + Vector3.up * 3f, Vector3.down);
            Assert.That(Physics.Raycast(ray, out var hit, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(hit.collider.gameObject, Is.SameAs(floor));
        }

        private GameObject Block(Vector3 center, Vector3 size)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.Add(block);
            block.transform.position = Away + center;
            block.transform.localScale = size;
            Physics.SyncTransforms();
            return block;
        }

        [Test]
        public void MovedWhileBeingDowned_BodyFallsFromWhereItWasSeen_AndRevivesAtTheObject()
        {
            // 공중에서 쓰러지면 Downed를 먼저 듣는 쪽(UnitLink)이 캡슐을 바닥에 내려놓은 뒤 뷰가 Downed를 전한다(#266).
            // 몸은 옮겨지기 전에 보이던 월드 자리에서 그때의 낙하 속도로 떨어지기 시작해야 한다.
            var ragdoll = NewEmber(Vector3.up * 6f);
            var root = ragdoll.transform;
            var hip = ragdoll.Bodies[0];
            var hipLocal = hip.transform.localPosition;
            var hipFromRoot = hip.transform.position - root.position;
            var definition = new UnitDefinition(100, false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            var unit = registry.Create(definition, Team.Player, root.position.ToNumerics());
            unit.Downed += _ => root.position += Vector3.down * 5.5f; // 뷰보다 먼저 듣는다(UnitLink보다도 먼저 붙인다).
            ragdoll.GetComponent<UnitLink>().Bind(unit);

            ragdoll.Track(0.1f);
            root.position += Vector3.down * 0.667f; // 6.67 m/s로 떨어지는 중
            Physics.SyncTransforms();
            ragdoll.Track(0.1f);
            var seenHip = hip.transform.position;

            Down(unit);

            Assert.That(root.position.y - Away.y, Is.EqualTo(6f - 0.667f - 5.5f).Within(1e-3f)); // 캡슐은 내려갔다.
            Assert.That(hip.transform.position, Is.EqualTo(seenHip).Using(new Vector3EqualityComparer(1e-3f)));
            Assert.That(hip.position, Is.EqualTo(seenHip).Using(new Vector3EqualityComparer(1e-3f)));
            foreach (var body in ragdoll.Bodies)
            {
                Assert.That(body.linearVelocity.y, Is.EqualTo(-6.67f).Within(1e-2f), body.name);
                Assert.That(body.position, Is.EqualTo(body.transform.position).Using(new Vector3EqualityComparer(1e-3f)), body.name);
            }

            // 뒤로 넘어뜨리는 속도는 옮겨지기 전의 발 높이 기준이다(옮겨진 거리만큼 커지지 않는다).
            Assert.That(new Vector2(hip.linearVelocity.x, hip.linearVelocity.z).magnitude, Is.LessThan(5f));

            // 부활하면 뼈 자세가 돌아와 오브젝트(부활 자리) 기준의 정상 자세로 선다.
            unit.Revive(unit.Position, 100);
            AssertStanding(ragdoll);
            Assert.That(hip.transform.localPosition, Is.EqualTo(hipLocal).Using(new Vector3EqualityComparer(1e-4f)));
            Assert.That(hip.transform.position - root.position, Is.EqualTo(hipFromRoot).Using(new Vector3EqualityComparer(1e-3f)));
        }

        [Test]
        public void RevivedElsewhere_ThenDownedAgainInTheSamePhysicsFrame_FallsFromTheNewPlace()
        {
            // 부활 자리로 옮긴 직후(물리 계산 전)의 강체는 예전 자리에 있다. 무너질 때 지금 뼈 자리에서 시작해야 한다.
            var ragdoll = NewEmber(Vector3.zero);
            var unit = Bind(ragdoll);
            Down(unit);
            unit.Revive(unit.Position + new System.Numerics.Vector3(10f, 0f, 0f), 100);
            Down(unit);
            foreach (var body in ragdoll.Bodies)
            {
                Assert.That(body.position, Is.EqualTo(body.transform.position).Using(new Vector3EqualityComparer(1e-3f)), body.name);
                Assert.That(Quaternion.Angle(body.rotation, body.transform.rotation), Is.LessThan(0.1f), body.name);
            }

            Assert.That(ragdoll.Bodies[0].position.x - Away.x, Is.EqualTo(10f).Within(0.2f));
        }

        [Test]
        public void Propped_IsNotFrozen_IsSlippery_UntilMaxStuckTime_AndRevivedRestoresMaterials()
        {
            // 쓰러진 뒤에도 선 자세 그대로(벽에 막힌 것과 같다): 버팀으로 보고 굳히지 않으며, 미끄럽게 해서 무너뜨린다.
            Block(new Vector3(0f, -0.5f, 0f), new Vector3(20f, 1f, 20f));
            var ragdoll = NewEmber(Vector3.zero);
            var unit = Bind(ragdoll);
            Down(unit);
            ragdoll.Collapse(0.02f);
            Assert.That(ragdoll.IsPropped, Is.False); // 처음 잠깐은 저절로 넘어지게 둔다.

            void StandStill()
            {
                foreach (var body in ragdoll.Bodies)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
            }

            StandStill();
            for (var i = 0; i < 10; i++)
            {
                ragdoll.Settle(0.1f);
                ragdoll.Collapse(0.02f);
            }

            Assert.That(ragdoll.IsPropped, Is.True);
            Assert.That(ragdoll.IsResting, Is.False); // 1초 동안 멈춰 있었지만 버티는 중이라 굳히지 않는다.
            Assert.That(ragdoll.Colliders.All(c => c.sharedMaterial != null && c.sharedMaterial.staticFriction == 0f), Is.True);

            for (var i = 0; i < 60 && !ragdoll.IsResting; i++)
            {
                StandStill();
                ragdoll.Settle(0.1f);
                ragdoll.Collapse(0.02f);
            }

            Assert.That(ragdoll.IsResting, Is.True); // maxStuckTime이 지나면 굳힌다.
            Assert.That(ragdoll.Colliders.All(c => c.sharedMaterial == null), Is.True);
            unit.Revive(unit.Position, 100);
            AssertStanding(ragdoll);
            Assert.That(ragdoll.Colliders.All(c => c.sharedMaterial == null), Is.True);
        }

        [Test]
        public void Propped_WhileSliding_GetsItsFrictionBack_UntilItSlowsDown()
        {
            // 버티는 몸을 미는 동안 계속 미끄러우면 몇 미터씩 미끄러져 간다(#336).
            Block(new Vector3(0f, -0.5f, 0f), new Vector3(20f, 1f, 20f));
            var ragdoll = NewEmber(Vector3.zero);
            Down(Bind(ragdoll));
            ragdoll.Settle(0.7f);

            void AssertSlippery(Vector3 hipVelocity, bool slippery)
            {
                ragdoll.Bodies[0].linearVelocity = hipVelocity;
                ragdoll.Collapse(0.02f);
                Assert.That(ragdoll.IsPropped, Is.True);
                Assert.That(ragdoll.Colliders.All(c => c.sharedMaterial != null), Is.EqualTo(slippery), hipVelocity.ToString());
                Assert.That(ragdoll.Colliders.All(c => c.sharedMaterial == null), Is.EqualTo(!slippery), hipVelocity.ToString());
            }

            AssertSlippery(Vector3.zero, true);
            AssertSlippery(new Vector3(1f, 0f, 1f), false);
            AssertSlippery(new Vector3(0.5f, -3f, 0f), true); // 주저앉는 속도는 세지 않는다.
            AssertSlippery(new Vector3(1f, -3f, 1f), true); // 떨어지는 몸은 미끄러져 가는 것이 아니다.
        }

        [Test]
        public void BentOverWithTheHipHigh_IsProppedOnlyWhenComingToRest()
        {
            // 허리를 접어 머리는 낮고 엉덩이만 높이 든 자세로 굳지 않게 한다. 떨어지거나 구르는 몸은 밀지 않는다(#336).
            Block(new Vector3(0f, -0.5f, 0f), new Vector3(20f, 1f, 20f));
            var ragdoll = NewEmber(Vector3.zero);
            Down(Bind(ragdoll));
            var hip = ragdoll.Bodies[0].position;
            foreach (var body in ragdoll.Bodies.Where(b => b.position.y > hip.y))
            {
                body.position = hip + Quaternion.Euler(110f, 0f, 0f) * (body.position - hip);
            }

            void MoveAll(Vector3 velocity)
            {
                foreach (var body in ragdoll.Bodies.Concat(ragdoll.HeldItems))
                {
                    body.linearVelocity = velocity;
                    body.angularVelocity = Vector3.zero;
                }
            }

            void AssertPropped(bool propped, string when)
            {
                ragdoll.Collapse(0.02f);
                Assert.That(ragdoll.IsPropped, Is.EqualTo(propped), when);
            }

            MoveAll(Vector3.down * 3f);
            ragdoll.Settle(0.7f);
            AssertPropped(false, "떨어지는 중");
            MoveAll(Vector3.zero);
            AssertPropped(false, "잠깐 느려진 순간");
            ragdoll.Settle(0.1f);
            AssertPropped(true, "멈춰 가는 중");
            MoveAll(Vector3.right * 0.5f);
            ragdoll.Settle(0.1f);
            AssertPropped(true, "밀려 움직이기 시작함");
            MoveAll(new Vector3(1f, -1f, 0f));
            AssertPropped(false, "구르는 중");
        }

        [Test]
        public void LyingLow_IsNotPropped()
        {
            Block(new Vector3(0f, -0.5f, 0f), new Vector3(20f, 1f, 20f));
            var ragdoll = NewEmber(Vector3.zero);
            Down(Bind(ragdoll));
            // 몸 전체를 바닥 가까이로 눕힌다(앞으로 90° 돌림).
            var pivot = Away;
            foreach (var body in ragdoll.Bodies)
            {
                body.position = pivot + Quaternion.Euler(90f, 0f, 0f) * (body.position - pivot) + Vector3.up * 0.3f;
            }

            ragdoll.Settle(0.7f);
            ragdoll.Collapse(0.02f);
            Assert.That(ragdoll.IsPropped, Is.False);
        }

        [Test]
        public void Resting_WakesWhenItsSupportGoesAway()
        {
            // 굳은 몸의 받침(여기서는 발밑 상자)이 꺼지면(부서지는 상자) 다시 움직여 떨어진다. 다른 것이 꺼져도 그대로다.
            var support = Block(new Vector3(0f, -0.5f, 0f), new Vector3(4f, 1f, 4f));
            var unrelated = Block(new Vector3(8f, 0.5f, 0f), Vector3.one);
            var ragdoll = NewEmber(Vector3.zero);
            Down(Bind(ragdoll));
            for (var i = 0; i < 70 && !ragdoll.IsResting; i++)
            {
                foreach (var body in ragdoll.Bodies)
                {
                    body.linearVelocity = Vector3.zero;
                }

                ragdoll.Settle(0.1f);
            }

            Assert.That(ragdoll.IsResting, Is.True);
            unrelated.GetComponent<Collider>().enabled = false;
            ragdoll.WakeIfUnsupported();
            Assert.That(ragdoll.IsResting, Is.True);

            support.GetComponent<Collider>().enabled = false;
            ragdoll.WakeIfUnsupported();
            Assert.That(ragdoll.IsResting, Is.False);
            AssertFallen(ragdoll);
        }

        [Test]
        public void PartsAlreadyInsideAWall_IgnoreThatWallWhileFallen_ButNotTheFloor()
        {
            // 벽에 붙어 서서 손이 벽을 뚫고 있던 채 쓰러지면, 그 뼈는 벽과 부딪치지 않는다(벽이 밀어내며 몸을 띄우지 않게). 바닥은 그대로다.
            var floor = Block(new Vector3(0f, -0.5f, 0f), new Vector3(20f, 1f, 20f)).GetComponent<Collider>();
            var ragdoll = NewEmber(Vector3.zero);
            var forearm = ragdoll.Bodies.Single(b => b.name == "CC_Base_R_Forearm").GetComponent<Collider>();
            var hand = forearm.bounds.max.z - Away.z;
            var wall = Block(new Vector3(0f, 1f, hand - 0.05f + 0.2f), new Vector3(4f, 2f, 0.4f)).GetComponent<Collider>();
            var unit = Bind(ragdoll);
            Down(unit);
            Assert.That(Physics.GetIgnoreCollision(forearm, wall), Is.True);
            Assert.That(ragdoll.Colliders.All(c => !Physics.GetIgnoreCollision(c, floor)), Is.True);

            unit.Revive(unit.Position, 100);
            Assert.That(ragdoll.Colliders.All(c => !Physics.GetIgnoreCollision(c, wall)), Is.True);
        }

        // 애니메이션 드라이버처럼 앉기 값을 넣고 애니메이터를 seconds만큼 돌려 그 자세를 보이게 한다. 모터는 건드리지 않는다(원격 캐릭터와 같다).
        private static void Show(CharacterRagdoll ragdoll, bool crouched, float seconds)
        {
            ragdoll.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            ragdoll.Animator.SetInteger("AirPhase", (int)CharacterAirPhase.Ground);
            ragdoll.Animator.SetBool("Crouched", crouched);
            for (var t = 0f; t < seconds - 1e-4f; t += 0.02f)
            {
                ragdoll.Animator.Update(0.02f);
            }

            Physics.SyncTransforms();
        }

        [Test]
        public void DownedWhileCrouched_BonesAlreadyDeepInEachOtherDoNotCollide_UntilRevived()
        {
            // #301: 앉으면 정강이가 골반 상자에 파묻힌다. 그대로 부딪치게 하면 밀어내는 힘과 관절 한계가 맞서 몸이 바닥을 따라 멀리 미끄러진다.
            var ragdoll = NewEmber(Vector3.zero);
            var parts = ragdoll.Bodies.Select(b => RagdollBuilder.CollidersOf(b).Single(c => c.GetComponentInParent<Rigidbody>(true) == b)).ToList();
            Collider Part(string bone) => parts.Single(p => p.name == bone);
            var hip = Part("CC_Base_Hip");
            var calves = new[] { Part("CC_Base_L_Calf"), Part("CC_Base_R_Calf") };
            var unit = Bind(ragdoll);
            Show(ragdoll, crouched: true, 0.5f);
            Assert.That(ragdoll.GetComponent<UnitMotorDriver>().IsCrouched, Is.False); // 모터가 아니라 화면에 나온 자세를 본다.
            Down(unit);
            Assert.That(calves.All(calf => Physics.GetIgnoreCollision(hip, calf)), Is.True);
            for (var i = 0; i < parts.Count; i++)
            {
                for (var j = i + 1; j < parts.Count; j++)
                {
                    var a = parts[i];
                    var b = parts[j];
                    var joined = (a.TryGetComponent<Joint>(out var ja) && ja.connectedBody == b.attachedRigidbody) ||
                                 (b.TryGetComponent<Joint>(out var jb) && jb.connectedBody == a.attachedRigidbody);
                    var deep = Physics.ComputePenetration(a, a.transform.position, a.transform.rotation, b, b.transform.position,
                        b.transform.rotation, out _, out var depth) && depth > 0.02f;
                    Assert.That(Physics.GetIgnoreCollision(a, b), Is.EqualTo(!joined && deep), a.name + " x " + b.name + " depth=" + depth);
                }
            }

            unit.Revive(unit.Position, 100);
            Assert.That(calves.Any(calf => Physics.GetIgnoreCollision(hip, calf)), Is.False);
        }

        [Test]
        public void DownedWhileStandingUp_StillCountsAsCrouched_ButStandingDoesNot()
        {
            // #301: 앉기를 막 풀어 아직 다리가 접혀 있을 때도 앉은 때와 같다. 다 일어섰으면 한 다리가 겹쳐 있어도(달리며 접은 다리) 그대로 부딪친다.
            var ragdoll = NewEmber(Vector3.zero);
            var hip = ragdoll.Bodies[0].GetComponent<Collider>();
            var calf = ragdoll.Bodies.Single(b => b.name == "CC_Base_L_Calf").GetComponent<Collider>();
            var unit = Bind(ragdoll);
            Show(ragdoll, crouched: true, 0.5f);
            Show(ragdoll, crouched: false, 0.04f);
            Down(unit);
            Assert.That(Physics.GetIgnoreCollision(hip, calf), Is.True);

            unit.Revive(unit.Position, 100);
            Show(ragdoll, crouched: false, 0.5f);
            FoldLeg(ragdoll, "L");
            Down(unit);
            Assert.That(IsDeep(hip, calf), Is.True);
            Assert.That(Physics.GetIgnoreCollision(hip, calf), Is.False);
        }

        private static Transform Bone(CharacterRagdoll ragdoll, string bone) => ragdoll.Bodies.Single(b => b.name == bone).transform;

        // 한 다리만 앉은 자세처럼 접어 정강이를 골반에 파묻는다. 나머지 몸은 지금 자세 그대로 둔다.
        private static void FoldLeg(CharacterRagdoll ragdoll, string side)
        {
            var leg = new[] { Bone(ragdoll, "CC_Base_" + side + "_Thigh"), Bone(ragdoll, "CC_Base_" + side + "_Calf") };
            var all = ragdoll.Animator.GetComponentsInChildren<Transform>(true);
            var before = all.Select(t => (t.localPosition, t.localRotation)).ToArray();
            ragdoll.Animator.runtimeAnimatorController.animationClips.First(c => c.name == "Ember_CrouchIdle")
                .SampleAnimation(ragdoll.Animator.gameObject, 0f);
            for (var i = 0; i < all.Length; i++)
            {
                if (!leg.Contains(all[i]))
                {
                    all[i].SetLocalPositionAndRotation(before[i].localPosition, before[i].localRotation);
                }
            }

            Physics.SyncTransforms();
        }

        private static bool IsDeep(Collider a, Collider b) => Physics.ComputePenetration(a, a.transform.position, a.transform.rotation,
            b, b.transform.position, b.transform.rotation, out _, out var depth) && depth > 0.02f;

        [TestCase("L", "Hip x L_Calf", false)]
        [TestCase("R", "Hip x R_Calf", false)]
        [TestCase("L,R", "Hip x L_Calf, Hip x R_Calf", true)]
        [TestCase("crossed", "Hip x R_Calf, R_Thigh x L_Calf, L_Calf x R_Calf", true)]
        public void DownedWhileStanding_LegsDeepInEachOtherDoNotCollide_OnlyWhenBothLegsAreTangled(string pose, string calfPairs,
            bool ignored)
        {
            // #301: 옆걸음은 두 정강이가 함께 골반에 파묻히거나 두 다리가 엇갈려 겹친다. 그대로 부딪치면 누운 채 미끄러지거나 선 채 굳는다.
            // 앞으로 달리며 정강이 하나만 접혔을 때는 끄지 않는다(끄면 좁은 곳에서 무릎 꿇고 앉은 채 굳는다). 멈춰 있어도 자세만으로 정한다.
            var ragdoll = NewEmber(Vector3.zero);
            var parts = ragdoll.Bodies.Select(b => b.GetComponent<Collider>()).ToList();
            var unit = Bind(ragdoll);
            Show(ragdoll, crouched: false, 0.5f);
            if (pose == "crossed")
            {
                var forward = ragdoll.transform.forward;
                Bone(ragdoll, "CC_Base_L_Thigh").Rotate(forward, 20f, Space.World);
                Bone(ragdoll, "CC_Base_R_Thigh").Rotate(forward, -20f, Space.World);
                Physics.SyncTransforms();
            }
            else
            {
                foreach (var side in pose.Split(','))
                {
                    FoldLeg(ragdoll, side);
                }
            }

            Down(unit);
            var deep = new List<(Collider A, Collider B)>();
            var shallow = new List<(Collider A, Collider B)>();
            for (var i = 0; i < parts.Count; i++)
            {
                for (var j = i + 1; j < parts.Count; j++)
                {
                    var (a, b) = (parts[i], parts[j]);
                    var joined = (a.TryGetComponent<Joint>(out var ja) && ja.connectedBody == b.attachedRigidbody) ||
                                 (b.TryGetComponent<Joint>(out var jb) && jb.connectedBody == a.attachedRigidbody);
                    var always = Enumerable.Range(0, ragdoll.IgnoredPairCount).Select(ragdoll.IgnoredPair)
                        .Any(p => (p.Item1 == a && p.Item2 == b) || (p.Item1 == b && p.Item2 == a));
                    if (!joined && !always)
                    {
                        (IsDeep(a, b) ? deep : shallow).Add((a, b));
                    }
                }
            }

            // 만든 자세가 뜻한 대로 겹쳤는지.
            Assert.That(string.Join(", ", deep.Where(p => p.A.name.EndsWith("Calf") || p.B.name.EndsWith("Calf"))
                .Select(p => (p.A.name + " x " + p.B.name).Replace("CC_Base_", ""))), Is.EqualTo(calfPairs));

            Assert.That(deep.Where(p => Physics.GetIgnoreCollision(p.A, p.B) != ignored).Select(p => p.A.name + " x " + p.B.name), Is.Empty);
            Assert.That(shallow.Where(p => Physics.GetIgnoreCollision(p.A, p.B)).Select(p => p.A.name + " x " + p.B.name), Is.Empty);

            unit.Revive(unit.Position, 100);
            Assert.That(deep.Where(p => Physics.GetIgnoreCollision(p.A, p.B)).Select(p => p.A.name + " x " + p.B.name), Is.Empty);

            // 되살아나 선 자세로 다시 쓰러지면 앞서 끈 것이 남지 않는다.
            Show(ragdoll, crouched: false, 0.5f);
            Down(unit);
            Assert.That(deep.Where(p => Physics.GetIgnoreCollision(p.A, p.B)).Select(p => p.A.name + " x " + p.B.name), Is.Empty);
        }

        // 손에 든 무기(소켓 아래의 소총). 쓰러지면 이것이 손을 떠난다.
        private static Transform HeldWeapon(CharacterRagdoll ragdoll) => ragdoll.HeldItems.Single().transform;

        [Test]
        public void HeldWeaponInsideAWall_IsMovedOutTowardTheBody_AndStillHitsThatWall()
        {
            // #269: 총이 벽을 뚫고 있던 채 쓰러지면, 총은 벽을 무시하지 않고(벽 너머로 떨어지지 않게) 몸 쪽으로 벽 밖까지 옮겨져 떨어진다.
            Block(new Vector3(0f, -0.5f, 0f), new Vector3(20f, 1f, 20f));
            var ragdoll = NewEmber(Vector3.zero);
            var weapon = ragdoll.HeldItems[0].GetComponent<BoxCollider>();
            // 꺼진 충돌체의 bounds는 비어 있어, 상자 모서리로 총의 앞끝을 잰다.
            var muzzle = float.NegativeInfinity;
            for (var i = 0; i < 8; i++)
            {
                var corner = weapon.center + Vector3.Scale(weapon.size * 0.5f,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                muzzle = Mathf.Max(muzzle, weapon.transform.TransformPoint(corner).z - Away.z);
            }

            var wall = Block(new Vector3(0f, 1f, muzzle - 0.15f + 0.2f), new Vector3(4f, 2f, 0.4f)).GetComponent<Collider>();
            var before = ragdoll.HeldItems[0].position;
            Down(Bind(ragdoll));

            Assert.That(Physics.GetIgnoreCollision(weapon, wall), Is.False);
            var item = ragdoll.HeldItems[0];
            Assert.That(item.transform.position, Is.EqualTo(item.position).Using(new Vector3EqualityComparer(1e-4f)));
            Assert.That(item.position.z, Is.LessThan(before.z)); // 몸(뒤) 쪽으로 옮겨졌다.
            Assert.That(item.position.y, Is.EqualTo(before.y).Within(1e-4f));
            Assert.That(Physics.ComputePenetration(weapon, item.position, item.rotation, wall, wall.transform.position, wall.transform.rotation,
                out _, out var depth) && depth > 0.02f, Is.False, "depth=" + depth);
        }

        // 상자 충돌체의 월드 모서리 8개.
        private static Vector3[] Corners(BoxCollider box)
        {
            var corners = new Vector3[8];
            for (var i = 0; i < 8; i++)
            {
                corners[i] = box.transform.TransformPoint(box.center + Vector3.Scale(box.size * 0.5f,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f)));
            }

            return corners;
        }

        [TestCase(0.3f)]
        [TestCase(0.06f)]
        public void HeldWeaponThroughAWall_IsPulledBackToMySide_NotPushedBeyond(float thickness)
        {
            // #269: 벽에 붙어 선 채 총이 벽을 거의 끝까지 뚫고 있으면(총의 뒤끝만 벽 앞에 남음) 몸 쪽으로 1m 옮겨도 빠지지 않아
            // 그 자리에 남았고, 충돌이 켜지면 물리가 총을 벽 반대편으로 밀어냈다. 총의 긴 축을 따라 뒤로 당겨 벽의 내 쪽에 놓는다.
            Block(new Vector3(0f, -0.5f, 0f), new Vector3(20f, 1f, 20f));
            var ragdoll = NewEmber(Vector3.zero);
            var weapon = ragdoll.HeldItems[0].GetComponent<BoxCollider>();
            var front = Corners(weapon).Min(c => c.z) - Away.z + 0.03f;
            var wall = Block(new Vector3(0f, 1.5f, front + thickness * 0.5f), new Vector3(4f, 3f, thickness)).GetComponent<Collider>();
            Down(Bind(ragdoll));

            var item = ragdoll.HeldItems[0];
            Assert.That(Physics.GetIgnoreCollision(weapon, wall), Is.False, "벽을 무시하지 않는다(벽 너머로 떨어지지 않게)");
            Assert.That(item.transform.position, Is.EqualTo(item.position).Using(new Vector3EqualityComparer(1e-4f)));
            var maxZ = Corners(weapon).Max(c => c.z) - Away.z;
            Assert.That(maxZ, Is.LessThanOrEqualTo(front + 0.03f), "총 전체가 벽 앞면의 내 쪽에 있다");
            Assert.That(Physics.ComputePenetration(weapon, item.position, item.rotation, wall, wall.transform.position, wall.transform.rotation,
                out _, out var depth) && depth > 0.02f, Is.False, "depth=" + depth);
        }

        [Test]
        public void HeldWeaponWithNoWayOut_IsDroppedAtTheHip_IgnoringOnlyTheWallsItIsIn()
        {
            // #269: 사방이 막혀 빼지 못하면 골반 자리(수평)에 두고, 거기서도 박힌 지형과는 부딪치지 않게 한다(벽 반대편으로 밀려 나가지 않게).
            Block(new Vector3(0f, -0.5f, 0f), new Vector3(20f, 1f, 20f));
            var ragdoll = NewEmber(Vector3.zero);
            var unit = Bind(ragdoll);
            var weapon = ragdoll.HeldItems[0].GetComponent<Collider>();
            var hip = ragdoll.Bodies[0].position;
            var start = ragdoll.HeldItems[0].position;
            // 옆으로 빠지는 거리(1.5m 넘게)가 위아래로 빠지는 거리보다 짧아야 옆쪽 지형(벽)으로 본다.
            var solid = Block(new Vector3(0f, 3f, 0f), new Vector3(3f, 8f, 3f)).GetComponent<Collider>();
            Down(unit);

            var item = ragdoll.HeldItems[0];
            Assert.That(item.position.x, Is.EqualTo(hip.x).Within(1e-4f));
            Assert.That(item.position.z, Is.EqualTo(hip.z).Within(1e-4f));
            Assert.That(item.position.y, Is.EqualTo(start.y).Within(1e-4f));
            Assert.That(Physics.GetIgnoreCollision(weapon, solid), Is.True);

            unit.Revive(unit.Position, 100);
            Assert.That(Physics.GetIgnoreCollision(weapon, solid), Is.False, "되살아나면 되돌린다");
        }

        [Test]
        public void DroppedWeapon_StandingStillOnItsBottom_IsTippedOntoItsSide_AFewTimesAtMost()
        {
            // #269: 놓인 총이 옆으로 눕지 않은 채(탄창 쪽으로 섬) 거의 멈추면, 오른쪽 축이 위로 가게 넘어가는 쪽으로 돌려 눕힌다.
            var ragdoll = NewEmber(Vector3.zero);
            Down(Bind(ragdoll));
            var item = ragdoll.HeldItems[0];

            void StandStill()
            {
                item.rotation = Quaternion.Euler(0f, 30f, 0f);
                item.linearVelocity = Vector3.zero;
                item.angularVelocity = Vector3.zero;
            }

            StandStill();
            ragdoll.Settle(0.1f);
            Assert.That(item.angularVelocity, Is.EqualTo(Vector3.zero), "0.15초는 기다린다");
            ragdoll.Settle(0.1f);
            var right = item.rotation * Vector3.right;
            Assert.That(item.angularVelocity.magnitude, Is.GreaterThan(5f));
            Assert.That(Vector3.Angle(item.angularVelocity, Vector3.Cross(right, Vector3.up)), Is.LessThan(0.1f));

            // 막혀 넘어가지 못해도(기댐) 세 번까지만 민다.
            var tips = 1;
            for (var i = 0; i < 20; i++)
            {
                StandStill();
                ragdoll.Settle(0.1f);
                if (item.angularVelocity != Vector3.zero)
                {
                    tips++;
                }
            }

            Assert.That(tips, Is.EqualTo(3));

            // 옆으로 누워 멈춘 총은 밀지 않는다.
            var other = NewEmber(new Vector3(5f, 0f, 0f));
            Down(Bind(other));
            var lying = other.HeldItems[0];
            for (var i = 0; i < 5; i++)
            {
                lying.rotation = Quaternion.Euler(0f, 30f, 90f);
                lying.linearVelocity = Vector3.zero;
                lying.angularVelocity = Vector3.zero;
                other.Settle(0.1f);
                Assert.That(lying.angularVelocity, Is.EqualTo(Vector3.zero));
            }
        }

        [Test]
        public void Fallen_StillMovingWeapon_DoesNotDelayFreezingPastMaxFallTime()
        {
            // 총이 계속 돌거나 움직여도(버티지 않는 몸) maxFallTime(5초)이 지나면 굳는다.
            var ragdoll = NewEmber(Vector3.zero);
            Down(Bind(ragdoll));
            var item = ragdoll.HeldItems[0];
            var steps = 0;
            while (!ragdoll.IsResting && steps < 100)
            {
                item.linearVelocity = Vector3.right * 3f;
                item.angularVelocity = Vector3.up * 20f;
                ragdoll.Settle(0.1f);
                steps++;
            }

            Assert.That(ragdoll.IsResting, Is.True);
            Assert.That(steps, Is.EqualTo(50).Within(1));
        }

        [Test]
        public void Downed_DropsTheHeldWeapon_AsItsOwnBody_AndRevivedPutsItBackInTheHand()
        {
            // #269: 쓰러지면 손을 놓는다. 총은 몸 모델 뿌리 아래의 따로 움직이는 강체가 되고 몸과는 부딪치지 않는다.
            var ragdoll = NewEmber(Vector3.zero);
            var unit = Bind(ragdoll);
            var held = HeldWeapon(ragdoll);
            var item = ragdoll.HeldItems[0];
            var weapon = item.GetComponent<Collider>();
            var parent = held.parent;
            var local = (held.localPosition, held.localRotation, held.localScale);
            var world = (held.position, held.rotation, held.lossyScale);
            var layers = held.GetComponentsInChildren<Renderer>(true).Select(r => r.gameObject.layer).ToArray();

            Down(unit);
            Assert.That(held.parent, Is.SameAs(ragdoll.Animator.transform));
            Assert.That(held.position, Is.EqualTo(world.position).Using(new Vector3EqualityComparer(1e-4f)));
            Assert.That(Quaternion.Angle(held.rotation, world.rotation), Is.LessThan(0.01f));
            Assert.That(held.lossyScale, Is.EqualTo(world.lossyScale).Using(new Vector3EqualityComparer(1e-4f)));
            Assert.That(item.position, Is.EqualTo(held.position).Using(new Vector3EqualityComparer(1e-4f)));
            Assert.That(item.isKinematic, Is.False);
            Assert.That(item.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode.ContinuousDynamic));
            Assert.That(item.interpolation, Is.EqualTo(RigidbodyInterpolation.Interpolate));
            Assert.That(weapon.enabled, Is.True);
            Assert.That(weapon.attachedRigidbody, Is.SameAs(item));
            Assert.That(CharacterRagdoll.IsRagdollPart(weapon), Is.True);
            // 몸(모든 뼈)과는 부딪치지 않는다.
            foreach (var part in ragdoll.Bodies.SelectMany(RagdollBuilder.CollidersOf))
            {
                Assert.That(Physics.GetIgnoreCollision(weapon, part), Is.True, part.name);
            }

            Assert.That(Physics.GetIgnoreCollision(weapon, ragdoll.GetComponent<CharacterController>()), Is.True);
            Assert.That(held.GetComponentsInChildren<Renderer>(true).Select(r => r.gameObject.layer).ToArray(), Is.EqualTo(layers));

            // 물리가 옮긴 것처럼 흐트러뜨린 뒤 되살리면 원래 소켓 자리에 원래 로컬 자세·크기로 돌아온다.
            held.position += new Vector3(0.7f, -0.9f, 0.3f);
            held.rotation *= Quaternion.Euler(80f, 20f, 10f);
            unit.Revive(unit.Position + new System.Numerics.Vector3(3f, 0f, 0f), 100);
            Assert.That(held.parent, Is.SameAs(parent));
            Assert.That(held.localPosition, Is.EqualTo(local.localPosition).Using(Vector3EqualityComparer.Instance));
            Assert.That(Quaternion.Angle(held.localRotation, local.localRotation), Is.LessThan(0.01f));
            Assert.That(held.localScale, Is.EqualTo(local.localScale).Using(Vector3EqualityComparer.Instance));
            Assert.That(item.isKinematic, Is.True);
            Assert.That(item.interpolation, Is.EqualTo(RigidbodyInterpolation.None));
            Assert.That(item.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode.Discrete));
            Assert.That(weapon.enabled, Is.False);

            // 다시 쓰러지고(같은 물리 프레임 안에 부활 자리로 옮겨진 직후) 총은 지금 손 자리에서 떨어지고, 다시 일어나도 같다.
            Down(unit);
            Assert.That(item.position, Is.EqualTo(held.position).Using(new Vector3EqualityComparer(1e-4f)));
            Assert.That(item.position.x - Away.x, Is.EqualTo(3f + (world.position.x - Away.x)).Within(0.01f));
            unit.Revive(unit.Position, 100);
            Assert.That(held.parent, Is.SameAs(parent));
            Assert.That(held.localPosition, Is.EqualTo(local.localPosition).Using(Vector3EqualityComparer.Instance));
        }

        [Test]
        public void DroppedWeapon_InheritsTheBodySpeed_AndHitTip()
        {
            var runner = NewEmber(Vector3.zero);
            var unit = Bind(runner);
            runner.Track(0.1f);
            runner.transform.position += new Vector3(0f, 0f, 0.5f); // 5 m/s 앞으로
            runner.Track(0.1f);
            Down(unit, Vector3.right);
            var item = runner.HeldItems[0];
            var feet = runner.transform.position.y;
            var expected = new Vector3(runner.HitTipRate * Mathf.Max(0f, item.position.y - feet), 0f, 5f);
            Assert.That(item.linearVelocity, Is.EqualTo(expected).Using(new Vector3EqualityComparer(1e-3f)));
            Assert.That(item.linearVelocity.x, Is.GreaterThan(1f));

            // 놓인 무기는 자기 긴 축(+Z) 둘레로 구르기 시작한다(옆으로 눕게). 윗면은 움직이는 쪽으로 넘어간다.
            var flat = new Vector3(item.linearVelocity.x, 0f, item.linearVelocity.z);
            Assert.That(item.angularVelocity.magnitude, Is.GreaterThan(1f));
            Assert.That(Vector3.Angle(item.angularVelocity, item.transform.forward), Is.LessThan(0.1f).Or.GreaterThan(179.9f));
            var top = Vector3.Cross(item.angularVelocity, item.transform.up);
            Assert.That(Vector3.Dot(top, flat), Is.GreaterThanOrEqualTo(0f));
            Assert.That(runner.Bodies.All(b => b.angularVelocity == Vector3.zero), Is.True);
        }

        [Test]
        public void MovedWhileBeingDowned_WeaponFallsFromWhereItWasSeen()
        {
            var ragdoll = NewEmber(Vector3.up * 6f);
            var root = ragdoll.transform;
            var definition = new UnitDefinition(100, false, autoRevive: false, autoReviveDelay: 0f,
                revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f);
            var unit = registry.Create(definition, Team.Player, root.position.ToNumerics());
            unit.Downed += _ => root.position += Vector3.down * 5.5f;
            ragdoll.GetComponent<UnitLink>().Bind(unit);
            var held = HeldWeapon(ragdoll);
            var seen = held.position;
            var local = held.localPosition;

            Down(unit);
            Assert.That(held.position, Is.EqualTo(seen).Using(new Vector3EqualityComparer(1e-3f)));
            Assert.That(ragdoll.HeldItems[0].position, Is.EqualTo(seen).Using(new Vector3EqualityComparer(1e-3f)));
            unit.Revive(unit.Position, 100);
            Assert.That(held.localPosition, Is.EqualTo(local).Using(Vector3EqualityComparer.Instance));
        }

        [Test]
        public void DroppedWeapon_FreezesWithTheBody_AndWakesWhenItsSupportGoesAway()
        {
            var support = Block(new Vector3(0f, -0.5f, 0f), new Vector3(4f, 1f, 4f));
            var ragdoll = NewEmber(Vector3.zero);
            Down(Bind(ragdoll));
            var item = ragdoll.HeldItems[0];

            // 몸이 멈춰도 총이 움직이면 굳히지 않는다.
            for (var i = 0; i < 12; i++)
            {
                foreach (var body in ragdoll.Bodies)
                {
                    body.linearVelocity = Vector3.zero;
                }

                item.linearVelocity = Vector3.forward;
                ragdoll.Settle(0.1f);
            }

            Assert.That(ragdoll.IsResting, Is.False);

            // 중심은 멈췄어도 아직 넘어지며 돌고 있으면(선 채로 기우는 처음) 굳히지 않는다.
            for (var i = 0; i < 12; i++)
            {
                foreach (var body in ragdoll.Bodies.Concat(ragdoll.HeldItems))
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }

                item.angularVelocity = Vector3.right * 2f;
                ragdoll.Settle(0.1f);
            }

            Assert.That(ragdoll.IsResting, Is.False);
            for (var i = 0; i < 12 && !ragdoll.IsResting; i++)
            {
                foreach (var body in ragdoll.Bodies.Concat(ragdoll.HeldItems))
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }

                ragdoll.Settle(0.1f);
            }

            Assert.That(ragdoll.IsResting, Is.True);
            Assert.That(item.isKinematic, Is.True);
            Assert.That(item.GetComponent<Collider>().enabled, Is.True);

            support.GetComponent<Collider>().enabled = false;
            ragdoll.WakeIfUnsupported();
            Assert.That(ragdoll.IsResting, Is.False);
            Assert.That(item.isKinematic, Is.False);
        }

        [Test]
        public void RemovedEnemy_KeepsTheWeaponDropped_UntilANewUnitIsBound_AndEachEmberDropsItsOwn()
        {
            var enemy = NewEmber(Vector3.zero);
            var other = NewEmber(new Vector3(10f, 0f, 0f));
            var otherHeld = HeldWeapon(other);
            var otherParent = otherHeld.parent;
            Bind(other);
            var held = HeldWeapon(enemy);
            var parent = held.parent;
            Down(Bind(enemy, Team.Enemy, removeOnDowned: true));
            Assert.That(held.parent, Is.SameAs(enemy.Animator.transform));
            Assert.That(otherHeld.parent, Is.SameAs(otherParent)); // 다른 엠버는 그대로 들고 있다.
            Assert.That(other.HeldItems[0].isKinematic, Is.True);

            Bind(enemy, Team.Enemy);
            Assert.That(held.parent, Is.SameAs(parent));
            Assert.That(enemy.HeldItems[0].isKinematic, Is.True);
        }

        [Test]
        public void NoGraphics_KeepsTheWeaponInTheHand()
        {
            CharacterRagdoll.HasGraphics = () => false;
            var ragdoll = NewEmber(Vector3.zero);
            var held = HeldWeapon(ragdoll);
            var parent = held.parent;
            Down(Bind(ragdoll));
            Assert.That(held.parent, Is.SameAs(parent));
            Assert.That(ragdoll.HeldItems[0].isKinematic, Is.True);
        }

        [Test]
        public void ManyCollidersNearby_StillFindsTheCharacter()
        {
            // 주변 검사 버퍼(64칸)보다 콜라이더가 많아도 캐릭터를 빠뜨리지 않는다(버퍼를 늘려 다시 모은다).
            var ragdoll = NewEmber(Vector3.zero);
            for (var i = 0; i < 100; i++)
            {
                Block(new Vector3(-1.5f + (i % 10) * 0.3f, 2.2f + (i / 10) * 0.05f, -1.5f + (i / 10) * 0.3f), Vector3.one * 0.05f);
            }

            var walker = new GameObject("Walker");
            created.Add(walker);
            walker.transform.position = Away + new Vector3(1.5f, 0f, 1.2f);
            var controller = walker.AddComponent<CharacterController>();
            Physics.SyncTransforms();
            Down(Bind(ragdoll));
            Assert.That(ragdoll.Colliders.All(part => Physics.GetIgnoreCollision(part, controller)), Is.True);
        }

        [Test]
        public void Builder_RunAgainOnTheSameRagdoll_KeepsTheSameComponents()
        {
            // 이미 같은 구성이면 컴포넌트를 지우고 새로 만들지 않고 다시 쓴다(다시 돌려도 프리팹 파일이 바뀌지 않게).
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var before = root.GetComponentsInChildren<Component>(true)
                    .Where(c => c is Rigidbody || c is Collider || c is Joint).Select(c => c.GetInstanceID()).OrderBy(id => id).ToList();
                RagdollBuilder.Build(root, RagdollBuilder.EmberMapping);
                var after = root.GetComponentsInChildren<Component>(true)
                    .Where(c => c is Rigidbody || c is Collider || c is Joint).Select(c => c.GetInstanceID()).OrderBy(id => id).ToList();
                Assert.That(after, Is.EqualTo(before));
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
