using PCG.Core;
using UnityEngine;

/// <summary>
/// Bir pipeline adımını 2B üstten görünüm olarak doku üzerine çizer.
///
/// Neden doku: aynı kod hem çalışma anı görselleştiriciyi (Aşama 1.5) hem de
/// PNG dışa aktarımını (Aşama 1.6 galeri ve doğrulama görselleri) besliyor.
/// GL/LineRenderer için ayrıca ekran yakalamak gerekirdi.
///
/// Grid ile doku aynı yönde: ikisinde de y=0 altta, bu yüzden çevirme yok.
/// </summary>
public static class DungeonMapTexture
{
    static readonly Color32 Bg = new Color32(18, 20, 26, 255);
    static readonly Color32 FloorCol = new Color32(126, 124, 116, 255);
    static readonly Color32 CorridorCol = new Color32(92, 92, 100, 255);
    static readonly Color32 WallCol = new Color32(46, 49, 58, 255);

    static readonly Color32 CandidateCol = new Color32(225, 228, 235, 150);  // Delaunay: ince, soluk
    static readonly Color32 MstCol = new Color32(70, 205, 120, 255);         // MST: kalın yeşil
    static readonly Color32 LoopCol = new Color32(235, 150, 40, 255);        // döngü: turuncu

    static readonly Color32 StartCol = new Color32(70, 230, 110, 255);
    static readonly Color32 BossCol = new Color32(235, 70, 70, 255);
    static readonly Color32 TreasureCol = new Color32(240, 205, 60, 255);

    // Her şeyin rengi AYRIK olmalı: önce kırmızı üç ayrı şey demekti (Boss odası,
    // kapı, düşman), sarı iki şey (hazine, ödül), yeşil iki şey (Start, çıkış).
    // Haritaya bakan biri kırmızı hücrenin kapı mı düşman mı olduğunu anlayamıyordu.
    // Dört renk yeter; ayrımı ŞEKİL yapıyor. Dokuz ayrı renk kullanınca harita
    // karışıyordu ve hangi noktanın ne olduğu akılda kalmıyordu.
    //   kare   = oda işareti (başlangıç, boss, hazine)
    //   daire  = alınabilir şey (anahtar, ödül)
    //   üçgen  = düşman
    //   çubuk  = kapı (yolu kesen şey)
    //   halka  = çıkış
    //   artı   = sen
    static readonly Color32 EnemyCol = new Color32(235, 75, 75, 255);      // kırmızı
    static readonly Color32 RewardCol = new Color32(240, 205, 60, 255);    // sarı
    static readonly Color32 ExitCol = new Color32(70, 230, 110, 255);      // yeşil
    static readonly Color32 KeyCol = new Color32(90, 170, 245, 255);       // mavi
    static readonly Color32 DoorCol = new Color32(90, 170, 245, 255);      // mavi (anahtarla çift)

    /// <summary>
    /// Adımı yeni bir dokuya çizer. Çağıran eskisini Destroy etmeli.
    /// targetPixels: uzun kenarın yaklaşık piksel boyu.
    /// </summary>
    public static Texture2D Render(DungeonStep step, int gridW, int gridH, int targetPixels)
    {
        return Render(step, gridW, gridH, targetPixels, null, -1);
    }

    /// <summary>
    /// Bölge katmanıyla çizim.
    ///   regions == null      : normal görünüm
    ///   focusRegion &lt; 0    : her bölge ayrı renk (bölge ID görselleştirmesi)
    ///   focusRegion &gt;= 0   : o bölge normal, kopan parçalar kırmızı (doğrulama demosu)
    /// </summary>
    public static Texture2D Render(DungeonStep step, int gridW, int gridH, int targetPixels,
                                   int[,] regions, int focusRegion)
    {
        return Render(step, gridW, gridH, targetPixels, regions, focusRegion, true, false);
    }

