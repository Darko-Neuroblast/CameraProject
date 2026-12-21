using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HandHunt.EditorTools
{
  /// <summary>
  ///   Builds HandHunt's Space Scout scene from the scenes copied out of the Space Scout project: its game scene plus
  ///   the system objects its menu scene used to carry over (GameManager, Settings, GlobalTimer, SoundManager).
  ///   Components of the Neuroblast SDK that HandHunt doesn't include (InstanceGuardian, the audio settings page)
  ///   become missing scripts and are removed. Also adds the game's tags and puts the scene in the build.
  /// </summary>
  public static class SpaceScoutSetup
  {
    private const string Folder = "Assets/SpaceScout/Scenes";
    private const string GameScene = Folder + "/GameScene.unity";
    private const string MenuScene = Folder + "/MainMenu.unity";
    public const string ScenePath = Folder + "/" + SpaceScoutHost.SceneName + ".unity";
    private static readonly string[] SystemObjects = { "GameManager", "Settings", "GlobalTimer", "SoundManager" };
    private static readonly string[] Tags = { "enemy", "star", "shield", "gun", "fireball" };

    [MenuItem("HandHunt/Space Scout/Build Space Scout scene")]
    public static void BuildSceneMenu() => Debug.Log("[SpaceScoutSetup] " + BuildScene());

    public static string BuildScene()
    {
      for (var i = 0; i < SceneManager.sceneCount; i++)
        if (SceneManager.GetSceneAt(i).isDirty) return "ABORTED: an open scene has unsaved changes";
      AddTags();
      if (!File.Exists(GameScene) || !File.Exists(MenuScene))
      {
        AddToBuildSettings();
        return File.Exists(ScenePath) ? "already built: " + ScenePath : "ABORTED: the copied Space Scout scenes are missing";
      }

      var game = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
      var menu = EditorSceneManager.OpenScene(MenuScene, OpenSceneMode.Additive);
      var moved = new List<string>();
      foreach (var root in menu.GetRootGameObjects())
      {
        if (Array.IndexOf(SystemObjects, root.name) < 0) continue;
        SceneManager.MoveGameObjectToScene(root, game);
        moved.Add(root.name);
      }
      EditorSceneManager.CloseScene(menu, true);

      var removed = 0;
      foreach (var root in game.GetRootGameObjects())
      foreach (var t in root.GetComponentsInChildren<Transform>(true))
        removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);

      EditorSceneManager.MarkSceneDirty(game);
      if (!EditorSceneManager.SaveScene(game, ScenePath)) return "ABORTED: could not save " + ScenePath;
      AssetDatabase.DeleteAsset(GameScene);
      AssetDatabase.DeleteAsset(MenuScene);
      AddToBuildSettings();
      EditorSceneManager.OpenScene(ProjectSetup.ScenePath, OpenSceneMode.Single);
      return $"moved {string.Join(", ", moved)} from the menu scene; removed {removed} SDK-only components; saved {ScenePath}";
    }

    public static void AddTags()
    {
      var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
      var tags = tagManager.FindProperty("tags");
      foreach (var tag in Tags)
      {
        var exists = false;
        for (var i = 0; i < tags.arraySize; i++)
          if (tags.GetArrayElementAtIndex(i).stringValue == tag) exists = true;
        if (exists) continue;
        tags.InsertArrayElementAtIndex(tags.arraySize);
        tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
      }
      tagManager.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>HandHunt's main scene first, then Space Scout (loaded additively by name).</summary>
    public static void AddToBuildSettings()
    {
      var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ProjectSetup.ScenePath, true) };
      if (File.Exists(ScenePath)) scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
      EditorBuildSettings.scenes = scenes.ToArray();
    }
  }
}
