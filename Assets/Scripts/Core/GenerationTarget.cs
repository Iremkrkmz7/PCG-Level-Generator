namespace PCG.Core
{
    /// <summary>
    /// Oyuncunun kaydırıcılarla istediği harita. GeneratorConfig.ForTarget bunu üretim
    /// ayarlarına çevirir. Aynı seed ve aynı hedef hep aynı haritayı verir.
    /// </summary>
    [System.Serializable]
    public class GenerationTarget
    {
        public const int MinRooms = 6, MaxRooms = 18, MaxLoops = 3;

        /// <summary>0 = kolay, 1 = zor. Yalnızca düşmanları değiştirir; odalar ve koridorlar aynı kalır.</summary>
        public float Difficulty = 0.5f;
        /// <summary>Toplam oda sayısı (Start, Boss, anahtar ve hazine odaları dahil).</summary>
        public int Rooms = 10;
        /// <summary>İstenen kestirme sayısı. Sığmayan kestirme açılmaz, yani üst sınırdır.</summary>
        public int Loops = 1;
        /// <summary>0 = odaların çoğu yan dalda, 1 = hepsi Start'tan Boss'a giden yolda.</summary>
        public float Linearity = 0.5f;
    }
}