    /// <summary>
    /// showGraph: Delaunay/MST/döngü çizgileri. Aşama görselleştiricide açık (orada
    ///   anlatılan şey graf), dışa aktarılan galeri/demo görsellerinde kapalı — orada
    ///   konu bitmiş zindan, çizgiler haritayı okunmaz hale getiriyordu.
    /// crop: boş kenarları atar. Haritaların kaplaması ~%19, yani çerçevenin çoğu
    ///   siyahtı; kırpınca aynı piksel bütçesine çok daha büyük zindan sığıyor.
    /// </summary>
    public static Texture2D Render(DungeonStep step, int gridW, int gridH, int targetPixels,
                                   int[,] regions, int focusRegion, bool showGraph, bool crop)
    {
        return Render(step, gridW, gridH, targetPixels, regions, focusRegion, showGraph, crop, false);
    }

    /// <summary>
    /// showRoomIds: her odanın merkezine görev grafındaki düğüm numarasını yazar.
    /// "Graf ↔ harita" görselinin asıl anlamı bu — soldaki düğüm 5, sağdaki oda 5.
    /// </summary>
    public static Texture2D Render(DungeonStep step, int gridW, int gridH, int targetPixels,
                                   int[,] regions, int focusRegion, bool showGraph, bool crop,
                                   bool showRoomIds)
    {
        int cx0 = 0, cy0 = 0, cw = gridW, ch = gridH;
        if (crop) Bounds(step, gridW, gridH, out cx0, out cy0, out cw, out ch);

        // Ölçek kırpılmış alana göre, çizim tam grid üzerine: böylece yardımcıların
        // koordinat hesabı değişmiyor, kırpma en sonda piksel kopyasıyla yapılıyor.
        int scale = Mathf.Max(2, targetPixels / Mathf.Max(cw, ch));
        int w = gridW * scale, h = gridH * scale;

        var px = new Color32[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = Bg;

        // Oda dikdörtgenleri önce: odalar artık 1. adımda zaten kazılı oluyor, ama
        // Tiles'ı boş gelen bir adım eklenirse oda şekilleri yine de görünsün.
        DrawRoomRects(px, w, step, gridW, gridH, scale);
        DrawTiles(px, w, step, gridW, gridH, scale);
        if (regions != null) DrawRegions(px, w, step, gridW, gridH, scale, regions, focusRegion);

        // Sıra önemli: adaylar en altta, MST üstünde, döngüler en üstte
        if (showGraph)
        {
            DrawEdges(px, w, h, step.Candidate, step, scale, CandidateCol, 1);
            DrawEdges(px, w, h, step.Mst, step, scale, MstCol, 2);
            DrawEdges(px, w, h, step.Loop, step, scale, LoopCol, 2);
        }

        // Oda işaretleri ÖNCE: çıkış ile Boss odası işareti aynı hücrede duruyor ve
        // kırmızı kare yeşil halkanın üstüne binip çıkışı görünmez yapıyordu.
        DrawRoomMarkers(px, w, h, step, scale);
        DrawSpawns(px, w, h, step, scale);
        if (showRoomIds) DrawRoomIds(px, w, h, step, scale);

        if (crop) { px = Crop(px, w, h, cx0 * scale, cy0 * scale, cw * scale, ch * scale); w = cw * scale; h = ch * scale; }

        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;      // hücreler keskin kalsın, bulanıklaşmasın
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    /// <summary>Dolu hücreleri çevreleyen kutu (1 hücre pay ile).</summary>
    static void Bounds(DungeonStep step, int gw, int gh, out int x0, out int y0, out int w, out int h)
    {
        int minX = gw, minY = gh, maxX = -1, maxY = -1;
        for (int x = 0; x < gw; x++)
            for (int y = 0; y < gh; y++)
            {
                if (step.Tiles[x, y] == Tile.Empty) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }

        if (maxX < 0) { x0 = 0; y0 = 0; w = gw; h = gh; return; }   // hiç dolu hücre yok

        minX = Mathf.Max(0, minX - 1); minY = Mathf.Max(0, minY - 1);
        maxX = Mathf.Min(gw - 1, maxX + 1); maxY = Mathf.Min(gh - 1, maxY + 1);
        x0 = minX; y0 = minY; w = maxX - minX + 1; h = maxY - minY + 1;
    }

    static Color32[] Crop(Color32[] src, int sw, int sh, int x0, int y0, int w, int h)
    {
        var dst = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int sx = x0 + x, sy = y0 + y;
                dst[y * w + x] = (sx >= 0 && sy >= 0 && sx < sw && sy < sh) ? src[sy * sw + sx] : Bg;
            }
        return dst;
    }

    /// <summary>
    /// Haritanın altına konan renk açıklaması. Harita tek başına okunabilmeli:
    /// hangi noktanın anahtar, hangi hücrenin kapı olduğu dışarıdan bilinmesin.
    /// </summary>
    public static Texture2D RenderLegend(int width, int height)
    {
        var px = new Color32[width * height];
        for (int i = 0; i < px.Length; i++) px[i] = Bg;

        string[] labels = { "BASLANGIC", "BOSS ODASI", "CIKIS",
                            "ANAHTAR",   "KAPI",       "HAZINE",
                            "DUSMAN",    "ODUL",       "SEN" };
        Color32[] colors = { StartCol, BossCol, ExitCol,
                             KeyCol,   DoorCol, TreasureCol,
                             EnemyCol, RewardCol, new Color32(255, 255, 255, 255) };

        const int cols = 3, rowH = 19, pad = 6, sw = 9;
        int colW = (width - pad * 2) / cols;

        for (int i = 0; i < labels.Length; i++)
        {
            int cx = pad + (i % cols) * colW;
            int cy = height - pad - rowH - (i / cols) * rowH;

            int gx = cx + sw / 2, gy = cy + 3 + sw / 2, gr = sw / 2;
            switch (labels[i])
            {
                case "DUSMAN": Triangle(px, width, height, gx, gy, gr, colors[i]); break;
                case "KAPI": Bar(px, width, height, gx, gy, gr, colors[i]); break;
                case "CIKIS": Ring(px, width, height, gx, gy, gr, colors[i]); break;
                case "ANAHTAR":
                case "ODUL": Disc(px, width, height, gx, gy, gr, colors[i]); break;
                default: Square(px, width, height, gx, gy, gr, colors[i]); break;
            }

            PixelFont.Draw(labels[i], cx + sw + 5, cy + 4, 1, delegate (int x, int y)
            {
                if (x < 0 || y < 0 || x >= width || y >= height) return;
                px[y * width + x] = new Color32(185, 192, 205, 255);
            });
        }

        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    static void DrawTiles(Color32[] px, int w, DungeonStep step, int gw, int gh, int scale)
    {
        for (int gx = 0; gx < gw; gx++)
            for (int gy = 0; gy < gh; gy++)
            {
                Color32 c;
                switch (step.Tiles[gx, gy])
                {
                    case Tile.Floor: c = FloorCol; break;
                    case Tile.Corridor: c = CorridorCol; break;
                    case Tile.Wall: c = WallCol; break;
                    // Door koridor rengiyle dolar: yol kesintisiz görünsün. Kapının
                    // kendisi diğer her şey gibi düz bir nokta olarak çiziliyor.
                    case Tile.Door: c = CorridorCol; break;
                    default: continue;
                }
                FillCell(px, w, gx, gy, scale, c);
            }
    }

    static readonly Color32 BrokenCol = new Color32(205, 55, 55, 255);   // kopan parça

    static void DrawRegions(Color32[] px, int w, DungeonStep step, int gw, int gh, int scale,
                            int[,] regions, int focusRegion)
    {
        for (int gx = 0; gx < gw; gx++)
            for (int gy = 0; gy < gh; gy++)
            {
                int id = regions[gx, gy];
                if (id < 0) continue;                       // yürünemez hücre

                if (focusRegion >= 0)
                {
                    if (id == focusRegion) continue;        // ana bölge olduğu gibi kalsın
                    FillCell(px, w, gx, gy, scale, BrokenCol);
                }
                else FillCell(px, w, gx, gy, scale, RegionColor(id));
            }
    }

    /// <summary>Bölge başına ayrışık renk: altın oran adımıyla ton seçilir, komşular karışmaz.</summary>
    static Color32 RegionColor(int id)
    {
        float hue = (id * 0.6180339887f) % 1f;
        Color c = Color.HSVToRGB(hue, 0.50f, 0.80f);
        return new Color32((byte)(c.r * 255), (byte)(c.g * 255), (byte)(c.b * 255), 255);
    }

    static void DrawRoomRects(Color32[] px, int w, DungeonStep step, int gw, int gh, int scale)
    {
        foreach (RoomShot r in step.Rooms)
            for (int gx = r.X; gx < r.X + r.W; gx++)
                for (int gy = r.Y; gy < r.Y + r.H; gy++)
                {
                    if (gx < 0 || gy < 0 || gx >= gw || gy >= gh) continue;
                    FillCell(px, w, gx, gy, scale, FloorCol);
                }
    }

    static void FillCell(Color32[] px, int w, int gx, int gy, int scale, Color32 c)
    {
        int x0 = gx * scale, y0 = gy * scale;
        for (int x = x0; x < x0 + scale; x++)
            for (int y = y0; y < y0 + scale; y++)
                px[y * w + x] = c;
    }

    static void DrawEdges(Color32[] px, int w, int h, System.Collections.Generic.List<Edge> edges,
                          DungeonStep step, int scale, Color32 col, int thickness)
    {
        if (edges == null) return;
        foreach (Edge e in edges)
        {
            if (e.A < 0 || e.B < 0 || e.A >= step.Rooms.Count || e.B >= step.Rooms.Count) continue;
            Cell a = step.Rooms[e.A].Center, b = step.Rooms[e.B].Center;
            Line(px, w, h, Mid(a.X, scale), Mid(a.Y, scale), Mid(b.X, scale), Mid(b.Y, scale), col, thickness);
        }
    }

    static void DrawRoomMarkers(Color32[] px, int w, int h, DungeonStep step, int scale)
    {
        foreach (RoomShot r in step.Rooms)
        {
            Color32 c;
            switch (r.Type)
            {
                case RoomType.Start: c = StartCol; break;
                case RoomType.Boss: c = BossCol; break;
                case RoomType.Treasure: c = TreasureCol; break;
                default: continue;
            }
            Square(px, w, h, Mid(r.Center.X, scale), Mid(r.Center.Y, scale), MarkerRadius(scale), c);
        }
    }

    /// <summary>Oda numaraları: graftaki düğüm numarasıyla aynı.</summary>
    static void DrawRoomIds(Color32[] px, int w, int h, DungeonStep step, int scale)
    {
        for (int i = 0; i < step.Rooms.Count; i++)
        {
            string id = i.ToString();
            int tw = PixelFont.Width(id, 2);
            int x = Mid(step.Rooms[i].Center.X, scale) - tw / 2;
            int y = Mid(step.Rooms[i].Center.Y, scale) + MarkerRadius(scale) + 3;

            PixelFont.Draw(id, x, y, 2, delegate (int px2, int py2)
            {
                if (px2 < 0 || py2 < 0 || px2 >= w || py2 >= h) return;
                px[py2 * w + px2] = new Color32(235, 238, 245, 255);
            });
        }
    }

    static void DrawSpawns(Color32[] px, int w, int h, DungeonStep step, int scale)
    {
        foreach (SpawnPoint s in step.Spawns)
        {
            Color32 c;
            switch (s.Kind)
            {
                case SpawnKind.Enemy: c = EnemyCol; break;
                case SpawnKind.Reward: c = RewardCol; break;
                case SpawnKind.Key: c = KeyCol; break;
                case SpawnKind.Door: c = DoorCol; break;
                default: c = ExitCol; break;
            }
            int mx = Mid(s.Cell.X, scale), my = Mid(s.Cell.Y, scale), mr = MarkerRadius(scale);
            switch (s.Kind)
            {
                case SpawnKind.Enemy: Triangle(px, w, h, mx, my, mr, c); break;
                case SpawnKind.Door: Bar(px, w, h, mx, my, mr, c); break;
                case SpawnKind.Exit: Ring(px, w, h, mx, my, mr, c); break;
                default: Disc(px, w, h, mx, my, mr, c); break;      // anahtar, ödül
            }
        }
    }

    static int Mid(int gridCoord, int scale) { return gridCoord * scale + scale / 2; }

    /// <summary>Tüm işaretler aynı boyda; ayrımı şekil yapıyor.</summary>
    static int MarkerRadius(int scale) { return Mathf.Max(3, scale * 2 / 3); }

    static void Put(Color32[] px, int w, int h, int x, int y, Color32 c)
    {
        if (x < 0 || y < 0 || x >= w || y >= h) return;
        px[y * w + x] = c;
    }

    static void Square(Color32[] px, int w, int h, int cx, int cy, int r, Color32 c)
    {
        for (int x = cx - r; x <= cx + r; x++)
            for (int y = cy - r; y <= cy + r; y++) Put(px, w, h, x, y, c);
    }

    /// <summary>İçi boş kare: çıkış.</summary>
    static void Ring(Color32[] px, int w, int h, int cx, int cy, int r, Color32 c)
    {
        for (int x = cx - r; x <= cx + r; x++)
            for (int y = cy - r; y <= cy + r; y++)
            {
                bool edge = x <= cx - r + 1 || x >= cx + r - 1 || y <= cy - r + 1 || y >= cy + r - 1;
                if (edge) Put(px, w, h, x, y, c);
            }
    }

    /// <summary>Yukarı bakan üçgen: düşman.</summary>
    static void Triangle(Color32[] px, int w, int h, int cx, int cy, int r, Color32 c)
    {
        for (int row = 0; row <= 2 * r; row++)
        {
            int half = (2 * r - row) / 2;
            int y = cy - r + row;
            for (int x = cx - half; x <= cx + half; x++) Put(px, w, h, x, y, c);
        }
    }

    /// <summary>Yolu kesen kısa çubuk: kapı.</summary>
    static void Bar(Color32[] px, int w, int h, int cx, int cy, int r, Color32 c)
    {
        for (int x = cx - r - 1; x <= cx + r + 1; x++)
            for (int y = cy - r / 2; y <= cy + r / 2; y++) Put(px, w, h, x, y, c);
    }

    static void Disc(Color32[] px, int w, int h, int cx, int cy, int r, Color32 c)
    {
        for (int x = cx - r; x <= cx + r; x++)
            for (int y = cy - r; y <= cy + r; y++)
            {
                if (x < 0 || y < 0 || x >= w || y >= h) continue;
                int dx = x - cx, dy = y - cy;
                if (dx * dx + dy * dy > r * r) continue;
                px[y * w + x] = c;
            }
    }

    /// <summary>Bresenham; kalınlık için her noktada küçük bir kare basılır.</summary>
    static void Line(Color32[] px, int w, int h, int x0, int y0, int x1, int y1, Color32 c, int thickness)
    {
        int dx = Mathf.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
        int dy = -Mathf.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
        int err = dx + dy;

        while (true)
        {
            Dot(px, w, h, x0, y0, thickness, c);
            if (x0 == x1 && y0 == y1) break;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
        }
    }

    static void Dot(Color32[] px, int w, int h, int cx, int cy, int t, Color32 c)
    {
        int half = t / 2;
        for (int x = cx - half; x <= cx - half + t - 1; x++)
            for (int y = cy - half; y <= cy - half + t - 1; y++)
            {
                if (x < 0 || y < 0 || x >= w || y >= h) continue;
                // Soluk renkleri üstüne bindir: aday kenarlar zemini tamamen ezmesin
                if (c.a < 255)
                {
                    int i = y * w + x;
                    Color32 bg = px[i];
                    float a = c.a / 255f;
                    px[i] = new Color32((byte)(c.r * a + bg.r * (1 - a)),
                                        (byte)(c.g * a + bg.g * (1 - a)),
                                        (byte)(c.b * a + bg.b * (1 - a)), 255);
                }
                else px[y * w + x] = c;
            }
    }
}
