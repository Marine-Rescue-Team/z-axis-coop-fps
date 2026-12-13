namespace Game.Core
{
    /// <summary>웨이브 구성에서 찾은 문제와 위치. 해당하는 웨이브나 항목이 없으면 -1.</summary>
    public readonly struct WaveProblem
    {
        public int WaveIndex { get; }
        public int EntryIndex { get; }
        public string Message { get; }

        public WaveProblem(int waveIndex, int entryIndex, string message)
        {
            WaveIndex = waveIndex;
            EntryIndex = entryIndex;
            Message = message;
        }
    }
}
