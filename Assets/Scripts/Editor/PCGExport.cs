using System.IO;
using PCG.Core;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Makes the images for the README. They are written as PNG to the
/// Screenshots/ folder in the project root.
///
/// Maps are drawn with DungeonMapTexture, the same code as the runtime viewer,
/// so the panel and the README show exactly the same picture.
///
/// The images carry a title and captions (PixelFont), so they make sense when
/// shared on their own, without the README.
/// Text is in ASCII capitals; the font has no accented letters.
/// </summary>
public static class PCGExport
{
    const string OutDir = "Screenshots";

    static readonly Color32 Bg = new Color32(12, 13, 17, 255);
    static readonly Color32 Title = new Color32(240, 243, 250, 255);
    static readonly Color32 Sub = new Color32(150, 160, 180, 255);
    static readonly Color32 Good = new Color32(130, 225, 155, 255);
    static readonly Color32 Fail = new Color32(235, 110, 110, 255);

    // ---------- 1) Gallery: 16 seeds, 4x4 ----------

    [MenuItem("Tools/PCG/Export Gallery (16 seeds)", false, 20)]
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

            // After cropping every map has a different size; centre it in its cell, or it sticks
            // to the bottom left and the grid looks untidy.
            Blit(px, w, h, tex, x0 + (cell - tex.width) / 2, y0 + (cell - tex.height) / 2);
            Object.DestroyImmediate(tex);

