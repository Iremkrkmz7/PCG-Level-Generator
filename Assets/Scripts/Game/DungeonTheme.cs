using UnityEngine;

/// <summary>
/// Models used for the look of the dungeon. Holds only meshes and materials, no colliders or
/// scripts, so it does not affect the rules of the game.
/// Filled by Tools/PCG/Set Up Dungeon Theme. Without the model pack the fields stay empty
/// and the game keeps working with plain cubes.
/// </summary>
public class DungeonTheme : ScriptableObject
{
    public const string ResourceName = "DungeonTheme";

    public Material material;
    [Tooltip("Top and outside of the walls: dark, so the rooms stand out")]
    public Material wallCore;

    [Header("Structure")]
    public Mesh floor;             // room floor
    public Mesh corridorFloor;     // if empty, the room floor is used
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
    public Mesh[] wallDecor;     // hung on walls
    public Mesh[] cornerProps;   // placed in room corners

    [Header("Light")]
    public Color torchColor = new Color(1f, 0.62f, 0.28f);
    public float torchIntensity = 6f;
    public float torchRange = 6f;
    [Tooltip("Sun intensity while the theme is on, low enough for the torches to show")]
    public float sunIntensity = 0.9f;
    public Color sunColor = new Color(0.78f, 0.84f, 1f);
    public Color background = new Color(0.035f, 0.035f, 0.05f);

    /// <summary>Are there enough models to build the dungeon?</summary>
    public bool IsUsable { get { return material != null && floor != null && wall != null; } }
}
