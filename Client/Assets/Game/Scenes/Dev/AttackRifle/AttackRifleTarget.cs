using Game.Core;
using UnityEngine;

namespace Game.Dev.AttackRifle
{
    /// <summary>시험 씬의 표적. 콜라이더가 달린 오브젝트와 규칙 계층의 Unit을 잇고, 쓰러지면 색을 바꾼다.</summary>
    public class AttackRifleTarget : MonoBehaviour
    {
        private static readonly Color AliveColor = new Color(0.85f, 0.25f, 0.2f);
        private static readonly Color DownedColor = new Color(0.3f, 0.3f, 0.3f);

        public Unit Unit { get; private set; }

        private Renderer cachedRenderer;

        public void Bind(Unit unit)
        {
            Unit = unit;
            cachedRenderer = GetComponent<Renderer>();
            unit.Downed += _ => SetColor(DownedColor);
            unit.Revived += _ => SetColor(AliveColor);
            SetColor(AliveColor);
        }

        private void SetColor(Color color)
        {
            if (cachedRenderer != null)
            {
                cachedRenderer.material.color = color;
            }
        }
    }
}