            // Each map's own numbers: this is where you see that the variety is real
            string label = "SEED " + seed + "  LOOPS " + m.LoopCount + "  PATH " + m.CriticalPathCells;
            Text(px, w, h, label, x0 + 2, y0 - labelH + 2, 1,
                 d.Validation.IsValid ? Sub : Fail, cell);
        }

        // Title: what the image claims
        Text(px, w, h, "PROCEDURAL LEVEL GENERATION - 16 SEEDS, 16 MAPS",
             pad, h - 30, 3, Title, w - pad * 2);
        Text(px, w, h, "SAME CODE, SAME RULES. PASSED VALIDATION: " +
                       (16 - invalid) + "/16",
             pad, h - 52, 2, invalid == 0 ? Good : Fail, w - pad * 2);
        Text(px, w, h, "VARIES: LOOPS " + minLoop + "-" + maxLoop +
                       "   CRITICAL PATH " + minPath + "-" + maxPath + " CELLS" +
                       "   FIXED: 12 ROOMS",
             pad, h - 72, 2, Sub, w - pad * 2);

        // Legend: from the SAME source as the drawing code, DungeonMapTexture.RenderLegend.
        // A line written by hand went out of date when colours changed and was wrong.
        BlitLegend(px, w, h, pad, 10, w - pad * 2, 66);

        Save(px, w, h, "gallery_16_seeds.png");
    }

    // ---------- 2) Validation demo ----------

    [MenuItem("Tools/PCG/Validation Demo", false, 21)]
    public static void ExportValidationDemo()
    {
        var cfg = new GeneratorConfig();

        // Not every map has a corridor that splits it in two: loops sometimes make every corridor
        // redundant (~2 of 30 seeds). So we search for a seed that suits the demo.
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
            Debug.LogWarning("[PCG] No single corridor splits the map in the first 20 seeds.");
            return;
        }

        Texture2D a = DungeonMapTexture.Render(ok.Snapshot("valid"), ok.Width, ok.Height, 400, null, -1, false, true);

        ok.Tiles[cut.X, cut.Y] = Tile.Wall;                     // block the corridor
        int broken;
        int[,] regions = DungeonRegions.Compute(ok, out broken);
        int startRegion = DungeonRegions.At(regions, ok.StartRoom.Center);
        ValidationReport rep = DungeonValidator.Validate(ok, cfg);

        Texture2D b = DungeonMapTexture.Render(ok.Snapshot("broken"), ok.Width, ok.Height, 400,
                                               regions, startRegion, false, true);

        Dungeon again = new DungeonGenerator(cfg).Generate(usedSeed + 1000);
        Texture2D c = DungeonMapTexture.Render(again.Snapshot("retry"), again.Width, again.Height, 400, null, -1, false, true);

        string err = rep.Errors.Count > 0 ? rep.Errors[0] : "-";
        SaveStrip(new[] { a, b, c },
                  new[] { "1. GENERATED MAP", "2. CORRIDOR BLOCKED", "3. GENERATED AGAIN" },
                  new[]
                  {
                      "ONE REGION - VALID",
                      "CUT-OFF REGION IN RED - " + rep.Errors.Count + " ERRORS",
                      "VALID AGAIN",
                  },
                  new[] { Good, Fail, Good },
                  "THE VALIDATOR CATCHES UNPLAYABLE MAPS AND ASKS FOR A NEW ATTEMPT" +
                  "   -   REGIONS " + before + " -> " + broken,
                  "validation_before_after.png");

        Object.DestroyImmediate(a); Object.DestroyImmediate(b); Object.DestroyImmediate(c);

        Debug.Log("[PCG] Validation demo (seed " + usedSeed + "): (" + cut.X + "," + cut.Y +
                  ") corridor blocked. Regions " + before + " -> " + broken + ". The validator found " +
                  rep.Errors.Count + " errors: " + err);
    }

    // ---------- 3) Graph + map side by side ----------

    [MenuItem("Tools/PCG/Graph + Map", false, 22)]
    public static void ExportGraphAndMap()
    {
        const int side = 430, pad = 18, headH = 86, footH = 84, capH = 24;

        var cfg = new GeneratorConfig { Mode = GenerationMode.MissionGraph };

        // Look for a map with a lock and key, at a readable size
        Dungeon d = null;
        for (ulong s = 1; s <= 40; s++)
        {
            Dungeon c = new DungeonGenerator(cfg).Generate(s);
            if (!c.Validation.IsValid || c.Mission == null) continue;

            bool hasLock = false;
            foreach (MissionEdge e in c.Mission.Edges) if (e.Kind == EdgeKind.Locked) hasLock = true;
            if (hasLock && c.Rooms.Count >= 9) { d = c; break; }
        }

        if (d == null) { Debug.LogWarning("[PCG] No suitable map found."); return; }

        Texture2D graph = MissionGraphTexture.Render(d.Mission, side, side);
        Texture2D map = DungeonMapTexture.Render(d.Snapshot("final"), d.Width, d.Height, side,
                                                 null, -1, false, true, true);

        int w = pad * 3 + side * 2;
        int h = headH + capH + side + footH + pad;
        var px = NewCanvas(w, h);

        int top = h - headH - capH - side;
        Blit(px, w, h, graph, pad, top);
        Blit(px, w, h, map, pad * 2 + side, top + (side - map.height) / 2);

        Text(px, w, h, "FIRST THE MISSION GRAPH", pad, top + side + 4, 2, Good, side);
        Text(px, w, h, "THEN THE MAP", pad * 2 + side, top + side + 4, 2, Good, side);

        Text(px, w, h, "MISSION GRAPH  ->  MAP", pad, h - 32, 3, Title, w - pad * 2);
        // Kept short so both lines have the same scale; a long line shrinks
        // automatically and looked uneven next to the other.
        Text(px, w, h, "THE STRUCTURE COMES FIRST, THEN IT IS LAID OUT AS A MAP.",
             pad, h - 54, 2, Sub, w - pad * 2);
        Text(px, w, h, "EACH NODE ON THE LEFT IS THE ROOM WITH THE SAME NUMBER.",
             pad, h - 74, 2, Sub, w - pad * 2);

        BlitLegend(px, w, h, pad, 10, w - pad * 2, 66);

        Object.DestroyImmediate(graph);
        Object.DestroyImmediate(map);
        Save(px, w, h, "graph_and_map.png");

        Debug.Log("[PCG] Graph + map: " + d.Rooms.Count + " rooms, seed " + d.Seed);
    }

    // ---------- 4) Bot report: 4 levels, 250 maps per level ----------

    [MenuItem("Tools/PCG/Bot Report (1000 maps)", false, 23)]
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
                    cancelled = EditorUtility.DisplayCancelableProgressBar("Bot is playing",
                        "Map " + (done + i) + " / " + levels * maps, (done + i) / (float)(levels * maps));
                    return !cancelled;
                }));
                reports[level].TargetCaught = cfg.TargetCaught(level);
            }
        }
        finally { EditorUtility.ClearProgressBar(); }
        if (cancelled) return;

        Directory.CreateDirectory(OutDir);
        string path = Path.Combine(OutDir, "bot-report.md");
        File.WriteAllText(path, BotReport.ToMarkdown(reports));
        Debug.Log("[PCG] Bot report: " + path + "\n" + BotReport.ToMarkdown(reports));
        EditorUtility.RevealInFinder(path);
    }

    /// <summary>The first corridor cell that splits the map in two when blocked; (-1,-1) if none.</summary>
    static Cell FindCutCorridor(Dungeon d, int before)
    {
        for (int x = 0; x < d.Width; x++)
            for (int y = 0; y < d.Height; y++)
            {
                if (d.Tiles[x, y] != Tile.Corridor) continue;

                d.Tiles[x, y] = Tile.Wall;
                int after;
                DungeonRegions.Compute(d, out after);
                d.Tiles[x, y] = Tile.Corridor;                  // undo

                if (after > before) return new Cell(x, y);
            }
        return new Cell(-1, -1);
    }

    // ---------- canvas ----------

    static Color32[] NewCanvas(int w, int h)
    {
        var px = new Color32[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = Bg;
        return px;
    }

    /// <summary>
    /// With maxWidth, the text shrinks until it fits. At a fixed scale, titles ran into the
    /// next panel and overlapped. Text length depends on measured numbers, so
    /// shortening it by hand was not enough.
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

    /// <summary>Draws the colour and shape legend at the bottom of the image.</summary>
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
        const int pad = 16, capH = 44, footH = 96;   // legend strip + caption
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

        Text(px, w, h, footer, pad, footH - 9, 2, Sub, w - pad * 2);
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

        Debug.Log("[PCG] Saved: " + Path.GetFullPath(path) + "  (" + w + "x" + h + ")");
        AssetDatabase.Refresh();
    }
}
