using System;
using System.Collections.Generic;
using Game.Runtime.Feedback;
using UnityEditor;
using UnityEngine;

namespace Game.Characters.Editor
{
    /// <summary>래그돌 뼈 하나의 충돌체 모양.</summary>
    internal enum RagdollShape
    {
        /// <summary>뼈에서 tip 뼈까지(그 너머로 tipExtension만큼 더) 반지름 radius의 캡슐.</summary>
        Capsule,

        /// <summary>
        /// 살 메시에서 이 뼈가 맡는 정점(주 가중치 뼈가 이 뼈이거나, 래그돌이 아닌 그 자손 뼈인 정점)을 뼈의 로컬 축으로 감싼 상자를
        /// 가운데를 기준으로 fit배 한 것. 몸통·머리처럼 모양이 뭉툭하거나 뿔처럼 뼈가 없는 부분이 붙은 뼈에 쓴다.
        /// </summary>
        MeshBox,

        /// <summary>
        /// 정해 둔 상자(BoxCenter, BoxSize, 뼈의 로컬 단위). 살 메시로 재면 안 되는 뼈에 쓴다.
        /// 골반은 꼬리 정점까지 감싸면 꼬리가 바닥에 부딪치므로, 사람이 엉덩이까지만 덮게 정한 값을 그대로 쓴다.
        /// </summary>
        Box,
    }

    /// <summary>
    /// 래그돌 뼈 하나의 매핑. 길이·반지름은 월드 m(모델 크기를 반영한 크기)이고, 빌더가 뼈의 로컬 단위로 바꾼다.
    /// 관절(CharacterJoint): bendForward이면 캐릭터 앞쪽, 아니면 뒤쪽으로 굽는 방향을 +로 친 꺾임 범위(bendMin..bendMax, 도)를
    /// 꼬임(twist) 축(뼈 방향 × 굽는 방향)에 걸고, 옆으로 벌어짐(swing1, 굽는 방향 축)과 뼈 축 비틀림(swing2)은 ± 대칭 한계다.
    /// 뿌리(parent가 null)는 관절이 없다.
    /// </summary>
    internal sealed class RagdollBoneSpec
    {
        public string Bone;
        public string Parent;
        public RagdollShape Shape;
        public string Tip;
        public float TipExtension;
        public float Radius;
        public float Fit = 1f;

        /// <summary>Box 모양의 가운데와 크기(뼈의 로컬 단위). 프리팹에 저장된 값과 같은 float로 적는다(다시 돌려도 파일이 바뀌지 않게).</summary>
        public Vector3 BoxCenter;
        public Vector3 BoxSize;
        public float Mass;
        public bool BendForward = true;
        public float BendMin;
        public float BendMax;
        public float Swing1;
        public float Swing2;

        /// <summary>관절의 뼈 방향을 잴 끝 뼈. 비우면 Tip, 그것도 비우면 캐릭터 위쪽.</summary>
        public string AxisTip;

        /// <summary>
        /// 이 뼈 아래 손에 든 물건을 놓는 소켓(이름). 그 아래 놓인 무기마다 자기 강체를 붙이고, 무기의 충돌체(없으면 메시 경계 상자)를 쓴다.
        /// 쓰러지면 손을 놓아 따로 떨어진다(CharacterRagdoll.HeldItems).
        /// </summary>
        public string Attachment;
    }

