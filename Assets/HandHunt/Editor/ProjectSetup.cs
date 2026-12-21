using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HandHunt.EditorTools
{
  /// <summary>
  ///   Recreates the scene and project settings from code, so the setup is reproducible and reviewable.
  ///   Batch mode: Unity.exe -batchmode -quit -projectPath . -buildTarget Android -executeMethod HandHunt.EditorTools.ProjectSetup.SetupAll
  /// </summary>
  public static class ProjectSetup
  {
    public const string ScenePath = "Assets/HandHunt/Scenes/Main.unity";
    public const string ApkPath = "Builds/HandHunt.apk";
    private const string PipelinePath = "Assets/HandHunt/Settings/HandHuntURP.asset";
    private const string GlobalSettingsPath = "Assets/HandHunt/Settings/HandHuntURPGlobalSettings.asset";
    private const string SpriteMaterialPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";

    [MenuItem("HandHunt/Setup Everything (scene + Android settings)")]
    public static void SetupAll()
    {
      ApplyRenderPipeline();
      ApplyAndroidSettings();
      CreateScene();
      AssetDatabase.SaveAssets();
    }

    /// <summary>URP with the 2D renderer, trimmed for a sprite game: no HDR, MSAA, lights, shadows or post-processing.</summary>
    [MenuItem("HandHunt/Apply URP")]
    public static void ApplyRenderPipeline()
    {
      var pipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(PipelinePath);
      if (pipeline == null)
      {
        Debug.LogError("[HandHunt] Missing " + PipelinePath);
        return;
      }
      GraphicsSettings.renderPipelineAsset = pipeline;
      var globalSettings = AssetDatabase.LoadAssetAtPath<RenderPipelineGlobalSettings>(GlobalSettingsPath);
      if (globalSettings != null) GraphicsSettings.RegisterRenderPipelineSettings<UniversalRenderPipeline>(globalSettings);
      var current = QualitySettings.GetQualityLevel();
      for (var i = 0; i < QualitySettings.names.Length; i++)
      {
        QualitySettings.SetQualityLevel(i, false);
        QualitySettings.renderPipeline = null; // every level uses the project-wide pipeline
      }
      QualitySettings.SetQualityLevel(current, false);
      Debug.Log("[HandHunt] URP applied");
    }

    [MenuItem("HandHunt/Rebuild Main Scene")]
    public static void CreateScene()
    {
      var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

      var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
      cameraGo.transform.position = new Vector3(0f, 0f, -10f);
      var camera = cameraGo.AddComponent<Camera>();
      camera.orthographic = true;
      camera.orthographicSize = 5f;
      camera.clearFlags = CameraClearFlags.SolidColor;
      camera.backgroundColor = new Color(0.13f, 0.16f, 0.24f);
      camera.nearClipPlane = 0.3f;
      camera.farClipPlane = 50f;
      camera.useOcclusionCulling = false;
      camera.allowMSAA = false;
      camera.allowHDR = false;
      var urpCamera = cameraGo.AddComponent<UniversalAdditionalCameraData>();
      urpCamera.renderPostProcessing = false;
      urpCamera.antialiasing = AntialiasingMode.None;
      urpCamera.renderShadows = false;
      urpCamera.requiresColorOption = CameraOverrideOption.Off;
      urpCamera.requiresDepthOption = CameraOverrideOption.Off;
      urpCamera.stopNaN = false;
      urpCamera.dithering = false;

      var root = new GameObject("HandHunt");
      var trackerGo = Child(root, "Hand Tracking");
      var tracker = trackerGo.AddComponent<HandTracker>();
      var input = trackerGo.AddComponent<HandInput>();
      var birds = Child(root, "Bird Game").AddComponent<BirdGame>();
      var fingers = Child(root, "Finger Sequence").AddComponent<FingerSequence>();
      var app = root.AddComponent<App>();

      Assign(input, "tracker", tracker);
      Assign(birds, "input", input);
      Assign(fingers, "input", input);
      Assign(app, "tracker", tracker);
      Assign(app, "input", input);
      Assign(app, "birdGame", birds);
      Assign(app, "fingerSequence", fingers);
      Assign(app, "spriteMaterial", AssetDatabase.LoadAssetAtPath<Material>(SpriteMaterialPath));
      birds.gameObject.SetActive(false);
      fingers.gameObject.SetActive(false);

      System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ScenePath));
      EditorSceneManager.SaveScene(scene, ScenePath);
      SpaceScoutSetup.AddToBuildSettings(); // main scene, plus Space Scout when it has been built
      Debug.Log("[HandHunt] Scene written to " + ScenePath);
    }

    [MenuItem("HandHunt/Apply Android Settings")]
    public static void ApplyAndroidSettings()
    {
      PlayerSettings.companyName = "Neuroblast";
      PlayerSettings.productName = "HandHunt";
      PlayerSettings.bundleVersion = "1.0.0";
      PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.neuroblast.handhunt");

      // MediaPipe's Android library is arm64 only.
      PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
      PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
      PlayerSettings.SetIl2CppCompilerConfiguration(BuildTargetGroup.Android, Il2CppCompilerConfiguration.Release);
      PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Low);
      PlayerSettings.stripEngineCode = true;
      PlayerSettings.allowUnsafeCode = true; // camera frames are read back straight into native buffers
      PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel22;
      PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
      PlayerSettings.Android.forceInternetPermission = false;

      // GLES3 only: MediaPipe's GPU inference shares Unity's GL context, which needs OpenGL ES.
      PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
      PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
      PlayerSettings.colorSpace = ColorSpace.Gamma;
      PlayerSettings.gpuSkinning = false;
      PlayerSettings.MTRendering = true;

      // Per-frame consistency: even frame pacing (Android Frame Pacing library), incremental GC so a
      // collection never lands as one long pause, and no extra full-screen blit when it isn't needed.
      PlayerSettings.Android.optimizedFramePacing = true;
      PlayerSettings.gcIncremental = true;
      PlayerSettings.Android.blitType = AndroidBlitType.Auto;

      PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
      PlayerSettings.allowedAutorotateToLandscapeLeft = true;
      PlayerSettings.allowedAutorotateToLandscapeRight = true;
      PlayerSettings.allowedAutorotateToPortrait = false;
      PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
      PlayerSettings.Android.renderOutsideSafeArea = false;

      EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
      EditorUserBuildSettings.buildAppBundle = false;
      EditorUserBuildSettings.development = false;

      // Lean quality: no shadows, anti-aliasing or extra lights in a 2D sprite game.
      for (var i = 0; i < QualitySettings.names.Length; i++)
      {
        QualitySettings.SetQualityLevel(i, false);
        QualitySettings.shadows = UnityEngine.ShadowQuality.Disable;
        QualitySettings.antiAliasing = 0;
        QualitySettings.pixelLightCount = 0;
        QualitySettings.vSyncCount = 0;
      }

      AssetDatabase.SaveAssets();
      Debug.Log("[HandHunt] Android player settings applied");
    }

    [MenuItem("HandHunt/Build Android APK")]
    public static void BuildApk()
    {
      if (!EditorBuildSettings.scenes.Any(s => s.enabled)) CreateScene();
      var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
      {
        scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
        locationPathName = ApkPath,
        target = BuildTarget.Android,
        targetGroup = BuildTargetGroup.Android,
        options = BuildOptions.None,
      });
      var summary = report.summary;
      Debug.Log($"[HandHunt] Build {summary.result}: {summary.outputPath} ({summary.totalSize / (1024f * 1024f):0.0} MB, {summary.totalErrors} errors)");
      if (Application.isBatchMode && summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
    }

    /// <summary>Batch mode entry point: settings + scene + APK.</summary>
    public static void SetupAndBuild()
    {
      SetupAll();
      BuildApk();
    }

    private static GameObject Child(GameObject parent, string name)
    {
      var go = new GameObject(name);
      go.transform.SetParent(parent.transform, false);
      return go;
    }

    private static void Assign(Object target, string field, Object value)
    {
      var so = new SerializedObject(target);
      var property = so.FindProperty(field);
      if (property == null)
      {
        Debug.LogError($"[HandHunt] {target.GetType().Name} has no serialized field '{field}'");
        return;
      }
      property.objectReferenceValue = value;
      so.ApplyModifiedPropertiesWithoutUndo();
    }
  }
}
