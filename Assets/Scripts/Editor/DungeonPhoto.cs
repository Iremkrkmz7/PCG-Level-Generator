using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Oynanan zindanın resmini Screenshots klasörüne çeker: biri oyuncunun gördüğü açı,
/// biri bütün harita, biri de aynı haritanın sade (küp) hâli. Play sırasında çalışır;
/// README görselleri için.
/// </summary>
public static class DungeonPhoto
{
    const string Menu = "Tools/PCG/Zindanin Resmini Cek (Play sirasinda)";
    const int Width = 1600, Height = 900;

    [MenuItem(Menu, true)]
    static bool CanTake() { return Application.isPlaying; }

    [MenuItem(Menu, false, 41)]
    static void Take()
    {
        var builder = Object.FindFirstObjectByType<DungeonBuilder>();
        Camera cam = Camera.main;
        if (builder == null || builder.Current == null || cam == null) { Debug.LogWarning("[PCG] Çekilecek zindan yok."); return; }

        Transform t = cam.transform;
        Vector3 oldPos = t.position;
        Quaternion oldRot = t.rotation;
        float oldFar = cam.farClipPlane;

        Save(cam, "zindan-oyun.png");

        cam.farClipPlane = 500f;
        cam.aspect = (float)Width / Height;
        FrameWholeMap(cam, builder);
        Save(cam, "zindan-harita.png");

        var dresser = builder.GetComponent<DungeonDresser>();
        if (dresser != null && dresser.IsThemed)
        {
            dresser.SetThemed(false);
            Save(cam, "zindan-harita-sade.png");
            dresser.SetThemed(true);
        }
        cam.ResetAspect();

        t.position = oldPos;
        t.rotation = oldRot;
        cam.farClipPlane = oldFar;
    }

    /// <summary>Kamerayı, dolu hücrelerin tamamı kareye sığana kadar geri çeker.</summary>
    static void FrameWholeMap(Camera cam, DungeonBuilder builder)
    {
        var d = builder.Current;
        int x0 = d.Width, y0 = d.Height, x1 = 0, y1 = 0;
        for (int x = 0; x < d.Width; x++)
            for (int y = 0; y < d.Height; y++)
            {
                if (d.Tiles[x, y] == PCG.Core.Tile.Empty) continue;
                x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); y0 = Mathf.Min(y0, y); y1 = Mathf.Max(y1, y);
            }
        var corners = new[] { builder.CellToWorld(x0, y0, 0f), builder.CellToWorld(x1, y0, 0f), builder.CellToWorld(x0, y1, 0f), builder.CellToWorld(x1, y1, 0f) };
        Vector3 middle = (corners[0] + corners[3]) * 0.5f;

        cam.transform.rotation = Quaternion.Euler(65f, 0f, 0f);
        for (float distance = 15f; distance < 300f; distance += 1f)
        {
            cam.transform.position = middle - cam.transform.forward * distance;
            // Perspektifte yakın kenar aşağı taşar: haritayı karenin ortasına kaydır
            float low = cam.WorldToViewportPoint(corners[0]).y, high = cam.WorldToViewportPoint(corners[3]).y;
            float viewHeight = 2f * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            cam.transform.position += cam.transform.up * ((low + high) * 0.5f - 0.5f) * viewHeight;

            bool fits = true;
            foreach (var c in corners)
            {
                Vector3 v = cam.WorldToViewportPoint(c);
                if (v.z <= 0f || v.x < 0.04f || v.x > 0.96f || v.y < 0.04f || v.y > 0.96f) { fits = false; break; }
            }
            if (fits) return;
        }
    }

    static void Save(Camera cam, string file)
    {
        var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        RenderTexture oldTarget = cam.targetTexture, oldActive = RenderTexture.active;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
        cam.targetTexture = oldTarget;
        RenderTexture.active = oldActive;

        Directory.CreateDirectory("Screenshots");
        File.WriteAllBytes("Screenshots/" + file, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);
        Debug.Log("[PCG] Resim yazıldı: Screenshots/" + file);
    }
}
