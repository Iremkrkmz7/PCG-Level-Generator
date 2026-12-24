using PCG.Core;
using UnityEngine;

/// <summary>
/// Draws one pipeline step on a texture as a 2D top view.
///
/// Why a texture: the same code serves both the runtime step viewer and the PNG
/// export (gallery and validation images).
/// GL/LineRenderer would also need a screen capture.
///
/// Grid and texture point the same way: y=0 is at the bottom in both, so nothing is flipped.
/// </summary>
public static class DungeonMapTexture
{
    static readonly Color32 Bg = new Color32(18, 20, 26, 255);
    static readonly Color32 FloorCol = new Color32(126, 124, 116, 255);
    static readonly Color32 CorridorCol = new Color32(92, 92, 100, 255);
    static readonly Color32 WallCol = new Color32(46, 49, 58, 255);

    static readonly Color32 CandidateCol = new Color32(225, 228, 235, 150);  // Delaunay: thin, faint
    static readonly Color32 MstCol = new Color32(70, 205, 120, 255);         // MST: thick green
    static readonly Color32 LoopCol = new Color32(235, 150, 40, 255);        // loop: orange

    static readonly Color32 StartCol = new Color32(70, 230, 110, 255);
    static readonly Color32 BossCol = new Color32(235, 70, 70, 255);
    static readonly Color32 TreasureCol = new Color32(240, 205, 60, 255);

    // Marks must be DISTINCT: red used to mean three things (Boss room, door, enemy),
    // yellow two (treasure, reward) and green two (Start, exit).
    // Nobody could tell whether a red cell was a door or an enemy.
    // Four colours are enough; SHAPE makes the difference. Nine separate colours made the
    // map messy, and it was hard to remember which dot was what.
    //   square   = room marker (start, boss, treasure)
    //   circle   = something to pick up (key, reward)
    //   triangle = enemy
    //   bar      = door (blocks the way)
    //   ring     = exit
    //   plus     = you
    static readonly Color32 EnemyCol = new Color32(235, 75, 75, 255);      // red
    static readonly Color32 RewardCol = new Color32(240, 205, 60, 255);    // yellow
    static readonly Color32 ExitCol = new Color32(70, 230, 110, 255);      // green
    static readonly Color32 KeyCol = new Color32(90, 170, 245, 255);       // blue
    static readonly Color32 DoorCol = new Color32(90, 170, 245, 255);      // blue (pairs with the key)

    /// <summary>
    /// Draws the step on a new texture. The caller must Destroy the old one.
    /// targetPixels: approximate size of the longer side in pixels.
    /// </summary>
    public static Texture2D Render(DungeonStep step, int gridW, int gridH, int targetPixels)
    {
        return Render(step, gridW, gridH, targetPixels, null, -1);
    }

    /// <summary>
    /// Drawing with a region layer.
    ///   regions == null      : normal view
    ///   focusRegion &lt; 0    : each region in its own colour (region view)
    ///   focusRegion &gt;= 0   : that region normal, cut-off parts red (validation demo)
    /// </summary>
    public static Texture2D Render(DungeonStep step, int gridW, int gridH, int targetPixels,
                                   int[,] regions, int focusRegion)
    {
        return Render(step, gridW, gridH, targetPixels, regions, focusRegion, true, false);
    }

    /// <summary>
    /// showGraph: Delaunay/MST/loop lines. On in the step viewer, where the graph is the
    ///   subject; off in exported gallery and demo images, where the finished dungeon is
    ///   the subject and the lines made the map unreadable.
    /// crop: drops empty borders. Maps cover about 19% of the grid, so most of the frame was
    ///   black; cropping fits a much larger dungeon into the same number of pixels.
    /// </summary>
    public static Texture2D Render(DungeonStep step, int gridW, int gridH, int targetPixels,
                                   int[,] regions, int focusRegion, bool showGraph, bool crop)
    {
        return Render(step, gridW, gridH, targetPixels, regions, focusRegion, showGraph, crop, false);
    }

