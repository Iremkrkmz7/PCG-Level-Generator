using UnityEngine;

/// <summary>
/// Zindanın görünüşünde kullanılan modeller. Yalnızca mesh + materyal tutar; collider ya da
/// script taşımaz, yani oyunun kurallarını etkilemez.
/// Tools/PCG/Zindan Gorunumunu Kur ile dolar. Model paketi projede yoksa alanlar boş kalır
/// ve oyun eski küp görünümüyle çalışmaya devam eder.
/// </summary>
public class DungeonTheme : ScriptableObject
{
    public const string ResourceName = "DungeonTheme";

    public Material material;
    [Tooltip("Top and outside of the walls: dark, so the rooms stand out")]
    public Material wallCore;

    [Header("Structure")]
    public Mesh floor;             // oda zemini
    public Mesh corridorFloor;     // boşsa oda zemini kullanılır
    public Mesh wall;
    public Mesh column;
    public Mesh doorway;
    public Mesh door;

    [Header("Gameplay objects")]
    public Mesh key;
    public Mesh chest;
    public Mesh exit;

    [Header("Decoration")]
    public Mesh torch;
    public Mesh carpet;
    public Mesh[] wallDecor;     // duvara asılanlar
    public Mesh[] cornerProps;   // oda köşesine konanlar

    [Header("Light")]
    public Color torchColor = new Color(1f, 0.62f, 0.28f);
    public float torchIntensity = 6f;
    public float torchRange = 6f;
    [Tooltip("Sun intensity while the theme is on, low enough for the torches to show")]
    public float sunIntensity = 0.9f;
    public Color sunColor = new Color(0.78f, 0.84f, 1f);
    public Color background = new Color(0.035f, 0.035f, 0.05f);

    /// <summary>Zindanı kurmaya yetecek kadar model var mı?</summary>
    public bool IsUsable { get { return material != null && floor != null && wall != null; } }
}
