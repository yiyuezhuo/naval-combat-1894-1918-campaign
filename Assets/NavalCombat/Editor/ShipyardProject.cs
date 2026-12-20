using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity.Editor
{
public static class ShipyardProject
{
    public const string ScenePath="Assets/NavalCombat/Scenes/ShipClassEditor.unity";
    [MenuItem("Naval Combat/Open Ship Class Editor")]
    public static void Open()
    {
        if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
        if(!File.Exists(ScenePath))Create();
        EditorSceneManager.OpenScene(ScenePath);
    }
    public static void Create()
    {
        if(UnityEngine.Application.isPlaying)throw new InvalidOperationException("Exit Play mode before creating the scene.");
        var previous=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
        var host=new GameObject("Ship Class Editor",typeof(UIDocument),typeof(ShipyardController));
        var doc=host.GetComponent<UIDocument>();
        doc.panelSettings=AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/NavalCombat/Settings/NavalPanel.asset");
        doc.visualTreeAsset=AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/NavalCombat/Runtime/Resources/Naval/Shipyard.uxml");
        EditorSceneManager.SaveScene(scene,ScenePath);
        EditorSceneManager.CloseScene(scene,true);
        UnityEngine.SceneManagement.SceneManager.SetActiveScene(previous);
        var scenes=EditorBuildSettings.scenes.ToList();
        foreach(var path in new[]{NavalProject.ScenePath,ScenePath})if(!scenes.Any(s=>s.path==path))scenes.Add(new EditorBuildSettingsScene(path,true));
        EditorBuildSettings.scenes=scenes.ToArray();
        AssetDatabase.SaveAssets();
    }
}
}
