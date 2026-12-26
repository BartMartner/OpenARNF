using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

[CustomEditor(typeof(CityBackgroundGenerator))]
public class SurfaceCityBackgroundGeneratorEditor : Editor
{
    public override void OnInspectorGUI()
    {
        base.OnInspectorGUI();

        var generator = target as CityBackgroundGenerator;

        if (GUILayout.Button("Generate Background"))
        {
            generator.GenerateBackground();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }
    }
}
