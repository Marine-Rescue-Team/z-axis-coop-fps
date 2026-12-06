using Game.Core;
using UnityEngine;

namespace Game.Dev.EmberSkills
{
    /// <summary>시험 씬의 표적이나 아군. 콜라이더가 달린 오브젝트와 규칙 계층의 Unit을 잇고, 쓰러지면 색을 바꾼다.</summary>
    public class EmberSkillsTarget : MonoBehaviour
    {
        private static readonly Color DownedColor = new Color(0.3f, 0.3f, 0.3f);

        public Unit Unit { get; private set; }

        private Renderer cachedRenderer;
        private Color aliveColor;

        public void Bind(Unit unit, Color color)
        {
            Unit = unit;
            aliveColor = color;
            cachedRenderer = GetComponent<Renderer>();
            unit.Downed += _ => SetColor(DownedColor);
            unit.Revived += _ => SetColor(aliveColor);
            SetColor(aliveColor);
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
