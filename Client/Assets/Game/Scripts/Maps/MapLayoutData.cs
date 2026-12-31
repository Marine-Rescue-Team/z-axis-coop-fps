using System;
using System.Linq;

namespace Game.Maps
{
    /// <summary>
    /// 맵 배치 데이터 파일(JSON)의 모양. JsonUtility로 읽고 쓴다(MapLayoutJson).
    /// 좌표는 평면도 좌표: 가로 x 0~width(오른쪽으로), 세로 y 0~depth(아래로), 왼쪽 위가 원점. 높이는 1F 지면 기준 m.
    /// 파일에 없는 값은 0이나 빈 목록으로 읽히므로 MapLayoutValidator.CheckStructure가 걸러 낸다.
    /// </summary>
    [Serializable]
    public sealed class MapLayoutData
    {
        /// <summary>파일 형식 버전. 읽으면 MapLayoutJson.CurrentVersion으로 올라오고, 쓸 때도 그 버전으로 쓴다.</summary>
        public int version;

        // 맵 크기.
        public float width;
        public float depth;

        // 층 높이(1F 지면 기준).
        public float floor1;
        public float floor15;
        public float floor2;

        // 바깥 벽.
        public float wallHeight;
        public float wallThickness;

        /// <summary>새 난간의 기본 높이와 두께(편집기용). 빌더는 난간마다 적힌 bottom·top과 영역을 쓴다.</summary>
        public float railingHeight;
        public float railingThickness;

        // 입구: 입구 밖 막힌 공간의 깊이, 입구 표시(분홍 칸)의 시작 x, 적이 나오는 자리 x와 스포너의 흩기 반경.
        public float entranceAlcoveDepth;
        public float entranceMarkMinX;
        public float entranceSpawnX;
        public float entranceSpawnSpread;

        // 갠트리 레일 보의 상단 높이와 두께.
        public float gantryTop;
        public float gantryBeamThickness;

        // 고드름 표시(레일 보 아래에 매다는 상자)의 높이.
        public float icicleMarkHeight;

        // 트리 줄기.
        public float treeTrunkDiameter;
        public float treeTrunkHeight;

        public MapGateData gate = new MapGateData();
        public MapRectData respawnZone = new MapRectData();
        public MapRectData treeFoliage = new MapRectData();

        public MapFloorData[] floors = Array.Empty<MapFloorData>();
        public MapRampData[] ramps = Array.Empty<MapRampData>();
        public MapRailingData[] railings = Array.Empty<MapRailingData>();
        public MapEntranceData[] entrances = Array.Empty<MapEntranceData>();
        public MapRectData[] gantryBeams = Array.Empty<MapRectData>();
        public MapRectData[] icicleMarks = Array.Empty<MapRectData>();
        public MapPropData[] props = Array.Empty<MapPropData>();

        /// <summary>
        /// 깊은 사본(글로 바꿨다 읽지 않고 값을 그대로 옮긴다). NaN 같은 잘못된 값도 그대로 옮겨 검사가 볼 수 있다.
        /// 값 필드는 MemberwiseClone이 옮기고, 참조 필드(영역, 목록)만 따로 복사한다. 빈 항목(null)은 null로 둔다.
        /// </summary>
        internal MapLayoutData DeepCopy()
        {
            var copy = (MapLayoutData)MemberwiseClone();
            copy.gate = gate?.Copy();
            copy.respawnZone = respawnZone?.Copy();
            copy.treeFoliage = treeFoliage?.Copy();
            copy.floors = floors?.Select(item => item?.Copy()).ToArray();
            copy.ramps = ramps?.Select(item => item?.Copy()).ToArray();
            copy.railings = railings?.Select(item => item?.Copy()).ToArray();
            copy.entrances = entrances?.Select(item => item?.Copy()).ToArray();
            copy.gantryBeams = gantryBeams?.Select(item => item?.Copy()).ToArray();
            copy.icicleMarks = icicleMarks?.Select(item => item?.Copy()).ToArray();
            copy.props = props?.Select(item => item?.Copy()).ToArray();
            return copy;
        }
    }

    /// <summary>평면도 사각형. min이 max보다 작아야 한다.</summary>
    [Serializable]
    public sealed class MapRectData
    {
        public float minX;
        public float minY;
        public float maxX;
        public float maxY;

