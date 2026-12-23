namespace PCG.Core
{
    /// <summary>
    /// Oda şekli. Dikdörtgen varsayımını kırar: L, U, artı, sütunlu salon.
    /// Şablonlar Unity'den bağımsız; ScriptableObject yalnızca editörde veri
    /// girişi için gerekirse eklenir, üretim bu tabloyu kullanır.
    /// </summary>
    public enum RoomShape { Rect, L, U, Plus, Pillars }

    /// <summary>
    /// Bir odanın hangi hücrelerinin zemin olduğunu söyler.
    ///
    /// Değişmez kural: ODA MERKEZİ HER ZAMAN ZEMİNDİR. Koridorlar merkeze doğru
    /// kazılıyor, spawn'lar oda içinden seçiliyor ve doğrulayıcı merkezden BFS
    /// yapıyor — merkez boşluğa denk gelse bunların hepsi sessizce kırılırdı.
    /// </summary>
    public static class RoomShapes
    {
        /// <summary>Odanın (lx, ly) yerel hücresi zemin mi?</summary>
        public static bool IsFloor(RoomShape shape, int w, int h, int lx, int ly)
        {
            if (lx < 0 || ly < 0 || lx >= w || ly >= h) return false;

            // Merkez her koşulda zemin: altındaki şekil ne derse desin
            if (lx == w / 2 && ly == h / 2) return true;

            switch (shape)
            {
                case RoomShape.L: return !InCorner(w, h, lx, ly, Cut(w, h));
                case RoomShape.U: return !InNotch(w, h, lx, ly);
                case RoomShape.Plus: return !InAnyCorner(w, h, lx, ly, Cut(w, h) / 2 + 1);
                case RoomShape.Pillars: return !IsPillar(w, h, lx, ly);
                default: return true;
            }
        }

        /// <summary>Kesilen köşenin boyu; odanın küçük kenarının yarısından az.</summary>
        static int Cut(int w, int h)
        {
            int min = w < h ? w : h;
            int c = min / 2;
            return c < 2 ? 2 : c;
        }

        /// <summary>L: sağ üst köşe kesilir.</summary>
        static bool InCorner(int w, int h, int lx, int ly, int cut)
        {
            return lx >= w - cut && ly >= h - cut;
        }

        /// <summary>Artı: dört köşe de kesilir.</summary>
        static bool InAnyCorner(int w, int h, int lx, int ly, int cut)
        {
            bool left = lx < cut, right = lx >= w - cut;
            bool bottom = ly < cut, top = ly >= h - cut;
            return (left || right) && (bottom || top);
        }

        /// <summary>
        /// U: üst kenardan ortaya doğru bir oyuk. Oyuk merkezin bir üstünden
        /// başlar, böylece merkez sağlam kalır.
        /// </summary>
        static bool InNotch(int w, int h, int lx, int ly)
        {
            int x0 = w / 3, x1 = w - w / 3;
            return lx >= x0 && lx < x1 && ly > h / 2;
        }

        /// <summary>Sütunlu salon: iç kısımda düzenli aralıklı tek hücrelik sütunlar.</summary>
        static bool IsPillar(int w, int h, int lx, int ly)
        {
            if (lx < 2 || ly < 2 || lx >= w - 2 || ly >= h - 2) return false;   // kenarlar açık
            return lx % 3 == 0 && ly % 3 == 0;
        }

        /// <summary>
        /// Oda tipine uygun şekli seçer. Küçük odalar dikdörtgen kalır: 7'den dar
        /// bir odada köşe kesince içeride kullanılabilir alan kalmıyor.
        /// </summary>
        public static RoomShape Pick(RoomType type, int w, int h, Rng rng)
        {
            if (w < 7 || h < 7) return RoomShape.Rect;

            switch (type)
            {
                // Boss ve hazine göze çarpsın: salon ya da artı
                case RoomType.Boss:
                    return rng.Chance(0.5f) ? RoomShape.Pillars : RoomShape.Plus;
                case RoomType.Treasure:
                    return rng.Chance(0.5f) ? RoomShape.Plus : RoomShape.Rect;

                // Başlangıç sade kalsın: oyuncu ilk odada kaybolmasın
                case RoomType.Start:
                    return RoomShape.Rect;

                default:
                    int roll = rng.Range(0, 10);
                    if (roll < 5) return RoomShape.Rect;
                    if (roll < 7) return RoomShape.L;
                    if (roll < 9) return RoomShape.U;
                    return RoomShape.Pillars;
            }
        }
    }
}
