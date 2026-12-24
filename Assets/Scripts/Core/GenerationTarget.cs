namespace PCG.Core
{
    /// <summary>
    /// The map the player asks for with the sliders. GeneratorConfig.ForTarget turns it into
    /// generator settings. The same seed and target always give the same map.
    /// </summary>
    [System.Serializable]
    public class GenerationTarget
    {
        public const int MinRooms = 6, MaxRooms = 18, MaxLoops = 3;

        /// <summary>0 = easy, 1 = hard. Changes only the enemies; rooms and corridors stay the same.</summary>
        public float Difficulty = 0.5f;
        /// <summary>Total number of rooms (including Start, Boss, key and treasure rooms).</summary>
        public int Rooms = 10;
        /// <summary>Requested shortcuts. One that does not fit is left out, so this is an upper limit.</summary>
        public int Loops = 1;
        /// <summary>0 = most rooms on side branches, 1 = all on the way from Start to Boss.</summary>
        public float Linearity = 0.5f;
    }
}