    /// <summary>
    /// 뼈 이름 매핑(RagdollBoneSpec 목록)에서 래그돌(뼈별 강체, 충돌체, CharacterJoint)을 만든다(#264). 손으로 붙이지 않고 이것으로 만든다.
    /// 메뉴 Game/Characters/Build Ember Ragdoll이 엠버 플레이어 프리팹에 엠버 매핑(EmberMapping)을 돌린다.
    /// 다른 캐릭터 모델에 넓힐 때는 그 모델의 뼈 이름과 크기로 매핑을 하나 더 만들고 Build(프리팹 경로, 매핑)를 부르는 메뉴를 더한다.
    /// 여러 번 돌려도 된다: 매핑에 든 뼈의 기존 강체·충돌체·관절을 지우고 다시 만든다(매핑에서 빠진 뼈의 것은 건드리지 않는다).
    /// 만드는 것: 뼈마다 Rigidbody(kinematic, 보간 없음, Discrete. 무너질 때 CharacterRagdoll이 바꾼다), 충돌체(꺼짐), 부모 래그돌 뼈에 잇는 CharacterJoint(투영 켬),
    /// 뼈의 레이어 Ignore Raycast(사격·돌진·접지 판정에서 빠진다), 루트의 CharacterRagdoll(애니메이터, 강체 목록,
    /// 기본 자세에서 이미 겹쳐 있어 서로 무시할 충돌체 쌍).
    /// 크기·뼈 방향·굽는 축은 프리팹에 놓인 모델의 기본 자세에서 잰다. 관절의 0도도 그 자세다(실행 중 관절이 만들어지는 프리팹 생성 순간의 자세).
    /// </summary>
    internal static class RagdollBuilder
    {
        internal const string EmberPrefabPath = "Assets/Game/Prefabs/EmberPlayer.prefab";
        internal const int IgnoreRaycastLayer = 2;

        // 떨림을 줄이는 강체·관절 수치. 질량은 매핑에 있다.
        internal const int SolverIterations = 16;
        internal const int SolverVelocityIterations = 4;
        internal const float LinearDamping = 0.1f;
        internal const float AngularDamping = 1f;
        internal const float MaxDepenetrationVelocity = 2f;
        internal const float SleepThreshold = 0.02f;

        /// <summary>손에 든 물건(소총)의 질량, kg.</summary>
        internal const float HeldItemMass = 3.5f;

        /// <summary>손에 든 물건(무기)의 회전 감쇠. 뼈(AngularDamping)보다 작게 두어 놓인 뒤 굴러 눕게 한다.</summary>
        internal const float HeldItemAngularDamping = 0.05f;

        /// <summary>
        /// 엠버 뼈대(CC_Base_*, 뼈 97개)의 래그돌 매핑. 11개 뼈: 골반(뿌리), 가슴, 머리(뿔 포함), 양 위팔·아래팔(손 포함), 양 허벅지·정강이(발 포함).
        /// 허리·목·손·발·손가락·발가락·꼬임 뼈와 꼬리·주머니는 부모 뼈를 따라간다. 골반은 정해 둔 상자(꼬리는 빼고 엉덩이까지),
        /// 가슴·머리·정강이(발굽 포함)는 그 뼈가 맡는 살 메시를 감싸는 상자,
        /// 팔·허벅지는 캡슐이고 반지름은 살 메시 두께(뼈 축에서 정점까지 거리의 중앙값 근처)에 맞췄다. 아래팔 캡슐은 손 너머까지 늘였다(주먹이 바닥을 뚫지 않게).
        /// 오른손 소켓(WeaponSocket) 아래의 소총(Ember_Rifle, 무기 프리팹에 자기 충돌 상자가 있다)에는 자기 강체를 붙인다(쓰러지면 손을 놓아 따로 떨어진다). 뼈 질량 합 58kg.
        /// </summary>
        internal static readonly RagdollBoneSpec[] EmberMapping =
        {
            // 골반 상자는 사람이 정한 값이다(꼬리는 충돌하지 않게 엉덩이까지만 덮는다). 살 메시로 다시 재지 않는다.
            new RagdollBoneSpec
            {
                Bone = "CC_Base_Hip", Shape = RagdollShape.Box, Mass = 12f,
                BoxCenter = new Vector3(-0.004689193f, 0.012629336f, 0.11908185f),
                BoxSize = new Vector3(0.4717102f, 0.36355984f, 0.36795485f),
            },
            new RagdollBoneSpec
            {
                Bone = "CC_Base_Spine02", Parent = "CC_Base_Hip", Shape = RagdollShape.MeshBox, Fit = 0.85f, Mass = 12f,
                AxisTip = "CC_Base_NeckTwist01", BendMin = -20f, BendMax = 40f, Swing1 = 20f, Swing2 = 20f,
            },
            new RagdollBoneSpec
            {
                Bone = "CC_Base_Head", Parent = "CC_Base_Spine02", Shape = RagdollShape.MeshBox, Fit = 0.85f, Mass = 5f,
                BendMin = -35f, BendMax = 45f, Swing1 = 25f, Swing2 = 40f,
            },
            Arm("L"),
            Arm("R"),
            Forearm("L", null),
            Forearm("R", "WeaponSocket"),
            Thigh("L"),
            Thigh("R"),
            Calf("L"),
            Calf("R"),
        };

