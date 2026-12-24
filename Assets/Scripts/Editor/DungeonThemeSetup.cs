using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Links the models in DungeonAssetPack to DungeonTheme. Does not touch the scene or the pack;
/// can be run again, and keeps light settings changed by hand.
/// </summary>
public static class DungeonThemeSetup
{
    const string Fbx = "Assets/DungeonAssetPack/Mesh/Dungeon.fbx";
    const string Texture = "Assets/DungeonAssetPack/Texture/DungeonTexture.png";
    const string MaterialPath = "Assets/Materials/M_DungeonPack.mat";
    const string WallCorePath = "Assets/Materials/M_DungeonWallCore.mat";
    const string ThemePath = "Assets/Resources/" + DungeonTheme.ResourceName + ".asset";

    [MenuItem("Tools/PCG/Set Up Dungeon Theme", false, 40)]
    public static void Setup()
    {
        var meshes = new Dictionary<string, Mesh>();
        foreach (Mesh m in AssetDatabase.LoadAllAssetsAtPath(Fbx).OfType<Mesh>()) meshes[m.name] = m;
        if (meshes.Count == 0) { Debug.LogError("[PCG] Model pack not found: " + Fbx); return; }

        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        var theme = AssetDatabase.LoadAssetAtPath<DungeonTheme>(ThemePath);
        if (theme == null)
        {
            theme = ScriptableObject.CreateInstance<DungeonTheme>();
            AssetDatabase.CreateAsset(theme, ThemePath);
        }

        theme.material = PackMaterial();
        theme.wallCore = WallCoreMaterial();
        theme.floor = Get(meshes, "Flat_Floor");
        theme.corridorFloor = Get(meshes, "Tyled_Floor");
        theme.wall = Get(meshes, "Tyled_Wall");
        theme.column = Get(meshes, "Column");
        theme.doorway = Get(meshes, "Tyled_Doorway");
        theme.door = Get(meshes, "Wooden_Door");
        theme.key = Get(meshes, "Big_Key");
        theme.chest = Get(meshes, "Chest");
        theme.exit = Get(meshes, "Hatch");
        theme.torch = Get(meshes, "Torch");
        theme.carpet = Get(meshes, "Square_Carpet");
        theme.wallDecor = All(meshes, "Banner", "Decorative_Shield");
        theme.cornerProps = All(meshes, "Barrel", "Box", "Opened_Box", "Vase", "Large_Vase", "Wooden_Bucket", "Little_Cauldron");

        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();
        Debug.Log("[PCG] Dungeon theme ready (" + meshes.Count + " models). Press G in Play mode for the plain view.");
    }

    static Mesh[] All(Dictionary<string, Mesh> meshes, params string[] names)
    {
        return names.Select(n => Get(meshes, n)).Where(m => m != null).ToArray();
    }

    static Mesh Get(Dictionary<string, Mesh> meshes, string name)
    {
        Mesh m;
        if (!meshes.TryGetValue(name, out m)) Debug.LogWarning("[PCG] Model missing from the pack: " + name);
        return m;
    }

    static Material WallCoreMaterial()
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(WallCorePath);
        if (m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", new Color(0.09f, 0.09f, 0.11f));
        m.SetFloat("_Smoothness", 0f);
        AssetDatabase.CreateAsset(m, WallCorePath);
        return m;
    }

    static Material PackMaterial()
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { enableInstancing = true };
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Texture));
        m.SetFloat("_Smoothness", 0.1f);
        AssetDatabase.CreateAsset(m, MaterialPath);
        return m;
    }
}
