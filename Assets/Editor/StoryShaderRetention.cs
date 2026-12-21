using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Story backgrounds create these built-in materials by name after loading bundles.
public sealed class StoryShaderRetention : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;
    public void OnPreprocessBuild(BuildReport report)
    {
        var settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset").First();
        var serialized = new SerializedObject(settings);
        var included = serialized.FindProperty("m_AlwaysIncludedShaders");
        foreach (string name in new[] { "Unlit/Texture", "Unlit/Transparent" })
        {
            var shader = Shader.Find(name);
            if (!shader) throw new InvalidOperationException("Missing Story background shader: " + name);
            bool found = false;
            for (int i = 0; i < included.arraySize; i++)
                if (included.GetArrayElementAtIndex(i).objectReferenceValue == shader) { found = true; break; }
            if (found) continue;
            included.InsertArrayElementAtIndex(included.arraySize);
            included.GetArrayElementAtIndex(included.arraySize - 1).objectReferenceValue = shader;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
    }
}
