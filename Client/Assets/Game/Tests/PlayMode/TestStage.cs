using Game.Core;
using Game.MatchFlow;
using Game.Runtime;
using UnityEngine;

namespace Game.PlayMode.Tests
{
    /// <summary>
    /// 시험 장면을 코드로 짓는 도우미(#175). 기본 도형 상자(BoxCollider + 보이는 큐브)로 바닥, 턱, 계단, 낮은 천장, 벽을 만들고,
    /// 시험용 적(CharacterController + UnitMotorDriver + UnitLink)을 판에 넣는다.
    /// 만든 것은 모두 활성 씬의 루트라 PlayTestFixture가 테스트가 끝날 때 지운다.
    /// 좌표 약속: 바닥 윗면이 y=0, 엠버는 보통 원점에서 +Z를 보고 선다.
    /// </summary>
    public static class TestStage
    {
        /// <summary>
        /// 유닛을 놓을 때 바닥에서 띄우는 높이, m. 바닥에 딱 붙여 놓은 컨트롤러는 접촉 여유(skinWidth)만큼 뜨지 않고 머물다가
        /// 옆으로 움직일 때 올라서므로, 조금 위에서 떨어뜨려 처음부터 서 있는 높이에 서게 한다. 서 있으면 캡슐 바닥은 바닥 + skinWidth,
        /// 원점은 바닥이다(UnitMotorDriver가 캡슐을 skinWidth만큼 올려 둔다, #224). 드라이버가 붙은 유닛은 바닥에 놓아도 처음부터 서 있지만 그대로 둔다.
        /// </summary>
        public const float DropHeight = 0.1f;

        /// <summary>중심과 크기로 놓는 상자. 정적 콜라이더다.</summary>
        public static GameObject Box(string name, Vector3 center, Vector3 size)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.position = center;
            box.transform.localScale = size;
            return box;
        }

        /// <summary>아래 모서리(minX, 0, minZ)부터 위로 쌓는 상자. 바닥에 놓인 턱·벽·계단 한 칸을 만들 때 편하다.</summary>
        public static GameObject Block(string name, float minX, float maxX, float minZ, float maxZ, float height,
            float bottom = 0f)
        {
            return Box(name, new Vector3((minX + maxX) * 0.5f, bottom + height * 0.5f, (minZ + maxZ) * 0.5f),
                new Vector3(maxX - minX, height, maxZ - minZ));
        }

        /// <summary>윗면이 y=0인 넓은 바닥(size × size m).</summary>
        public static GameObject Floor(float size = 80f)
        {
            return Box("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(size, 1f, size));
        }

        /// <summary>
        /// +Z로 올라가는 계단. 첫 칸 앞면이 frontZ, 한 칸 높이 rise·깊이 run, count칸. 칸마다 바닥부터 쌓은 상자다(시험 씬과 같다).
        /// 마지막 칸 뒤에 같은 높이의 단(topLength m)을 붙인다. 돌려주는 값은 맨 윗면 높이.
        /// </summary>
        public static float Stairs(float frontZ, float rise, float run, int count, float width = 6f, float topLength = 0f)
        {
            for (var i = 0; i < count; i++)
            {
                Block("Stair" + (i + 1), -width * 0.5f, width * 0.5f, frontZ + i * run, frontZ + (i + 1) * run,
                    (i + 1) * rise);
            }

            var top = count * rise;
            if (topLength > 0f)
            {
                var start = frontZ + count * run;
                Block("StairsTop", -width * 0.5f, width * 0.5f, start, start + topLength, top);
            }

            return top;
        }

        /// <summary>
        /// 시험용 적. 사람 크기 캡슐(엠버와 같은 반지름 0.4, 높이 1.8)이고 runner의 지금 판에 적 유닛으로 들어가 이어진다.
        /// 스스로 움직이지 않는다(두뇌 없음). 이동은 UnitMotorDriver.SetIntent로 직접 넣는다.
        /// position은 발 위치(바닥 높이)이고 DropHeight 위에서 떨어뜨린다. 땅에 서기까지는 PlayTestFixture.Settle로 기다린다.
        /// </summary>
        public static UnitLink Enemy(MatchRunner runner, Vector3 position, int maxHealth = 1000, bool immuneToPush = false)
        {
            position += Vector3.up * DropHeight;
            var enemy = new GameObject("Enemy");
            enemy.transform.position = position;
            var controller = enemy.AddComponent<CharacterController>();
            controller.radius = 0.4f;
            controller.height = 1.8f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            controller.stepOffset = 0.3f;
            controller.skinWidth = 0.08f;
            controller.slopeLimit = 45f;
            enemy.AddComponent<UnitMotorDriver>();
            var link = enemy.AddComponent<UnitLink>();

            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(enemy.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.8f, 0.9f, 0.8f);

            var definition = new UnitDefinition(maxHealth, removeOnDowned: false, autoRevive: false,
                autoReviveDelay: 0f, revivePoint: RevivePointRule.DownedPosition, reviveHealthRatio: 1f, immuneToPush: immuneToPush);
            var unit = runner.Current.Registry.Create(definition, Team.Enemy,
                new System.Numerics.Vector3(position.x, position.y, position.z));
            link.Bind(unit);
            Physics.SyncTransforms();
            return link;
        }

        /// <summary>수평(XZ) 거리.</summary>
        public static float Flat(Vector3 v)
        {
            return new Vector2(v.x, v.z).magnitude;
        }
    }
}