        private static RagdollBoneSpec Arm(string side) => new RagdollBoneSpec
        {
            Bone = "CC_Base_" + side + "_Upperarm", Parent = "CC_Base_Spine02", Shape = RagdollShape.Capsule,
            Tip = "CC_Base_" + side + "_Forearm", Radius = 0.11f, Mass = 2.5f,
            BendMin = -45f, BendMax = 90f, Swing1 = 50f, Swing2 = 30f,
        };

        private static RagdollBoneSpec Forearm(string side, string attachment) => new RagdollBoneSpec
        {
            Bone = "CC_Base_" + side + "_Forearm", Parent = "CC_Base_" + side + "_Upperarm", Shape = RagdollShape.Capsule,
            Tip = "CC_Base_" + side + "_Hand", TipExtension = 0.25f, Radius = 0.1f, Mass = 2f, Attachment = attachment,
            BendMin = -3f, BendMax = 130f, Swing1 = 5f, Swing2 = 30f,
        };

        private static RagdollBoneSpec Thigh(string side) => new RagdollBoneSpec
        {
            Bone = "CC_Base_" + side + "_Thigh", Parent = "CC_Base_Hip", Shape = RagdollShape.Capsule,
            Tip = "CC_Base_" + side + "_Calf", Radius = 0.13f, Mass = 6f,
            BendMin = -20f, BendMax = 100f, Swing1 = 25f, Swing2 = 15f,
        };

        private static RagdollBoneSpec Calf(string side) => new RagdollBoneSpec
        {
            Bone = "CC_Base_" + side + "_Calf", Parent = "CC_Base_" + side + "_Thigh", Shape = RagdollShape.MeshBox,
            Tip = "CC_Base_" + side + "_Foot", Mass = 4f,
            BendForward = false, BendMin = -3f, BendMax = 130f, Swing1 = 3f, Swing2 = 5f,
        };

        [MenuItem("Game/Characters/Build Ember Ragdoll")]
        private static void BuildEmber()
        {
            Build(EmberPrefabPath, EmberMapping);
        }

