using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Game.Maps
{
    /// <summary>
    /// 빌더가 맵 프리팹 안에 스스로 짓는 오브젝트 이름. 빌더는 이 이름으로 오브젝트를 만들고,
    /// 검증기는 배치 파일의 이름(층·계단·난간·물체)이 이 이름들과 겹치지 않는지 본다.
    /// 다시 빌드할 때 프리팹 안의 오브젝트는 이름으로 짝지어지므로 프리팹 전체에서 이름이 고유해야 한다.
    /// </summary>
    public static class MapObjectNames
    {
        // 맵 루트 아래 묶음.
        public const string Rails = "Rails";
        public const string Floors = "Floors";
        public const string Stairs = "Stairs";
        public const string Walls = "Walls";
        public const string Railings = "Railings";
        public const string Crates = "Crates";
        public const string GiftBoxes = "GiftBoxes";
        public const string IcePillars = "IcePillars";
        public const string Conveyors = "Conveyors";
        public const string Icicles = "Icicles";
        public const string Tree = "Tree";
        public const string Gate = "Gate";
        public const string Entrances = "Entrances";

        // 하나뿐인 오브젝트.
        public const string RevivePoint = "RevivePoint";
        public const string Ground = "1F Ground";
        public const string GateBase = "Base";
        public const string TreeTrunk = "Tree Trunk";
        public const string TreeModel = "Tree Model";
        public const string WallWest = "Wall West";
        public const string WallNorth = "Wall North";
        public const string WallSouth = "Wall South";
        public const string WallEastEnd = "Wall East End";
        public const string WallEastBack = "Wall East Back";

        private static readonly string[] Fixed =
        {
            Rails, Floors, Stairs, Walls, Railings, Crates, GiftBoxes, IcePillars, Conveyors, Icicles, Tree, Gate,
            Entrances, RevivePoint, Ground, GateBase, TreeTrunk, TreeModel, WallWest, WallNorth, WallSouth, WallEastEnd,
            WallEastBack,
        };

        // 번호가 붙는 이름(입구, 오른쪽 벽 조각, 갠트리 보, 매단 발판, 고드름 표시).
        private static readonly Regex Numbered = new Regex(
            @"^(Entrance \d+( Marker| Alcove Floor)?|Wall East \d+|Gantry Beam \d+|Crane Platform \d+|Icicle Mark \d+( Spikes| Ground| Warning)?)$");

        public static string Entrance(int number) => $"Entrance {number}";
        public static string EntranceMarker(int number) => $"Entrance {number} Marker";
        public static string EntranceAlcoveFloor(int number) => $"Entrance {number} Alcove Floor";
        public static string WallEast(int number) => $"Wall East {number}";
        public static string GantryBeam(int index) => $"Gantry Beam {index}";
        public static string IcicleMark(int number) => $"Icicle Mark {number}";
        public static string ConveyorPanel(string conveyor) => conveyor + " Panel";
        public static string IcicleSpikes(int number) => $"Icicle Mark {number} Spikes";
        public static string IcicleGround(int number) => $"Icicle Mark {number} Ground";
        public static string IcicleWarning(int number) => $"Icicle Mark {number} Warning";
        public static string CranePlatform(int index) => $"Crane Platform {index}";

        // 계단마다 계단 이름 뒤에 붙는 이름.
        public static string RampSupport(string ramp) => $"{ramp} Support";
        public static string RampStep(string ramp, int index) => $"{ramp} Step {index:00}";
        public static string RampCollider(string ramp) => $"{ramp} Ramp Collider";

        // 컨베이어마다 컨베이어 이름 뒤에 붙는 패널과 그 부품의 이름.
        private static readonly Regex PanelName = new Regex(@" Panel( Post| Board| Bar| Arrows)?$");

        /// <summary>
        /// name이 빌더가 짓는 이름과 겹칠 수 있으면 그 이유를, 아니면 null을 돌려준다.
        /// rampNames는 배치의 계단 이름들(계단마다 받침·디딤판·경사 콜라이더 이름이 생긴다).
        /// </summary>
        public static string FindClash(string name, IEnumerable<string> rampNames)
        {
            if (name.Contains("/"))
            {
                return "'/'는 프리팹 경로 구분자라 이름에 쓸 수 없다";
            }

            if (System.Array.IndexOf(Fixed, name) >= 0 || Numbered.IsMatch(name) || PanelName.IsMatch(name))
            {
                return "빌더가 만드는 오브젝트 이름과 겹친다";
            }

            foreach (var ramp in rampNames)
            {
                if (string.IsNullOrEmpty(ramp))
                {
                    continue;
                }

                if (name == RampSupport(ramp) || name == RampCollider(ramp)
                    || Regex.IsMatch(name, "^" + Regex.Escape(ramp) + @" Step \d+$"))
                {
                    return $"계단 '{ramp}'의 받침·디딤판·경사 콜라이더 이름과 겹친다";
                }
            }

            return null;
        }
    }
}
