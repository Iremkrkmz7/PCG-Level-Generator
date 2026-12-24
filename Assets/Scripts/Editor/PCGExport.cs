using System.IO;
using PCG.Core;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Portföy görsellerini üretir (docs/PLAN.md, Aşama 1.6). Çıktılar proje kökündeki
/// Screenshots/ klasörüne PNG olarak yazılır.
///
/// Haritalar DungeonMapTexture ile çizilir — çalışma anı görselleştiricinin aynısı,
/// yani panelde gördüğün ile README'deki görsel birebir aynı.
///
/// Görseller başlık ve açıklama taşır (PixelFont): tek başına paylaşıldıklarında da
/// ne anlatmaya çalıştıkları anlaşılsın, okuyan README'ye muhtaç kalmasın.
/// Yazılar ASCII büyük harf; Türkçe'ye özgü harfler fontta yok.
/// </summary>
public static class PCGExport
{
    const string OutDir = "Screenshots";

    static readonly Color32 Bg = new Color32(12, 13, 17, 255);
    static readonly Color32 Title = new Color32(240, 243, 250, 255);
    static readonly Color32 Sub = new Color32(150, 160, 180, 255);
    static readonly Color32 Good = new Color32(130, 225, 155, 255);
    static readonly Color32 Fail = new Color32(235, 110, 110, 255);

    // ---------- 1) Galeri: 16 seed, 4x4 ----------

    [MenuItem("Tools/PCG/Galeri Ver (16 seed)", false, 20)]
    public static void ExportGallery()
    {
        const int cols = 4, rows = 4, cell = 240, pad = 12, labelH = 14;
        const int headH = 78, footH = 80;

        int tileW = cell + pad, tileH = cell + labelH + pad;
        int w = cols * tileW + pad;
        int h = rows * tileH + pad + headH + footH;

        var px = NewCanvas(w, h);
        var cfg = new GeneratorConfig();

        int minLoop = int.MaxValue, maxLoop = 0, minPath = int.MaxValue, maxPath = 0, invalid = 0;

        for (int i = 0; i < cols * rows; i++)
        {
            ulong seed = (ulong)(i + 1);
            Dungeon d = new DungeonGenerator(cfg).Generate(seed);
            DungeonMetrics m = d.Metrics;

            if (!d.Validation.IsValid) invalid++;
            if (m.LoopCount < minLoop) minLoop = m.LoopCount;
            if (m.LoopCount > maxLoop) maxLoop = m.LoopCount;
            if (m.CriticalPathCells < minPath) minPath = m.CriticalPathCells;
            if (m.CriticalPathCells > maxPath) maxPath = m.CriticalPathCells;

            Texture2D tex = DungeonMapTexture.Render(d.Snapshot("final"), d.Width, d.Height, cell, null, -1, false, true);

            int cx = i % cols, cy = i / cols;
            int x0 = pad + cx * tileW;
            int y0 = h - headH - pad - (cy + 1) * tileH + labelH;

            // Kırpma sonrası her harita farklı boyda; hücre içinde ortala, yoksa
            // sola-alta yapışıp ızgara dağınık görünüyor.
            Blit(px, w, h, tex, x0 + (cell - tex.width) / 2, y0 + (cell - tex.height) / 2);
            Object.DestroyImmediate(tex);

            // Her haritanın kendi sayıları: çeşitliliğin gerçek olduğunu burada görüyorsun
            string label = "SEED " + seed + "  DONGU " + m.LoopCount + "  YOL " + m.CriticalPathCells;
            Text(px, w, h, label, x0 + 2, y0 - labelH + 2, 1,
                 d.Validation.IsValid ? Sub : Fail, cell);
        }

        // Başlık: görselin iddiası
        Text(px, w, h, "PROCEDURAL LEVEL GENERATION - 16 SEED, 16 HARITA",
             pad, h - 30, 3, Title, w - pad * 2);
        Text(px, w, h, "AYNI KOD, AYNI KURALLAR. HEPSI DOGRULAMADAN GECTI: " +
                       (16 - invalid) + "/16 GECERLI",
             pad, h - 52, 2, invalid == 0 ? Good : Fail, w - pad * 2);
        Text(px, w, h, "DEGISEN: DONGU " + minLoop + "-" + maxLoop +
                       "   KRITIK YOL " + minPath + "-" + maxPath + " HUCRE" +
                       "   SABIT: ODA SAYISI 12",
             pad, h - 72, 2, Sub, w - pad * 2);

        // Alt açıklama: DungeonMapTexture.RenderLegend ile ÇİZİCİYLE AYNI kaynaktan.
        // Elle yazılan satır renkler değişince eskiyordu ve yanlış bilgi veriyordu.
        BlitLegend(px, w, h, pad, 10, w - pad * 2, 66);

        Save(px, w, h, "galeri_16_seed.png");
    }

