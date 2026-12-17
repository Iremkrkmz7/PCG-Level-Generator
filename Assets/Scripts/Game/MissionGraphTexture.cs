using System.Collections.Generic;
using PCG.Core;
using UnityEngine;

/// <summary>
/// Görev grafını doku üzerine çizer. Harita çizici (DungeonMapTexture) ile aynı
/// yaklaşım: piksel piksel, böylece hem panelde gösterilebiliyor hem PNG olarak
/// dışa aktarılabiliyor (Aşama 2.5'teki "graf ↔ harita yan yana" ekranı).
///
/// Yerleşim: Start'tan BFS derinliği sütunu, aynı sütundaki sıra satırı belirler.
/// Graf küçük (ortalama 10 düğüm) olduğu için bu kadarı yeterli; kuvvet tabanlı
/// yerleşime gerek yok.
/// </summary>
public static class MissionGraphTexture
{
    static readonly Color32 Bg = new Color32(18, 20, 26, 255);
    static readonly Color32 EdgeCol = new Color32(120, 126, 140, 255);
    static readonly Color32 LockedCol = new Color32(230, 80, 80, 255);
    static readonly Color32 ShortcutCol = new Color32(235, 150, 40, 255);
    static readonly Color32 Label = new Color32(230, 234, 242, 255);

    static Color32 NodeColor(NodeKind k)
    {
        switch (k)
        {
            case NodeKind.Start: return new Color32(70, 230, 110, 255);
            case NodeKind.Boss: return new Color32(235, 70, 70, 255);
            case NodeKind.Key: return new Color32(90, 170, 245, 255);
            case NodeKind.Treasure: return new Color32(240, 205, 60, 255);
            default: return new Color32(130, 132, 142, 255);     // Combat
        }
    }

    public static Texture2D Render(MissionGraph g, int width, int height)
    {
        return Render(g, width, height, -1);
    }

    /// <summary>highlight: oyuncunun bulunduğu düğüm; beyaz halkayla işaretlenir.</summary>
    public static Texture2D Render(MissionGraph g, int width, int height, int highlight)
    {
        var px = new Color32[width * height];
        for (int i = 0; i < px.Length; i++) px[i] = Bg;

        Vector2Int[] pos = Layout(g, width, height);
        const int r = 8;

        // Kenarlar önce: düğümlerin altında kalsınlar
        foreach (MissionEdge e in g.Edges)
        {
            Color32 c = e.Kind == EdgeKind.Locked ? LockedCol
                      : e.Kind == EdgeKind.Shortcut ? ShortcutCol : EdgeCol;
            int thick = e.Kind == EdgeKind.Normal ? 1 : 2;
            Line(px, width, height, pos[e.From].x, pos[e.From].y, pos[e.To].x, pos[e.To].y, c, thick);
        }

        for (int i = 0; i < g.Nodes.Count; i++)
        {
            // Oyuncunun odası: dairenin etrafına beyaz halka
            if (i == highlight)
            {
                Disc(px, width, height, pos[i].x, pos[i].y, r + 4, new Color32(255, 255, 255, 255));
                Disc(px, width, height, pos[i].x, pos[i].y, r + 2, Bg);
            }
            Disc(px, width, height, pos[i].x, pos[i].y, r, NodeColor(g.Nodes[i].Kind));

            // Düğüm numarası: ASCII çıktıyla eşleştirebilmek için
            string id = i.ToString();
            int tw = PixelFont.Width(id, 1);
            PixelFont.Draw(id, pos[i].x - tw / 2, pos[i].y - 3, 1, delegate (int x, int y)
            {
                if (x < 0 || y < 0 || x >= width || y >= height) return;
                px[y * width + x] = Label;
            });
        }

        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    /// <summary>Start'tan BFS derinliği → sütun; sütun içindeki sıra → satır.</summary>
    static Vector2Int[] Layout(MissionGraph g, int w, int h)
    {
        int n = g.Nodes.Count;
        var depth = new int[n];
        for (int i = 0; i < n; i++) depth[i] = -1;

        var q = new Queue<int>();
        if (g.StartId >= 0) { depth[g.StartId] = 0; q.Enqueue(g.StartId); }

        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            foreach (MissionEdge e in g.Edges)
            {
                int next = e.From == cur ? e.To : (e.To == cur ? e.From : -1);
                if (next < 0 || depth[next] >= 0) continue;
                depth[next] = depth[cur] + 1;
                q.Enqueue(next);
            }
        }

        int maxDepth = 0;
        for (int i = 0; i < n; i++) { if (depth[i] < 0) depth[i] = 0; if (depth[i] > maxDepth) maxDepth = depth[i]; }

        // Sütun içindeki sıra: düğümü, önceki sütundaki komşularının ortalama satırına
        // yakın yere koy (barycenter). Sıra rastgele bırakılınca komşular farklı
        // yüksekliklere düşüyor ve kenarlar birbirini kesiyordu.
        var rowOf = new int[n];
        var usedRows = new int[maxDepth + 1];
        int maxRow = 0;

        for (int d = 0; d <= maxDepth; d++)
        {
            var inDepth = new List<int>();
            for (int i = 0; i < n; i++) if (depth[i] == d) inDepth.Add(i);

            var score = new Dictionary<int, float>();
            foreach (int i in inDepth)
            {
                float sum = 0f; int count = 0;
                foreach (MissionEdge e in g.Edges)
                {
                    int other = e.From == i ? e.To : (e.To == i ? e.From : -1);
                    if (other < 0 || depth[other] != d - 1) continue;
                    sum += rowOf[other]; count++;
                }
                score[i] = count > 0 ? sum / count : float.MaxValue;   // bağsızlar sona
            }

            inDepth.Sort(delegate (int a, int b)
            {
                int c = score[a].CompareTo(score[b]);
                return c != 0 ? c : a.CompareTo(b);        // eşitlikte id: determinizm
            });

            for (int k = 0; k < inDepth.Count; k++)
            {
                rowOf[inDepth[k]] = k;
                if (k > maxRow) maxRow = k;
            }
            usedRows[d] = inDepth.Count;
        }

        const int margin = 20;
        float colStep = maxDepth > 0 ? (w - margin * 2f) / maxDepth : 0f;
        float rowStep = maxRow > 0 ? (h - margin * 2f) / maxRow : 0f;
        if (rowStep > 0f && rowStep < 22f) rowStep = 22f;      // daireler birbirine değmesin

        var pos = new Vector2Int[n];
        for (int i = 0; i < n; i++)
        {
            int x = margin + Mathf.RoundToInt(depth[i] * colStep);
            // Sütunda tek düğüm varsa ortala; birden fazlaysa yukarıdan aşağı yay
            int y = usedRows[depth[i]] == 1
                  ? h / 2
                  : margin + Mathf.RoundToInt(rowOf[i] * rowStep);
            pos[i] = new Vector2Int(x, y);
        }
        return pos;
    }

    // ---------- çizim yardımcıları ----------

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

    static void Line(Color32[] px, int w, int h, int x0, int y0, int x1, int y1, Color32 c, int t)
    {
        int dx = Mathf.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
        int dy = -Mathf.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
        int err = dx + dy;

        while (true)
        {
            for (int ox = -t; ox <= t; ox++)
                for (int oy = -t; oy <= t; oy++)
                {
                    int x = x0 + ox, y = y0 + oy;
                    if (x < 0 || y < 0 || x >= w || y >= h) continue;
                    px[y * w + x] = c;
                }

            if (x0 == x1 && y0 == y1) break;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
        }
    }
}