        /// <summary>프리팹을 열어 몸 애니메이터 아래에 매핑대로 래그돌을 만들고 저장한다.</summary>
        internal static void Build(string prefabPath, IReadOnlyList<RagdollBoneSpec> mapping)
        {
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                var ragdoll = Build(root, mapping);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Debug.Log("RagdollBuilder: " + prefabPath + "에 래그돌 뼈 " + ragdoll.Bodies.Count + "개를 만들었다(기본 자세에서 겹쳐 서로 무시하는 충돌체 쌍 " +
                          ragdoll.IgnoredPairCount + "개).");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// root(캐릭터 루트, UnitLink가 있다) 아래에 매핑대로 래그돌을 만든다. 몸 애니메이터는 CharacterAnimationDriver의 것,
        /// 없으면 root 아래 첫 애니메이터다. 매핑의 뼈가 없으면 예외. 캐릭터의 앞·위는 root의 방향이다.
        /// </summary>
        internal static CharacterRagdoll Build(GameObject root, IReadOnlyList<RagdollBoneSpec> mapping)
        {
            var driver = root.GetComponent<CharacterAnimationDriver>();
            var animator = driver != null && driver.Animator != null ? driver.Animator : root.GetComponentInChildren<Animator>(true);
            if (animator == null)
            {
                throw new InvalidOperationException("RagdollBuilder: " + root.name + " 아래에 몸 애니메이터가 없다.");
            }

            var bones = new Dictionary<string, Transform>();
            foreach (var t in animator.GetComponentsInChildren<Transform>(true))
            {
                bones.TryAdd(t.name, t);
            }

            Transform Find(string name)
            {
                if (!bones.TryGetValue(name, out var bone))
                {
                    throw new InvalidOperationException("RagdollBuilder: 뼈 '" + name + "'이(가) " + animator.name + " 아래에 없다.");
                }

                return bone;
            }

            var mapped = new HashSet<Transform>();
            foreach (var spec in mapping)
            {
                mapped.Add(Find(spec.Bone));
            }

            var skin = SkinPoints(animator, mapped);
            var forward = root.transform.forward;
            var up = root.transform.up;
            var created = new Dictionary<string, Rigidbody>();
            var bodies = new List<Rigidbody>();
            var joined = new HashSet<(Rigidbody, Rigidbody)>();
            var items = new List<Rigidbody>();
            foreach (var spec in mapping)
            {
                var bone = Find(spec.Bone);
                if (spec.Parent == null)
                {
                    Single<CharacterJoint, Joint>(bone.gameObject, false);
                }

                bone.gameObject.layer = IgnoreRaycastLayer;
                var body = Single<Rigidbody, Rigidbody>(bone.gameObject, true);
                SetUpBody(body, spec.Mass);
                AddCollider(bone, spec, Find, skin);
                if (spec.Attachment != null)
                {
                    items.AddRange(AddHeldItems(bone, Find(spec.Attachment)));
                }

                created[spec.Bone] = body;
                bodies.Add(body);

                if (spec.Parent == null)
                {
                    continue;
                }

                if (!created.TryGetValue(spec.Parent, out var parentBody))
                {
                    throw new InvalidOperationException("RagdollBuilder: '" + spec.Bone + "'의 부모 '" + spec.Parent + "'가 매핑에서 앞에 없다.");
                }

                AddJoint(bone, parentBody, spec, Find, forward, up);
                joined.Add((body, parentBody));
                joined.Add((parentBody, body));
            }

            var ragdoll = root.GetComponent<CharacterRagdoll>();
            if (ragdoll == null)
            {
                ragdoll = root.AddComponent<CharacterRagdoll>();
            }

            var serialized = new SerializedObject(ragdoll);
            serialized.FindProperty("animator").objectReferenceValue = animator;
            SetList(serialized.FindProperty("bodies"), bodies);
            SetList(serialized.FindProperty("heldItems"), items);
            SetList(serialized.FindProperty("ignoredPairs"), RestOverlaps(bodies, joined));
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return ragdoll;
        }

        // 평소(kinematic, 보간 없음, Discrete)와 떨림을 줄이는 수치. 무너질 때 CharacterRagdoll이 kinematic·충돌 방식·보간을 바꾼다.
        private static void SetUpBody(Rigidbody body, float mass)
        {
            body.mass = mass;
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.None;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.linearDamping = LinearDamping;
            body.angularDamping = AngularDamping;
            body.solverIterations = SolverIterations;
            body.solverVelocityIterations = SolverVelocityIterations;
            body.maxDepenetrationVelocity = MaxDepenetrationVelocity;
            body.sleepThreshold = SleepThreshold;
        }

        private static void SetList<T>(SerializedProperty list, IReadOnlyList<T> values) where T : UnityEngine.Object
        {
            list.arraySize = values.Count;
            for (var i = 0; i < values.Count; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
        }

        // 기본 자세에서 이미 겹친 두 충돌체(관절로 이어지지 않은 두 뼈의 것)를 쌍으로 모은다. 손에 든 물건은 자기 강체라 들지 않는다
        // (CharacterRagdoll이 몸 전체와 충돌을 끈다).
        // 겹친 채 켜면 서로 밀어내며 튀므로 실행 중에 이 쌍은 충돌을 끈다. 관절로 이은 두 뼈는 CharacterJoint가 이미 끈다.
        private static List<Collider> RestOverlaps(List<Rigidbody> bodies, HashSet<(Rigidbody, Rigidbody)> joined)
        {
            var all = new List<Collider>();
            foreach (var body in bodies)
            {
                all.AddRange(CollidersOf(body));
            }

            var pairs = new List<Collider>();
            foreach (var part in all)
            {
                part.enabled = true;
            }

            try
            {
                for (var i = 0; i < all.Count; i++)
                {
                    for (var j = i + 1; j < all.Count; j++)
                    {
                        var a = all[i];
                        var b = all[j];
                        var bodyA = a.GetComponentInParent<Rigidbody>(true);
                        var bodyB = b.GetComponentInParent<Rigidbody>(true);
                        // 한 강체의 충돌체끼리는 원래 부딪치지 않는다.
                        if (bodyA == bodyB || joined.Contains((bodyA, bodyB)))
                        {
                            continue;
                        }

                        if (Physics.ComputePenetration(a, a.transform.position, a.transform.rotation,
                                b, b.transform.position, b.transform.rotation, out _, out _))
                        {
                            pairs.Add(a);
                            pairs.Add(b);
                        }
                    }
                }
            }
            finally
            {
                foreach (var part in all)
                {
                    part.enabled = false;
                }
            }

            return pairs;
        }

        // 살 메시 정점을 맡는 래그돌 뼈별로 모은다(월드 좌표, 프리팹의 기본 자세). 주 가중치 뼈에서 부모 쪽으로 올라가 처음 만나는 래그돌 뼈가 맡는다.
        private static Dictionary<Transform, List<Vector3>> SkinPoints(Animator animator, HashSet<Transform> mapped)
        {
            var result = new Dictionary<Transform, List<Vector3>>();
            foreach (var renderer in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = renderer.sharedMesh;
                if (mesh == null)
                {
                    continue;
                }

                var baked = new Mesh();
                try
                {
                    renderer.BakeMesh(baked, true);
                    var vertices = baked.vertices;
                    var weights = mesh.boneWeights;
                    var bones = renderer.bones;
                    var toWorld = renderer.transform.localToWorldMatrix;
                    for (var i = 0; i < vertices.Length && i < weights.Length; i++)
                    {
                        var owner = bones[weights[i].boneIndex0];
                        while (owner != null && !mapped.Contains(owner))
                        {
                            owner = owner.parent;
                        }

                        if (owner == null)
                        {
                            continue;
                        }

                        if (!result.TryGetValue(owner, out var list))
                        {
                            result[owner] = list = new List<Vector3>();
                        }

                        list.Add(toWorld.MultiplyPoint3x4(vertices[i]));
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(baked);
                }
            }

            return result;
        }

        // gameObject의 TBase 컴포넌트를 T 하나만 남긴다(want가 false면 하나도 남기지 않는다). 이미 있는 T는 지우지 않고 다시 써서
        // 같은 구성으로 다시 돌려도 프리팹 파일(fileID)이 바뀌지 않게 한다. 없으면 붙인다.
        private static T Single<T, TBase>(GameObject gameObject, bool want) where T : TBase where TBase : Component
        {
            T kept = null;
            foreach (var component in gameObject.GetComponents<TBase>())
            {
                if (want && kept == null && component.GetType() == typeof(T))
                {
                    kept = (T)component;
                    continue;
                }

                UnityEngine.Object.DestroyImmediate(component, true);
            }

            return kept != null || !want ? kept : gameObject.AddComponent<T>();
        }

        private static void AddCollider(Transform bone, RagdollBoneSpec spec, Func<string, Transform> find,
            Dictionary<Transform, List<Vector3>> skin)
        {
            // 모델은 고른 크기(uniform scale)라고 본다. 월드 길이를 로컬로 바꾸는 배율.
            var toLocal = 1f / bone.lossyScale.x;
            Collider collider;
            if (spec.Shape == RagdollShape.Capsule)
            {
                var tipLocal = bone.InverseTransformPoint(find(spec.Tip).position);
                var direction = tipLocal.normalized;
                var end = tipLocal + direction * (spec.TipExtension * toLocal);
                var capsule = Single<CapsuleCollider, Collider>(bone.gameObject, true);
                capsule.direction = DominantAxis(direction);
                capsule.radius = spec.Radius * toLocal;
                capsule.center = end * 0.5f;
                capsule.height = end.magnitude + capsule.radius * 2f;
                collider = capsule;
            }
            else if (spec.Shape == RagdollShape.Box)
            {
                var box = Single<BoxCollider, Collider>(bone.gameObject, true);
                box.center = spec.BoxCenter;
                box.size = spec.BoxSize;
                collider = box;
            }
            else
            {
                if (!skin.TryGetValue(bone, out var points) || points.Count == 0)
                {
                    throw new InvalidOperationException("RagdollBuilder: '" + spec.Bone + "'이(가) 맡는 살 메시 정점이 없어 상자를 만들 수 없다.");
                }

                var bounds = new Bounds(bone.InverseTransformPoint(points[0]), Vector3.zero);
                foreach (var point in points)
                {
                    bounds.Encapsulate(bone.InverseTransformPoint(point));
                }

                var box = Single<BoxCollider, Collider>(bone.gameObject, true);
                box.center = bounds.center;
                box.size = bounds.size * spec.Fit;
                collider = box;
            }

            collider.enabled = false;
        }

        // 손에 든 물건의 소켓(attachment, 뼈 아래) 아래에 놓인 무기마다(렌더러가 있는 소켓의 직접 자식) 자기 강체를 붙인다.
        // 무기의 충돌 범위는 무기가 정한다: 무기(또는 그 자식)에 충돌체가 이미 있으면 그대로 쓰고(평소 꺼 둔다),
        // 없으면 무기의 메시 경계를 무기의 로컬 축으로 감싼 상자를 무기 뿌리에 만든다(FitHeldItemBox).
        // 충돌체가 붙은 오브젝트는 판정에서 빠지게 Ignore Raycast 레이어로 둔다(렌더러가 있는 오브젝트에 충돌체를 두지 않는다.
        // 렌더러의 레이어는 PlayerLocality가 바꾼다). 소켓은 손의 자리일 뿐이라 강체·충돌체를 두지 않는다(예전에 만든 것은 지운다).
        private static List<Rigidbody> AddHeldItems(Transform bone, Transform attachment)
        {
            if (attachment == bone || attachment.parent.GetComponentInParent<Rigidbody>(true) != bone.GetComponent<Rigidbody>())
            {
                throw new InvalidOperationException("RagdollBuilder: '" + attachment.name + "'이(가) '" + bone.name + "' 아래에 있지 않다.");
            }

            Single<Rigidbody, Rigidbody>(attachment.gameObject, false);
            Single<BoxCollider, Collider>(attachment.gameObject, false);
            var items = new List<Rigidbody>();
            foreach (Transform weapon in attachment)
            {
                if (weapon.GetComponentInChildren<Renderer>(true) == null)
                {
                    continue;
                }

                var colliders = weapon.GetComponentsInChildren<Collider>(true);
                if (colliders.Length == 0)
                {
                    var box = weapon.gameObject.AddComponent<BoxCollider>();
                    FitHeldItemBox(weapon, box);
                    colliders = new Collider[] { box };
                }

                foreach (var collider in colliders)
                {
                    collider.enabled = false;
                    collider.gameObject.layer = IgnoreRaycastLayer;
                }

                Single<CharacterJoint, Joint>(weapon.gameObject, false);
                var body = Single<Rigidbody, Rigidbody>(weapon.gameObject, true);
                SetUpBody(body, HeldItemMass);
                // 손에서 놓인 무기는 뼈와 달리 관절이 없어, 굴러 넘어지게 회전 감쇠를 작게 둔다.
                body.angularDamping = HeldItemAngularDamping;
                items.Add(body);
            }

            if (items.Count == 0)
            {
                throw new InvalidOperationException("RagdollBuilder: '" + attachment.name + "' 아래에 렌더러가 있는 무기가 없다.");
            }

            return items;
        }

        /// <summary>
        /// 무기의 메시 경계(모든 MeshFilter의 메시 경계 모서리)를 무기 weapon의 로컬 축으로 감싼 상자로 box를 맞춘다.
        /// 무기 모델의 축이 무기 뿌리의 축과 맞으면 상자가 메시를 따라간다. 무기에 충돌체가 없을 때 빌더가 쓰고,
        /// 새 무기 프리팹에 충돌체를 만들 때도 쓴다.
        /// </summary>
        internal static void FitHeldItemBox(Transform weapon, BoxCollider box)
        {
            var found = false;
            var bounds = new Bounds();
            foreach (var filter in weapon.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null)
                {
                    continue;
                }

                var local = mesh.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = local.center + Vector3.Scale(local.extents,
                        new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    var point = weapon.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (!found)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        found = true;
                    }
                    else
                    {
                        bounds.Encapsulate(point);
                    }
                }
            }

            if (!found)
            {
                throw new InvalidOperationException("RagdollBuilder: '" + weapon.name + "' 아래에 메시가 없다.");
            }

            box.center = bounds.center;
            box.size = bounds.size;
        }

        /// <summary>강체 body의 충돌체(그 뼈의 것과, 강체가 없는 자식에 붙인 물건의 것).</summary>
        internal static List<Collider> CollidersOf(Rigidbody body)
        {
            var result = new List<Collider>();
            foreach (var collider in body.GetComponentsInChildren<Collider>(true))
            {
                if (collider.GetComponentInParent<Rigidbody>(true) == body)
                {
                    result.Add(collider);
                }
            }

            return result;
        }

        private static void AddJoint(Transform bone, Rigidbody parentBody, RagdollBoneSpec spec, Func<string, Transform> find,
            Vector3 forward, Vector3 up)
        {
            var axisTip = spec.AxisTip ?? spec.Tip;
            var boneDirection = axisTip != null ? (find(axisTip).position - bone.position).normalized : up;
            var bend = spec.BendForward ? forward : -forward;
            // 굽는 방향을 뼈 방향에 수직으로 맞춘다. 꺾임 축 H = 뼈 방향 × 굽는 방향: H 둘레로 +로 돌리면 뼈가 굽는 방향으로 간다.
            bend = Vector3.ProjectOnPlane(bend, boneDirection).normalized;
            var hinge = Vector3.Cross(boneDirection, bend).normalized;

            var joint = Single<CharacterJoint, Joint>(bone.gameObject, true);
            joint.connectedBody = parentBody;
            joint.autoConfigureConnectedAnchor = false;
            joint.anchor = Vector3.zero;
            joint.connectedAnchor = parentBody.transform.InverseTransformPoint(bone.position);
            // CharacterJoint의 꼬임 각은 Unity 회전(Quaternion.AngleAxis)과 부호가 반대라 축을 뒤집어 넣는다.
            // 그러면 꼬임 한계의 low..high가 H 둘레의 Unity 회전 bendMin..bendMax와 같다.
            joint.axis = bone.InverseTransformDirection(-hinge).normalized;
            joint.swingAxis = bone.InverseTransformDirection(bend).normalized;
            joint.lowTwistLimit = Limit(spec.BendMin);
            joint.highTwistLimit = Limit(spec.BendMax);
            joint.swing1Limit = Limit(spec.Swing1);
            joint.swing2Limit = Limit(spec.Swing2);
            joint.enableProjection = true;
            joint.projectionDistance = 0.02f;
            joint.projectionAngle = 10f;
            joint.enablePreprocessing = false;
        }

        private static SoftJointLimit Limit(float degrees)
        {
            return new SoftJointLimit { limit = degrees, bounciness = 0f, contactDistance = 0f };
        }

        private static int DominantAxis(Vector3 direction)
        {
            var abs = new Vector3(Mathf.Abs(direction.x), Mathf.Abs(direction.y), Mathf.Abs(direction.z));
            return abs.x >= abs.y && abs.x >= abs.z ? 0 : abs.y >= abs.z ? 1 : 2;
        }
    }
}
