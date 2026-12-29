using System.Collections.Generic;
using Game.Net;

namespace Game.Connect
{
    /// <summary>고르기 화면의 캐릭터 이름과 한 줄 소개. 내용은 기획서의 플레이어 캐릭터 표를 따른다.</summary>
    internal static class HeroText
    {
        /// <summary>화면에 놓는 순서.</summary>
        internal static readonly IReadOnlyList<RoomHero> All = new[] { RoomHero.Ember, RoomHero.Twig, RoomHero.Bobbin };

        internal static string Name(RoomHero hero)
        {
            switch (hero)
            {
                case RoomHero.Ember: return "엠버";
                case RoomHero.Twig: return "트위그";
                case RoomHero.Bobbin: return "보빈";
                default: return string.Empty;
            }
        }

        internal static string Summary(RoomHero hero)
        {
            switch (hero)
            {
                case RoomHero.Ember: return "돌격소총\n전선을 지키는 중심";
                case RoomHero.Twig: return "저격총\n먼 곳의 위험 제거";
                case RoomHero.Bobbin: return "유탄 발사기\n몰린 적을 한꺼번에 처리";
                default: return string.Empty;
            }
        }
    }
}