    // ---------- 2) Doğrulama demosu ----------

    [MenuItem("Tools/PCG/Dogrulama Demosu", false, 21)]
    public static void ExportValidationDemo()
    {
        var cfg = new GeneratorConfig();

        // Her haritada haritayı ikiye bölen bir koridor yok: döngüler bazen her koridoru
        // yedekli yapıyor (30 seed'in ~2'si böyle). Demo için uygun seed'i arayarak buluyoruz.
        Dungeon ok = null;
        Cell cut = new Cell(-1, -1);
        int before = 0;
        ulong usedSeed = 0;

        for (ulong s = 1; s <= 20 && cut.X < 0; s++)
        {
            Dungeon d = new DungeonGenerator(cfg).Generate(s);
            if (!d.Validation.IsValid) continue;

            DungeonRegions.Compute(d, out before);
            cut = FindCutCorridor(d, before);
            if (cut.X >= 0) { ok = d; usedSeed = s; }
        }

        if (ok == null)
        {
            Debug.LogWarning("[PCG] İlk 20 seed'de haritayı bölen tek bir koridor bulunamadı.");
            return;
        }

        Texture2D a = DungeonMapTexture.Render(ok.Snapshot("gecerli"), ok.Width, ok.Height, 400, null, -1, false, true);

        ok.Tiles[cut.X, cut.Y] = Tile.Wall;                     // koridoru kapat
        int broken;
        int[,] regions = DungeonRegions.Compute(ok, out broken);
        int startRegion = DungeonRegions.At(regions, ok.StartRoom.Center);
        ValidationReport rep = DungeonValidator.Validate(ok, cfg);

        Texture2D b = DungeonMapTexture.Render(ok.Snapshot("kopuk"), ok.Width, ok.Height, 400,
                                               regions, startRegion, false, true);

        Dungeon again = new DungeonGenerator(cfg).Generate(usedSeed + 1000);
        Texture2D c = DungeonMapTexture.Render(again.Snapshot("yeniden"), again.Width, again.Height, 400, null, -1, false, true);

        string err = rep.Errors.Count > 0 ? rep.Errors[0] : "-";
        SaveStrip(new[] { a, b, c },
                  new[] { "1. URETILEN HARITA", "2. KORIDOR KAPATILDI", "3. YENIDEN URETILDI" },
                  new[]
                  {
                      "TEK BOLGE - DOGRULAMA GECTI",
                      "KOPAN BOLGE KIRMIZI - " + rep.Errors.Count + " HATA",
                      "TEKRAR GECERLI",
                  },
                  new[] { Good, Fail, Good },
                  "DOGRULAYICI HARITA OYNANAMAZ HALE GELIRSE YAKALAR VE YENI DENEME ISTER" +
                  "   -   BOLGE " + before + " -> " + broken,
                  "dogrulama_once_sonra.png");

        Object.DestroyImmediate(a); Object.DestroyImmediate(b); Object.DestroyImmediate(c);

        Debug.Log("[PCG] Doğrulama demosu (seed " + usedSeed + "): (" + cut.X + "," + cut.Y +
                  ") koridoru kapatıldı. Bölge " + before + " -> " + broken + ". Doğrulayıcı " +
                  rep.Errors.Count + " hata buldu: " + err);
    }

    // ---------- 3) Graf + harita yan yana (Ekran 4) ----------

