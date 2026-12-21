using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HandHunt
{
  /// <summary>App shell: menu, mode switching, reach calibration, camera preview and status.</summary>
  public sealed class App : MonoBehaviour
  {
    private enum Mode { Menu, Birds, Fingers, Space }

    [SerializeField] private HandTracker tracker;
    [SerializeField] private HandInput input;
    [SerializeField] private BirdGame birdGame;
    [SerializeField] private FingerSequence fingerSequence;

    [Tooltip("Material for all sprites. URP's Sprite-Unlit-Default: sprites need no 2D lights.")]
    [SerializeField] private Material spriteMaterial;
    [Tooltip("Highest frame rate to render at. The actual rate is the display refresh divided evenly " +
             "(90 Hz panel -> 45 fps) so every frame is shown for the same time. Set 90 to match the panel.")]
    [SerializeField] private int maxFrameRate = 60;
    [Tooltip("Default for the in-game Sustained setting: ask Android for clocks it can hold indefinitely. " +
             "On some devices this caps CPU/GPU clocks (slower but steadier); on others it does nothing.")]
    [SerializeField] private bool sustainedPerformance = true;
    [Tooltip("Show tracking rate, MediaPipe time and latency in the corner.")]
    [SerializeField] private bool showStats = true;
    [SerializeField] private float calibrationSeconds = 6f;

    private static readonly Color MenuBackground = new Color(0.13f, 0.16f, 0.24f);

    private Mode _mode;
    private Camera _camera;
    private Coroutine _calibration;
    private SpaceScoutHost _space;

    private Canvas _canvas;
    private GameObject _menu, _calibrationPanel;
    private Button _menuButton, _previewButton;
    private GameObject _settingsPanel;
    private readonly List<(Button button, System.Func<string> label)> _settingRows = new List<(Button, System.Func<string>)>();
    private Text _settingsInfo;
    private float _nextSettingsRefresh;
    private bool _sustained, _sustainedSupported = true;
    private Text _status, _stats, _smoothingText, _calibrationText;
    private RectTransform _calibrationFill;
    private RectTransform _calibrationFrame, _calibrationBox, _calibrationDot;
    private RawImage _preview;
    private AspectRatioFitter _previewAspect;
    private readonly RectTransform[] _landmarks = new RectTransform[HandFrame.LandmarkCount];
    private bool _showPreview;

    private void Awake()
    {
      if (tracker == null) tracker = FindObjectOfType<HandTracker>();
      if (input == null) input = FindObjectOfType<HandInput>();
      if (birdGame == null) birdGame = FindObjectOfType<BirdGame>(true);
      if (fingerSequence == null) fingerSequence = FindObjectOfType<FingerSequence>(true);
      _camera = Camera.main;
      Art.SpriteMaterial = spriteMaterial;
      _space = gameObject.AddComponent<SpaceScoutHost>();
      _space.Init(_camera);
      SpaceScoutHost.ExitRequested += OnSpaceScoutExit;

      Application.targetFrameRate = EvenFrameRate(Screen.currentResolution.refreshRate, maxFrameRate);
      QualitySettings.vSyncCount = 0;
      _sustained = PlayerPrefs.GetInt("hh.sustained", sustainedPerformance ? 1 : 0) == 1;
      _sustainedSupported = SustainedModeSupported();
      ApplySustained(_sustained);
      Screen.sleepTimeout = SleepTimeout.NeverSleep;
      Input.multiTouchEnabled = false;
      _showPreview = PlayerPrefs.GetInt("hh.preview", 1) == 1;

      Ui.EnsureEventSystem();
      BuildUi();
    }

    private void Start() => SetMode(Mode.Menu);

    private void OnDestroy() => SpaceScoutHost.ExitRequested -= OnSpaceScoutExit;

    private void OnSpaceScoutExit()
    {
      if (_mode == Mode.Space) SetMode(Mode.Menu);
    }

    private void SetMode(Mode mode)
    {
      var previous = _mode;
      _mode = mode;
      birdGame.gameObject.SetActive(mode == Mode.Birds);
      fingerSequence.gameObject.SetActive(mode == Mode.Fingers);
      if (mode == Mode.Birds) birdGame.Begin();
      if (mode == Mode.Fingers) fingerSequence.Begin();
      // Space Scout is its own scene: loaded on entry, unloaded on leaving.
      if (mode == Mode.Space) _space.Enter();
      else if (previous == Mode.Space) _space.Leave();
      _menu.SetActive(mode == Mode.Menu);
      _menuButton.gameObject.SetActive(mode != Mode.Menu);
      _camera.backgroundColor = MenuBackground;
    }

    private void Update()
    {
      // Android back button / Escape.
      if (Input.GetKeyDown(KeyCode.Escape))
      {
        if (_calibration != null) StopCalibration();
        else if (_mode != Mode.Menu) SetMode(Mode.Menu);
        else Application.Quit();
      }
      if (Input.GetKeyDown(KeyCode.C) && _calibration == null) StartCalibration();

      // Texts only change when their content does (no per-frame strings or UI rebuilds).
      _status.text = StatusLine();
      _stats.enabled = showStats;
      if (showStats && Time.unscaledTime >= _nextStatsUpdate)
      {
        _nextStatsUpdate = Time.unscaledTime + 0.5f;
        _stats.text =
          $"{tracker.CameraInfo} @ {tracker.CameraFps:0} fps · tracking {tracker.DetectionFps:0} fps{(tracker.HalfRate ? " (every 2nd)" : "")} · " +
          $"latency {tracker.LatencyMs:0} ms{(tracker.LatencyFromSensor ? " from sensor" : "")} · lead {input.PredictionMs:0} ms · " +
          $"{1f / Mathf.Max(1e-3f, Time.smoothDeltaTime):0} / {Application.targetFrameRate} fps\n" +
          $"MediaPipe {tracker.ActiveModel} {tracker.InferenceMs:0.0} ms on {tracker.Backend}{(tracker.GpuDirectActive ? " (direct GPU input)" : "")}";
      }
      if (_settingsPanel.activeSelf && Time.unscaledTime >= _nextSettingsRefresh)
      {
        _nextSettingsRefresh = Time.unscaledTime + 0.25f;
        RefreshSettings();
      }
      var steady = Mathf.RoundToInt(input.Smoothing * 100f);
      if (steady != _shownSteadiness)
      {
        _shownSteadiness = steady;
        _smoothingText.text = $"Steady {steady}%";
      }
      UpdatePreview();
    }

    private float _nextStatsUpdate;
    private int _shownSteadiness = -1;
    private bool _landmarksShown = true;

    private string StatusLine()
    {
      if (tracker.Notice.Length > 0 && Time.unscaledTime - tracker.NoticeTime < 6f) return tracker.Notice;
      if (!tracker.IsReady) return tracker.Status;
      if (tracker.SwitchingCamera) return "Switching camera...";
      if (tracker.SwitchingModel) return tracker.RequestedModel == HandTracker.Model.Lite ? "Loading the lite model..." : "Loading the full model...";
      if (!input.Tracking) return input.UsingMouse ? "No hand visible: using mouse" : "No hand visible";
      if (tracker.Backend == "tuning") return "Hand tracked (measuring the fastest tracking setup for this device)";
      return input.IsFist ? "Hand tracked: fist" : input.IsOpen ? "Hand tracked: open palm" : "Hand tracked: relaxed";
    }

    private void SetSustained(bool on)
    {
      _sustained = on;
      PlayerPrefs.SetInt("hh.sustained", on ? 1 : 0);
      PlayerPrefs.Save();
      ApplySustained(on);
    }

    private static void ApplySustained(bool on)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
      UnityEngine.Android.AndroidDevice.SetSustainedPerformanceMode(on);
#endif
    }

    /// <summary>Whether the device implements sustained-performance mode at all (Android's PowerManager).</summary>
    private static bool SustainedModeSupported()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
      try
      {
        using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
        using var power = activity.Call<AndroidJavaObject>("getSystemService", "power");
        return power.Call<bool>("isSustainedPerformanceModeSupported");
      }
      catch (System.Exception)
      {
        return true; // unknown: don't claim it is unsupported
      }
#else
      return true;
#endif
    }

    /// <summary>The largest even divisor of the refresh rate not above <paramref name="max"/>: 90 Hz -> 45, 60 -> 60, 120 -> 60.</summary>
    private static int EvenFrameRate(int refresh, int max)
    {
      if (refresh <= 0) return max;
      for (var d = 1; d <= 6; d++)
      {
        var rate = Mathf.RoundToInt(refresh / (float)d);
        if (rate <= max) return rate;
      }
      return max;
    }

    // ---------------------------------------------------------------- UI

    private void BuildUi()
    {
      _canvas = Ui.CreateCanvas("App UI", 10, transform);
      var root = _canvas.transform;

      // Top bar.
      var topLeft = new Vector2(0f, 1f);
      _menuButton = Ui.CreateButton("Menu", root, topLeft, new Vector2(24f, -24f), new Vector2(170f, 80f), "Menu", () => { StopCalibration(); SetMode(Mode.Menu); }, 32);
      Ui.CreateButton("Calibrate", root, topLeft, new Vector2(214f, -24f), new Vector2(230f, 80f), "Calibrate", StartCalibration, 32);
      _previewButton = Ui.CreateButton("Preview", root, topLeft, new Vector2(464f, -24f), new Vector2(230f, 80f), "", TogglePreview, 32);
      Ui.CreateButton("Less steady", root, topLeft, new Vector2(714f, -24f), new Vector2(80f, 80f), "-", () => input.Smoothing -= 0.1f, 44);
      _smoothingText = Ui.CreateLabel("Steadiness", root, topLeft, new Vector2(804f, -24f), new Vector2(210f, 80f), "", 30, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
      _smoothingText.gameObject.AddComponent<Shadow>();
      Ui.CreateButton("More steady", root, topLeft, new Vector2(1024f, -24f), new Vector2(80f, 80f), "+", () => input.Smoothing += 0.1f, 44);
      Ui.CreateButton("Settings", root, topLeft, new Vector2(1124f, -24f), new Vector2(220f, 80f), "Settings", ToggleSettings, 32);
      UpdatePreviewButton();

      _status = Ui.CreateLabel("Status", root, Vector2.zero, new Vector2(24f, 20f), new Vector2(1300f, 44f), "", 30, TextAnchor.LowerLeft, Color.white);
      _status.gameObject.AddComponent<Shadow>();
      _stats = Ui.CreateLabel("Stats", root, Vector2.zero, new Vector2(24f, 64f), new Vector2(1300f, 64f), "", 24, TextAnchor.LowerLeft, Ui.Muted);

      BuildMenu(root);
      BuildPreview(root);
      BuildSettings(root);
      BuildCalibrationPanel(root);
    }

    // ---------------------------------------------------------------- Settings

    /// <summary>
    ///   Every performance switch, applied live and remembered on the device. Each row shows its current state;
    ///   tap to change it. The bottom line shows the backend timings Auto tuning measured.
    /// </summary>
    private void BuildSettings(Transform root)
    {
      const float rowHeight = 60f, gap = 8f;
      const int rows = 9;
      var panel = Ui.CreateRect("Settings", root, new Vector2(0f, 1f), new Vector2(24f, -120f), new Vector2(600f, 24f + rows * (rowHeight + gap) + 96f));
      Ui.AddImage(panel, new Color(0.08f, 0.1f, 0.15f, 0.94f), Art.RoundedRect, true);
      _settingsPanel = panel.gameObject;
      var top = new Vector2(0.5f, 1f);
      var y = -20f;

      void Row(string name, System.Action onClick, System.Func<string> label)
      {
        var button = Ui.CreateButton(name, panel, top, new Vector2(0f, y), new Vector2(560f, rowHeight), "", onClick, 26);
        _settingRows.Add((button, label));
        y -= rowHeight + gap;
      }

      Row("Camera mode", () => tracker.SetCameraMode((tracker.CameraModeIndex + 1) % HandTracker.CameraModes.Length),
        () => tracker.SwitchingCamera ? "Camera: switching..." : "Camera: " + tracker.CameraModeLabel);
      Row("Camera source",
        () => tracker.SetCameraSource(tracker.Source == HandTracker.CameraSource.Unity ? HandTracker.CameraSource.Native : HandTracker.CameraSource.Unity),
        () => tracker.Source == HandTracker.CameraSource.Native ? "Camera source: native (Camera2)" : "Camera source: Unity");
      Row("Model", () => tracker.SetModel(tracker.RequestedModel == HandTracker.Model.Full ? HandTracker.Model.Lite : HandTracker.Model.Full),
        () => tracker.SwitchingModel ? "Model: loading..." : "Model: " + tracker.ActiveModel);
      Row("Tracking rate", () => tracker.SetHalfRate(!tracker.HalfRate),
        () => tracker.HalfRate ? "Tracking: every other frame" : "Tracking: every frame");
      Row("Prediction", () => input.PredictionMode = (HandInput.Prediction)(((int)input.PredictionMode + 1) % 3),
        () => "Cursor prediction: " + input.PredictionMode.ToString().ToLowerInvariant());
      Row("GPU input", () => tracker.SetGpuDirect(!tracker.GpuDirectRequested),
        () => !tracker.GpuDirectRequested ? "GPU input: readback"
          : tracker.GpuDirectActive ? "GPU input: direct" : "GPU input: direct (" + tracker.GpuDirectNote + ")");
      Row("Fast cores", () => tracker.SetFastCoresOnly(!tracker.FastCoresOnly),
        () => tracker.FastCoresOnly ? "Fast cores only: on (" + tracker.AffinityStatus + ")" : "Fast cores only: off");
      Row("Sustained", () => SetSustained(!_sustained),
        () => "Sustained mode: " + (_sustained ? "on" : "off") + (_sustainedSupported ? "" : " (not supported)"));
      Row("Retune", tracker.Retune,
        () => tracker.Backend == "tuning" ? "Measuring backends..." : "Retune backends (now " + tracker.Backend + ")");

      _settingsInfo = Ui.CreateLabel("Timings", panel, top, new Vector2(0f, y - 2f), new Vector2(560f, 88f), "", 22, TextAnchor.UpperLeft, Ui.Muted);
      _settingsPanel.SetActive(false);
    }

    private void ToggleSettings()
    {
      _settingsPanel.SetActive(!_settingsPanel.activeSelf);
      if (_settingsPanel.activeSelf) RefreshSettings();
    }

    private void RefreshSettings()
    {
      foreach (var (button, label) in _settingRows) Ui.SetLabel(button, label());
      _settingsInfo.text = "Backend timings (median per frame): " +
                           (string.IsNullOrEmpty(tracker.TuningSummary) ? "not measured yet" : tracker.TuningSummary);
    }

    private void BuildMenu(Transform root)
    {
      var panel = Ui.CreateRect("Menu", root, new Vector2(0.5f, 0.5f), new Vector2(0f, -10f), new Vector2(980f, 860f));
      Ui.AddImage(panel, Ui.PanelColor, Art.RoundedRect);
      _menu = panel.gameObject;
      var top = new Vector2(0.5f, 1f);
      Ui.CreateLabel("Title", panel, top, new Vector2(0f, -60f), new Vector2(900f, 110f), "HandHunt", 96, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
      Ui.CreateLabel("Subtitle", panel, top, new Vector2(0f, -165f), new Vector2(860f, 60f), "Hand-tracked games. Hold your hand up in view of the camera.", 32, TextAnchor.MiddleCenter, Ui.Muted);
      Ui.CreateButton("Bird Game", panel, top, new Vector2(0f, -250f), new Vector2(640f, 110f), "Bird Game", () => SetMode(Mode.Birds), 46, Ui.Accent);
      Ui.CreateLabel("Bird hint", panel, top, new Vector2(0f, -370f), new Vector2(860f, 44f), "Open palm = reload, close into a fist = shoot", 28, TextAnchor.MiddleCenter, Ui.Muted);
      Ui.CreateButton("Finger Sequence", panel, top, new Vector2(0f, -430f), new Vector2(640f, 110f), "Finger Sequence", () => SetMode(Mode.Fingers), 46);
      Ui.CreateButton("Space Scout", panel, top, new Vector2(0f, -560f), new Vector2(640f, 110f), "Space Scout", () => SetMode(Mode.Space), 46);
      Ui.CreateLabel("Space hint", panel, top, new Vector2(0f, -680f), new Vector2(860f, 44f), "Raise and lower your palm to fly up and down", 28, TextAnchor.MiddleCenter, Ui.Muted);
      Ui.CreateButton("Calibrate reach", panel, top, new Vector2(0f, -740f), new Vector2(640f, 90f), "Calibrate reach", StartCalibration, 36, new Color(1f, 1f, 1f, 0.7f));
    }

    private void BuildPreview(Transform root)
    {
      var frame = Ui.CreateRect("Camera preview", root, new Vector2(1f, 0f), new Vector2(-24f, 24f), new Vector2(420f, 315f));
      // Own canvas: the moving landmark dots then only rebuild this small canvas, not the whole UI.
      frame.gameObject.AddComponent<Canvas>();
      _preview = frame.gameObject.AddComponent<RawImage>();
      _preview.raycastTarget = false;
      _previewAspect = frame.gameObject.AddComponent<AspectRatioFitter>();
      _previewAspect.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
      _previewAspect.aspectRatio = 4f / 3f;
      for (var i = 0; i < _landmarks.Length; i++)
      {
        var dot = Ui.CreateRect("Landmark " + i, frame, Vector2.zero, Vector2.zero, new Vector2(12f, 12f), new Vector2(0.5f, 0.5f));
        Ui.AddImage(dot, i == 0 || i % 4 == 1 ? Ui.Accent : Ui.Good, Art.Circle);
        _landmarks[i] = dot;
      }
    }

    private void UpdatePreview()
    {
      var visible = _showPreview && tracker.Preview != null && _calibration == null;
      tracker.PreviewWanted = _showPreview && _calibration == null;
      _preview.gameObject.SetActive(visible);
      if (!visible) return;

      if (_preview.texture != tracker.Preview)
      {
        _preview.texture = tracker.Preview;
        _preview.uvRect = tracker.PreviewUv;
        _previewAspect.aspectRatio = tracker.Preview.width / (float)tracker.Preview.height;
      }

      var frame = input.Frame;
      var show = input.Tracking && frame.hasHand;
      if (show != _landmarksShown)
      {
        _landmarksShown = show;
        foreach (var dot in _landmarks) dot.gameObject.SetActive(show);
      }
      // Dots move only when a new tracking result arrives (30 Hz), not every rendered frame.
      if (!show || !input.HasNewFrame) return;
      var size = ((RectTransform)_preview.transform).rect.size;
      for (var i = 0; i < _landmarks.Length; i++)
        _landmarks[i].anchoredPosition = new Vector2(frame.image[i].x * size.x, (1f - frame.image[i].y) * size.y);
    }

    private void TogglePreview()
    {
      _showPreview = !_showPreview;
      PlayerPrefs.SetInt("hh.preview", _showPreview ? 1 : 0);
      UpdatePreviewButton();
    }

    private void UpdatePreviewButton() => Ui.SetLabel(_previewButton, _showPreview ? "Preview: on" : "Preview: off");

    // ---------------------------------------------------------------- Calibration

    private void BuildCalibrationPanel(Transform root)
    {
      var panel = Ui.CreateStretched("Calibration", root);
      Ui.AddImage(panel, new Color(0.08f, 0.1f, 0.15f, 0.94f), null, true);
      _calibrationPanel = panel.gameObject;
      var center = new Vector2(0.5f, 0.5f);

      _calibrationText = Ui.CreateLabel("Instruction", panel, new Vector2(0.5f, 1f), new Vector2(0f, -170f), new Vector2(1600f, 140f), "", 46, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);

      // The camera's view, with the reach recorded so far and the live palm position.
      _calibrationFrame = Ui.CreateRect("Camera view", panel, center, new Vector2(0f, -60f), new Vector2(640f, 480f));
      Ui.AddImage(_calibrationFrame, new Color(1f, 1f, 1f, 0.08f), Art.RoundedRect);
      _calibrationBox = Ui.CreateRect("Reach", _calibrationFrame, Vector2.zero, Vector2.zero, Vector2.zero);
      Ui.AddImage(_calibrationBox, new Color(0.35f, 0.85f, 0.45f, 0.3f));
      _calibrationDot = Ui.CreateRect("Palm", _calibrationFrame, Vector2.zero, Vector2.zero, new Vector2(34f, 34f), new Vector2(0.5f, 0.5f));
      Ui.AddImage(_calibrationDot, Ui.Accent, Art.Circle);

      var bar = Ui.CreateRect("Progress", panel, center, new Vector2(0f, -340f), new Vector2(640f, 26f));
      Ui.AddImage(bar, new Color(1f, 1f, 1f, 0.15f), Art.RoundedRect);
      _calibrationFill = Ui.CreateStretched("Fill", bar);
      Ui.AddImage(_calibrationFill, Ui.Good, Art.RoundedRect);
      SetProgress(0f);

      Ui.CreateButton("Cancel", panel, new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(300f, 90f), "Cancel", StopCalibration, 36);
      _calibrationPanel.SetActive(false);
    }

    private void StartCalibration()
    {
      if (_calibration != null) return;
      if (_mode == Mode.Space) _space.SetPaused(true);
      _calibration = StartCoroutine(Calibrate());
    }

    private void StopCalibration()
    {
      if (_calibration != null) StopCoroutine(_calibration);
      if (_calibration != null && _mode == Mode.Space) _space.SetPaused(false);
      _calibration = null;
      _calibrationPanel.SetActive(false);
      if (_mode == Mode.Birds) birdGame.gameObject.SetActive(true);
      if (_mode == Mode.Fingers) fingerSequence.gameObject.SetActive(true);
    }

    private IEnumerator Calibrate()
    {
      _calibrationPanel.SetActive(true);
      birdGame.gameObject.SetActive(false);
      fingerSequence.gameObject.SetActive(false);
      SetProgress(0f);
      _calibrationBox.gameObject.SetActive(false);
      if (tracker.Preview != null)
        _calibrationFrame.sizeDelta = new Vector2(480f * tracker.Preview.width / tracker.Preview.height, 480f);

      while (!input.Tracking)
      {
        _calibrationText.text = "Hold your open hand up so the camera can see it";
        ShowPalm();
        yield return null;
      }

      for (var t = 3f; t > 0f; t -= Time.unscaledDeltaTime)
      {
        _calibrationText.text = $"Get ready to move your hand to the edges of the area you can comfortably reach\n{Mathf.CeilToInt(t)}";
        ShowPalm();
        yield return null;
      }

      var samples = new List<Vector2>(512);
      Vector2 min = Vector2.one, max = Vector2.zero;
      _calibrationBox.gameObject.SetActive(true);
      for (var t = 0f; t < calibrationSeconds; t += Time.unscaledDeltaTime)
      {
        _calibrationText.text = "Move your hand slowly around the whole area: left, right, up and down";
        SetProgress(t / calibrationSeconds);
        if (input.HasNewFrame && input.Frame.hasHand)
        {
          samples.Add(input.RawPalm);
          min = Vector2.Min(min, input.RawPalm);
          max = Vector2.Max(max, input.RawPalm);
          _calibrationBox.anchorMin = min;
          _calibrationBox.anchorMax = max;
          _calibrationBox.offsetMin = _calibrationBox.offsetMax = Vector2.zero;
        }
        ShowPalm();
        yield return null;
      }
      SetProgress(1f);

      if (CalibrationBox.TryFromSamples(samples, out var box))
      {
        input.Calibration = box;
        _calibrationText.text = "Done! The whole screen now fits your reach.";
      }
      else
      {
        _calibrationText.text = "Not enough movement was seen. Your previous calibration is kept; please try again.";
      }
      yield return new WaitForSecondsRealtime(1.8f);
      StopCalibration();
    }

    private void SetProgress(float progress) => _calibrationFill.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);

    private void ShowPalm()
    {
      var visible = input.Tracking;
      _calibrationDot.gameObject.SetActive(visible);
      if (!visible) return;
      _calibrationDot.anchorMin = _calibrationDot.anchorMax = input.RawPalm;
      _calibrationDot.anchoredPosition = Vector2.zero;
    }
  }
}