        public MapRectData()
        {
        }

        public MapRectData(float minX, float minY, float maxX, float maxY)
        {
            this.minX = minX;
            this.minY = minY;
            this.maxX = maxX;
            this.maxY = maxY;
        }

        internal MapRectData Copy() => (MapRectData)MemberwiseClone();

        public MapRectData(MapRect rect) : this(rect.MinX, rect.MinY, rect.MaxX, rect.MaxY)
        {
        }
    }

    /// <summary>거점(창고 문). 놓인 층 위로 height만큼 솟는다.</summary>
    [Serializable]
    public sealed class MapGateData
    {
        internal MapGateData Copy()
        {
            var copy = (MapGateData)MemberwiseClone();
            copy.area = area?.Copy();
            return copy;
        }

        public MapRectData area = new MapRectData();
        public float height;
    }

    /// <summary>바닥에서 top까지 꽉 찬 층 덩어리.</summary>
    [Serializable]
    public sealed class MapFloorData
    {
        internal MapFloorData Copy()
        {
            var copy = (MapFloorData)MemberwiseClone();
            copy.area = area?.Copy();
            return copy;
        }

        public string name;
        public MapRectData area = new MapRectData();
        public float top;
    }

    /// <summary>계단. 높은 쪽 끝(최소 x 또는 최소 y)의 높이 high에서 낮은 쪽 끝의 low로 내려간다.</summary>
    [Serializable]
    public sealed class MapRampData
    {
        internal MapRampData Copy()
        {
            var copy = (MapRampData)MemberwiseClone();
            copy.area = area?.Copy();
            return copy;
        }

        public string name;
        public MapRectData area = new MapRectData();
        public float high;
        public float low;

        /// <summary>true면 +x로, false면 +y로 내려간다.</summary>
        public bool descendsAlongX;
    }

    /// <summary>난간이나 계단 옆벽. bottom~top은 1F 지면 기준 높이.</summary>
    [Serializable]
    public sealed class MapRailingData
    {
        internal MapRailingData Copy()
        {
            var copy = (MapRailingData)MemberwiseClone();
            copy.area = area?.Copy();
            return copy;
        }

        public string name;
        public MapRectData area = new MapRectData();
        public float bottom;
        public float top;
    }

    /// <summary>오른쪽 벽의 입구. number는 기획서의 입구 번호(1부터 차례로).</summary>
    [Serializable]
    public sealed class MapEntranceData
    {
        internal MapEntranceData Copy()
        {
            var copy = (MapEntranceData)MemberwiseClone();
            copy.path = path?.Select(point => point?.Copy()).ToArray();
            return copy;
        }

        public int number;
        public float minY;
        public float maxY;

        /// <summary>적이 거점까지 가며 차례로 지날 점(#362). 비어 있으면 가장 짧은 길로 간다.</summary>
        [MapLayoutSinceVersion(3)]
        public MapPointData[] path = Array.Empty<MapPointData>();
    }

    /// <summary>평면도의 점.</summary>
    [Serializable]
    public sealed class MapPointData
    {
        internal MapPointData Copy() => (MapPointData)MemberwiseClone();

        public float x;
        public float y;
    }

    /// <summary>
    /// 층 위에 놓인 물체. kind는 PropKind의 이름(예: "WoodenCrate"). 놓인 자리의 층 높이에서 height만큼 솟는다.
    /// area는 돌리기 전의 사각형(가운데와 가로·세로 크기)이고, rotation은 area 가운데를 축으로 돈 각도(도)다(MapFootprint).
    /// </summary>
    [Serializable]
    public sealed class MapPropData
    {
        internal MapPropData Copy()
        {
            var copy = (MapPropData)MemberwiseClone();
            copy.area = area?.Copy();
            return copy;
        }

        public string name;
        public string kind;
        public MapRectData area = new MapRectData();
        public float height;

        /// <summary>수직축 회전(도). Unity의 Y축 회전과 같은 방향(위에서 보면 시계 방향). 버전 1 파일에는 없고 0으로 읽는다.</summary>
        [MapLayoutSinceVersion(2)]
        public float rotation;
    }
}
