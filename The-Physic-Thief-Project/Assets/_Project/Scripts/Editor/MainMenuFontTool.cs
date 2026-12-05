using System.Reflection;
using PhysicsThief.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>
/// Tools > Main Menu > Apply BBH Bogle Font
///
/// 1. Creates a TextMeshPro font asset from Fonts/BBHBogle-Regular.ttf (once).
/// 2. Puts it on the START / OPTIONS / QUIT labels in the open MainMenu scene
///    (every object with a MainMenuButtonStyle component).
/// Visual only. Save the scene afterwards (Cmd/Ctrl + S).
/// </summary>
public static class MainMenuFontTool
{
    const string TtfPath   = "Assets/_Project/Art/Fonts/BBHBogle-Regular.ttf";
    const string AssetPath = "Assets/_Project/Art/Fonts/BBHBogle SDF.asset";
    const float  FontSize  = 46f;

    [MenuItem("Tools/Main Menu/Apply BBH Bogle Font")]
    static void Apply()
    {
        TMP_FontAsset fontAsset = GetOrCreateFontAsset();
        if (fontAsset == null) return;

        var styles = Object.FindObjectsByType<MainMenuButtonStyle>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (styles.Length == 0)
        {
            EditorUtility.DisplayDialog("Main Menu Font",
                "Open the MainMenu scene first, then run this again.", "OK");
            return;
        }

        var labelField = typeof(MainMenuButtonStyle).GetField("label", BindingFlags.NonPublic | BindingFlags.Instance);
        int count = 0;
        foreach (var style in styles)
        {
            var label = labelField?.GetValue(style) as TMP_Text;
            if (label == null) continue;

            Undo.RecordObject(label, "Apply BBH Bogle Font");
            label.font      = fontAsset;
            label.fontStyle = FontStyles.Normal;   // the font itself is already heavy
            label.fontSize  = FontSize;
            label.characterSpacing = 2f;
            EditorUtility.SetDirty(label);
            EditorSceneManager.MarkSceneDirty(label.gameObject.scene);
            count++;
        }

        Debug.Log($"[MainMenuFontTool] BBH Bogle applied to {count} button label(s). Save the scene (Cmd/Ctrl + S).");
    }

    static TMP_FontAsset GetOrCreateFontAsset()
    {
        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetPath);
        if (existing != null) return existing;

        var font = AssetDatabase.LoadAssetAtPath<Font>(TtfPath);
        if (font == null)
        {
            EditorUtility.DisplayDialog("Main Menu Font", "Font file not found:\n" + TtfPath, "OK");
            return null;
        }

        var fontAsset = TMP_FontAsset.CreateFontAsset(
            font, 72, 7, GlyphRenderMode.SDFAA, 1024, 1024,
            AtlasPopulationMode.Dynamic, true);
        if (fontAsset == null)
        {
            Debug.LogError("[MainMenuFontTool] Could not create the TMP font asset.");
            return null;
        }

        fontAsset.name = "BBHBogle SDF";
        AssetDatabase.CreateAsset(fontAsset, AssetPath);

        // Store atlas texture + material inside the font asset so it survives reloads.
        foreach (var tex in fontAsset.atlasTextures)
        {
            if (tex == null) continue;
            tex.name = "BBHBogle SDF Atlas";
            AssetDatabase.AddObjectToAsset(tex, fontAsset);
        }
        if (fontAsset.material != null)
        {
            fontAsset.material.name = "BBHBogle SDF Material";
            AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
        }

        // Pre-fill the atlas with basic Latin so the menu text is ready immediately.
        fontAsset.TryAddCharacters(" !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~");

        EditorUtility.SetDirty(fontAsset);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(AssetPath);
        return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetPath);
    }
}