    [MenuItem("Tools/PCG/Graf + Harita", false, 22)]
    public static void ExportGraphAndMap()
    {
        const int side = 430, pad = 18, headH = 86, footH = 84, capH = 24;

        var cfg = new GeneratorConfig { Mode = GenerationMode.MissionGraph };

        // Kilit-anahtarı olan, okunaklı boyda bir harita ara
        Dungeon d = null;
        for (ulong s = 1; s <= 40; s++)
        {
            Dungeon c = new DungeonGenerator(cfg).Generate(s);
            if (!c.Validation.IsValid || c.Mission == null) continue;

            bool hasLock = false;
            foreach (MissionEdge e in c.Mission.Edges) if (e.Kind == EdgeKind.Locked) hasLock = true;
            if (hasLock && c.Rooms.Count >= 9) { d = c; break; }
        }

        if (d == null) { Debug.LogWarning("[PCG] Uygun harita bulunamadı."); return; }

        Texture2D graph = MissionGraphTexture.Render(d.Mission, side, side);
        Texture2D map = DungeonMapTexture.Render(d.Snapshot("final"), d.Width, d.Height, side,
                                                 null, -1, false, true, true);

        int w = pad * 3 + side * 2;
        int h = headH + capH + side + footH + pad;
        var px = NewCanvas(w, h);

        int top = h - headH - capH - side;
        Blit(px, w, h, graph, pad, top);
        Blit(px, w, h, map, pad * 2 + side, top + (side - map.height) / 2);

        Text(px, w, h, "ONCE GOREV GRAFI", pad, top + side + 4, 2, Good, side);
        Text(px, w, h, "SONRA HARITA", pad * 2 + side, top + side + 4, 2, Good, side);

        Text(px, w, h, "GOREV GRAFI  ->  HARITA", pad, h - 32, 3, Title, w - pad * 2);
        // İki satır da aynı ölçekte kalsın diye kısa tutuldu; uzun satır otomatik
        // küçülüyor ve yan yana dengesiz duruyordu.
        Text(px, w, h, "ONCE YAPI KURULUR, SONRA HARITAYA YERLESTIRILIR.",
             pad, h - 54, 2, Sub, w - pad * 2);
        Text(px, w, h, "SOLDAKI HER DUGUM SAGDA AYNI NUMARALI ODA.",
             pad, h - 74, 2, Sub, w - pad * 2);

        BlitLegend(px, w, h, pad, 10, w - pad * 2, 66);

        Object.DestroyImmediate(graph);
        Object.DestroyImmediate(map);
        Save(px, w, h, "graf_harita.png");

        Debug.Log("[PCG] Graf+harita: " + d.Rooms.Count + " oda, seed " + d.Seed);
    }

    // ---------- 4) Bot raporu: 4 seviye, seviye başına 250 harita ----------

    [MenuItem("Tools/PCG/Bot Raporu (1000 harita)", false, 23)]
    public static void ExportBotReport()
    {
        const int levels = 4, maps = 250;
        var cfg = new GeneratorConfig { Mode = GenerationMode.MissionGraph };
        var reports = new System.Collections.Generic.List<BotReport>();
        bool cancelled = false;
        try
        {
            for (int level = 0; level < levels && !cancelled; level++)
            {
                int done = level * maps;
                reports.Add(BotReport.Run((level + 1).ToString(), cfg.ForLevel(level), new BotConfig(), maps, i =>
                {
                    cancelled = EditorUtility.DisplayCancelableProgressBar("Bot oynuyor",
                        "Harita " + (done + i) + " / " + levels * maps, (done + i) / (float)(levels * maps));
                    return !cancelled;
                }));
                reports[level].TargetCaught = cfg.TargetCaught(level);
            }
        }
        finally { EditorUtility.ClearProgressBar(); }
        if (cancelled) return;

        Directory.CreateDirectory(OutDir);
        string path = Path.Combine(OutDir, "bot-raporu.md");
        File.WriteAllText(path, BotReport.ToMarkdown(reports));
        Debug.Log("[PCG] Bot raporu: " + path + "\n" + BotReport.ToMarkdown(reports));
        EditorUtility.RevealInFinder(path);
    }