    /// <summary>
    /// showRoomIds: writes the mission graph node number in the middle of each room.
    /// This is the point of the "graph ↔ map" image: node 5 on the left, room 5 on the right.
    /// </summary>
    public static Texture2D Render(DungeonStep step, int gridW, int gridH, int targetPixels,
                                   int[,] regions, int focusRegion, bool showGraph, bool crop,
                                   bool showRoomIds)
    {
        int cx0 = 0, cy0 = 0, cw = gridW, ch = gridH;
        if (crop) Bounds(step, gridW, gridH, out cx0, out cy0, out cw, out ch);

        // Scale follows the cropped area, drawing uses the full grid: helpers keep their
        // coordinate maths, and cropping is a pixel copy at the very end.
        int scale = Mathf.Max(2, targetPixels / Mathf.Max(cw, ch));
        int w = gridW * scale, h = gridH * scale;

        var px = new Color32[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = Bg;

        // Room rectangles first: rooms are already carved in step 1, but if a step with
        // empty Tiles is ever added, room shapes should still show.
        DrawRoomRects(px, w, step, gridW, gridH, scale);
        DrawTiles(px, w, step, gridW, gridH, scale);
        if (regions != null) DrawRegions(px, w, step, gridW, gridH, scale, regions, focusRegion);

        // Order matters: candidates at the bottom, MST above, loops on top
        if (showGraph)
        {
            DrawEdges(px, w, h, step.Candidate, step, scale, CandidateCol, 1);
            DrawEdges(px, w, h, step.Mst, step, scale, MstCol, 2);
            DrawEdges(px, w, h, step.Loop, step, scale, LoopCol, 2);
        }

        // Room markers FIRST: the exit and the Boss marker share a cell, and the red
        // square used to cover the green ring and hide the exit.
        DrawRoomMarkers(px, w, h, step, scale);
        DrawSpawns(px, w, h, step, scale);
        if (showRoomIds) DrawRoomIds(px, w, h, step, scale);

        if (crop) { px = Crop(px, w, h, cx0 * scale, cy0 * scale, cw * scale, ch * scale); w = cw * scale; h = ch * scale; }

        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;      // keep cells sharp, not blurred
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    /// <summary>Box around the filled cells (with a margin of 1 cell).</summary>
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

        if (maxX < 0) { x0 = 0; y0 = 0; w = gw; h = gh; return; }   // no filled cells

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
    /// Legend placed under the map. The map must be readable on its own:
    /// nobody should have to know beforehand which dot is a key and which cell is a door.
    /// </summary>
    public static Texture2D RenderLegend(int width, int height)
    {
        var px = new Color32[width * height];
        for (int i = 0; i < px.Length; i++) px[i] = Bg;

        string[] labels = { "START", "BOSS ROOM", "EXIT",
                            "KEY",   "DOOR",       "TREASURE",
                            "ENEMY",    "REWARD",       "YOU" };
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
                case "ENEMY": Triangle(px, width, height, gx, gy, gr, colors[i]); break;
                case "DOOR": Bar(px, width, height, gx, gy, gr, colors[i]); break;
                case "EXIT": Ring(px, width, height, gx, gy, gr, colors[i]); break;
                case "KEY":
                case "REWARD": Disc(px, width, height, gx, gy, gr, colors[i]); break;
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
                    // A door is filled with the corridor colour so the way looks unbroken. The door
                    // itself is drawn as a mark, like everything else.
                    case Tile.Door: c = CorridorCol; break;
                    default: continue;
                }
                FillCell(px, w, gx, gy, scale, c);
            }
    }

    static readonly Color32 BrokenCol = new Color32(205, 55, 55, 255);   // cut-off part

    static void DrawRegions(Color32[] px, int w, DungeonStep step, int gw, int gh, int scale,
                            int[,] regions, int focusRegion)
    {
        for (int gx = 0; gx < gw; gx++)
            for (int gy = 0; gy < gh; gy++)
            {
                int id = regions[gx, gy];
                if (id < 0) continue;                       // not walkable

                if (focusRegion >= 0)
                {
                    if (id == focusRegion) continue;        // leave the main region as it is
                    FillCell(px, w, gx, gy, scale, BrokenCol);
                }
                else FillCell(px, w, gx, gy, scale, RegionColor(id));
            }
    }

    /// <summary>A distinct colour per region: hues step by the golden ratio, so neighbours do not look alike.</summary>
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

    /// <summary>Room numbers: the same as the node numbers in the graph.</summary>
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
                default: Disc(px, w, h, mx, my, mr, c); break;      // key, reward
            }
        }
    }

    static int Mid(int gridCoord, int scale) { return gridCoord * scale + scale / 2; }

    /// <summary>All marks are the same size; shape makes the difference.</summary>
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

    /// <summary>Hollow square: exit.</summary>
    static void Ring(Color32[] px, int w, int h, int cx, int cy, int r, Color32 c)
    {
        for (int x = cx - r; x <= cx + r; x++)
            for (int y = cy - r; y <= cy + r; y++)
            {
                bool edge = x <= cx - r + 1 || x >= cx + r - 1 || y <= cy - r + 1 || y >= cy + r - 1;
                if (edge) Put(px, w, h, x, y, c);
            }
    }

    /// <summary>Triangle pointing up: enemy.</summary>
    static void Triangle(Color32[] px, int w, int h, int cx, int cy, int r, Color32 c)
    {
        for (int row = 0; row <= 2 * r; row++)
        {
            int half = (2 * r - row) / 2;
            int y = cy - r + row;
            for (int x = cx - half; x <= cx + half; x++) Put(px, w, h, x, y, c);
        }
    }

    /// <summary>Short bar across the way: door.</summary>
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

    /// <summary>Bresenham; a small square is stamped at each point for thickness.</summary>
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
                // Blend faint colours on top, so candidate edges do not hide the floor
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