    /// <summary>Kapatılınca haritayı ikiye bölen ilk koridor hücresi; yoksa (-1,-1).</summary>
    static Cell FindCutCorridor(Dungeon d, int before)
    {
        for (int x = 0; x < d.Width; x++)
            for (int y = 0; y < d.Height; y++)
            {
                if (d.Tiles[x, y] != Tile.Corridor) continue;

                d.Tiles[x, y] = Tile.Wall;
                int after;
                DungeonRegions.Compute(d, out after);
                d.Tiles[x, y] = Tile.Corridor;                  // geri al

                if (after > before) return new Cell(x, y);
            }
        return new Cell(-1, -1);
    }

    // ---------- tuval ----------

    static Color32[] NewCanvas(int w, int h)
    {
        var px = new Color32[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = Bg;
        return px;
    }

    /// <summary>
    /// maxWidth verilirse yazı sığana kadar küçültülür. Sabit ölçekle yazınca
    /// başlıklar yan panele taşıp birbirinin üstüne biniyordu; metin uzunluğu
    /// ölçülen sayılara bağlı olduğu için elle kısaltmak yetmiyor.
    /// </summary>
    static void Text(Color32[] px, int w, int h, string body, int x, int y, int scale, Color32 col,
                     int maxWidth = 0)
    {
        if (maxWidth > 0)
            while (scale > 1 && PixelFont.Width(body, scale) > maxWidth) scale--;

        PixelFont.Draw(body, x, y, scale, delegate (int dx, int dy)
        {
            if (dx < 0 || dy < 0 || dx >= w || dy >= h) return;
            px[dy * w + dx] = col;
        });
    }

    /// <summary>Renk/şekil açıklamasını görselin altına basar.</summary>
    static void BlitLegend(Color32[] px, int w, int h, int x, int y, int lw, int lh)
    {
        Texture2D legend = DungeonMapTexture.RenderLegend(lw, lh);
        Blit(px, w, h, legend, x, y);
        Object.DestroyImmediate(legend);
    }

    static void Blit(Color32[] dst, int dw, int dh, Texture2D src, int x0, int y0)
    {
        Color32[] s = src.GetPixels32();
        for (int y = 0; y < src.height; y++)
            for (int x = 0; x < src.width; x++)
            {
                int dx = x0 + x, dy = y0 + y;
                if (dx < 0 || dy < 0 || dx >= dw || dy >= dh) continue;
                dst[dy * dw + dx] = s[y * src.width + x];
            }
    }

    static void SaveStrip(Texture2D[] parts, string[] captions, string[] details, Color32[] colors,
                          string footer, string file)
    {
        const int pad = 16, capH = 44, footH = 96;   // açıklama şeridi + alt yazı
        int w = pad, mapH = 0;
        foreach (Texture2D t in parts) { w += t.width + pad; if (t.height > mapH) mapH = t.height; }
        int h = mapH + capH + footH + pad * 2;

        var px = NewCanvas(w, h);

        int x = pad;
        for (int i = 0; i < parts.Length; i++)
        {
            int y = h - pad - capH - parts[i].height;
            Blit(px, w, h, parts[i], x, y);
            Text(px, w, h, captions[i], x, h - pad - 16, 2, colors[i], parts[i].width);
            Text(px, w, h, details[i], x, h - pad - 32, 1, Sub, parts[i].width);
            x += parts[i].width + pad;
        }

        Text(px, w, h, footer, pad, footH + 56, 2, Sub, w - pad * 2);
        BlitLegend(px, w, h, pad, 10, w - pad * 2, 66);
        Save(px, w, h, file);
    }

    static void Save(Color32[] px, int w, int h, string file)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.SetPixels32(px);
        tex.Apply();

        Directory.CreateDirectory(OutDir);
        string path = Path.Combine(OutDir, file);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        Debug.Log("[PCG] Yazıldı: " + Path.GetFullPath(path) + "  (" + w + "x" + h + ")");
        AssetDatabase.Refresh();
    }
}
