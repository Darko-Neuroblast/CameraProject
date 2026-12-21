using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Mediapipe.Tasks.Vision.HandLandmarker;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;
using BaseOptions = Mediapipe.Tasks.Core.BaseOptions;
using GpuManager = Mediapipe.Unity.GpuManager;
using RunningMode = Mediapipe.Tasks.Vision.Core.RunningMode;

namespace HandHunt
{
  /// <summary>One hand-tracking result, copied out of MediaPipe so it can be read safely on the main thread.</summary>
  public sealed class HandFrame
  {
    public const int LandmarkCount = 21;

    /// <summary>Landmarks in normalized image coordinates: x to the right, y DOWN (MediaPipe convention), z relative depth.</summary>
    public readonly Vector3[] image = new Vector3[LandmarkCount];
    /// <summary>Landmarks in metres around the hand's center. Orientation independent, used for gestures.</summary>
    public readonly Vector3[] world = new Vector3[LandmarkCount];
    public bool hasHand;
    /// <summary>When the camera frame was captured, on the <see cref="HandTracker.Now"/> clock (seconds).</summary>
    public double captureTime;
    /// <summary>Width / height of the image that was analysed.</summary>
    public float aspect = 4f / 3f;
    public int id;

    public void CopyFrom(HandFrame other)
    {
      hasHand = other.hasHand;
      captureTime = other.captureTime;
      aspect = other.aspect;
      id = other.id;
      Array.Copy(other.image, image, LandmarkCount);
      Array.Copy(other.world, world, LandmarkCount);
    }
  }

  /// <summary>
  ///   Camera -> MediaPipe Hand Landmarker pipeline, analysed on a background thread in VIDEO mode. Only the newest
  ///   frame is ever analysed, so latency never builds up, and the main thread never waits for MediaPipe.
  ///   Frames come from one of three paths:
  ///   <list type="bullet">
  ///     <item>Unity camera + readback: WebCamTexture, rotated/mirrored/scaled on the GPU, read back into native buffers.</item>
  ///     <item>Unity camera + direct GPU input: the GPU texture goes straight to MediaPipe's GPU backend (no readback, no re-upload).</item>
  ///     <item>Native camera: Android Camera2 YUV frames converted on the CPU into MediaPipe's buffer (no GPU at all).</item>
  ///   </list>
  /// </summary>
  [DefaultExecutionOrder(-100)]
  public sealed class HandTracker : MonoBehaviour
  {
    /// <summary>Where MediaPipe runs. Auto measures the candidates on this device and keeps the fastest.</summary>
    public enum Inference { Auto, Gpu, CpuXnnpack, CpuDefault, Nnapi }

    /// <summary>
    ///   Full: full palm detector + full landmark model. Lite: same detector, lite landmark model
    ///   (about 45% faster per tracked frame, about 1.8x more jitter).
    /// </summary>
    public enum Model { Full, Lite }

    public enum CameraSource { Unity, Native }

    /// <summary>A camera setting selectable in game. The camera snaps to its closest supported mode.</summary>
    public readonly struct CameraMode
    {
      public readonly int width, height, fps, processLongSide;

      public CameraMode(int width, int height, int fps, int processLongSide)
      {
        this.width = width;
        this.height = height;
        this.fps = fps;
        this.processLongSide = processLongSide;
      }
    }

    /// <summary>The camera settings the in-game button cycles through.</summary>
    public static readonly CameraMode[] CameraModes =
    {
      new CameraMode(1280, 720, 30, 960),
      new CameraMode(1920, 1080, 30, 960),
      new CameraMode(1920, 1080, 30, 1280),
      new CameraMode(1280, 960, 30, 960),
      new CameraMode(960, 540, 30, 960),
      new CameraMode(640, 480, 30, 640),
      new CameraMode(640, 480, 60, 640),
      new CameraMode(1280, 720, 60, 960),
    };

    [Header("Camera")]
    [SerializeField] private bool preferFrontCamera = true;
    [Tooltip("Asked from the camera; it picks its closest supported mode. More pixels = sharper hand crops when the hand is far away.")]
    [SerializeField] private int requestedWidth = 640;
    [SerializeField] private int requestedHeight = 480;
    [SerializeField] private int requestedFps = 30;
    [Tooltip("Mirror the image like a selfie, so moving your hand right moves the cursor right.")]
    [SerializeField] private bool mirror = true;

    [Header("Detection")]
    [Tooltip("Longest side (pixels) of the image passed to MediaPipe. The landmark model looks at a 224x224 crop around the hand, " +
             "so this decides how sharp that crop is for small / distant hands. 960 keeps a hand at arm's length near full detail.")]
    [SerializeField] private int processLongSide = 640;
    [Tooltip("Auto: on first run, times GPU, NNAPI (Android) and XNNPACK CPU with 4/3/2 threads on live frames, keeps the fastest " +
             "and remembers it for this device. Same model and results either way; only speed differs.")]
    [SerializeField] private Inference inference = Inference.Auto;
    [Tooltip("Threads for CpuXnnpack. The tablet's Snapdragon 685 has 4 fast cores.")]
    [SerializeField, Range(1, 8)] private int cpuThreads = 4;
    [Tooltip("Forget the remembered Auto choice and measure again on the next start.")]
    [SerializeField] private bool retuneOnStart;
    [Tooltip("Tracked frames timed per candidate during Auto tuning.")]
    [SerializeField, Range(5, 60)] private int tuningSamples = 15;
    [Tooltip("Confidence needed to find a hand from scratch (palm detector).")]
    [SerializeField, Range(0.1f, 1f)] private float minHandDetectionConfidence = 0.5f;
    [Tooltip("Below this the tracked hand counts as lost and the palm detector runs again. Lower = fewer dropouts.")]
    [SerializeField, Range(0.1f, 1f)] private float minHandPresenceConfidence = 0.4f;
    [Tooltip("Frame-to-frame overlap needed to keep tracking instead of re-detecting. Lower = steadier, cheaper tracking.")]
    [SerializeField, Range(0.1f, 1f)] private float minTrackingConfidence = 0.4f;

    [Header("Defaults (each is also an in-game setting, remembered per device)")]
    [Tooltip("Run MediaPipe on the fast CPU cores only.")]
    [SerializeField] private bool fastCoresOnly = true;
    [Tooltip("Track every other camera frame: half the tracking cost, one camera frame more delay (hidden by cursor prediction).")]
    [SerializeField] private bool halfRate = true;
    [Tooltip("With the GPU backend, hand the camera texture straight to MediaPipe instead of reading it back to the CPU.")]
    [SerializeField] private bool gpuDirectInput;
    [Tooltip("Unity: WebCamTexture. Native: Android Camera2 frames straight to the CPU, no GPU round trip.")]
    [SerializeField] private CameraSource cameraSource = CameraSource.Native;

    private const string CameraModeKey = "hh.camera.mode";
    private const string ModelKey = "hh.model";
    private const string SourceKey = "hh.camera.source", SourceTrialKey = "hh.camera.source.trial";
    private const string GpuDirectKey = "hh.gpu.direct", GpuDirectTrialKey = "hh.gpu.direct.trial";
    private const string HalfRateKey = "hh.halfrate";
    private const string FastCoresKey = "hh.fastcores";
    // Accelerators (GPU, NNAPI) are new native code on each device: on trial until each has run a few frames.
    private const string AccelTrialKey = "hh.accel.trial", AccelExcludedKey = "hh.accel.excluded";
    private const float TrialSeconds = 5f;

    private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    /// <summary>Monotonic clock (seconds) shared by the tracker and its consumers.</summary>
    public static double Now => Clock.Elapsed.TotalSeconds;

    // ------------------------------------------------------------------ public state

    public string Status => _status;
    /// <summary>A short message for the player (e.g. a setting that could not be applied), and when it was set.</summary>
    public string Notice { get; private set; } = "";
    public float NoticeTime { get; private set; } = -100f;
    public bool IsReady => _workerReady;
    /// <summary>Where MediaPipe actually runs ("GPU", "NNAPI", "XNNPACK x4", "tuning").</summary>
    public string Backend => _backend;
    /// <summary>The Auto tuning measurements, e.g. "GPU 14.2 · XNNPACK x4 18.9 ms".</summary>
    public string TuningSummary => _tuningSummary;
    /// <summary>The upright, mirrored image MediaPipe sees. Draw it with <see cref="PreviewUv"/>.</summary>
    public Texture Preview => _previewTexture;
    public Rect PreviewUv => _previewFlipped ? new Rect(0f, 1f, 1f, -1f) : new Rect(0f, 0f, 1f, 1f);
    /// <summary>Set while the preview is on screen; the native camera path then also copies frames for it.</summary>
    public bool PreviewWanted { get; set; }
    /// <summary>Hand-tracking results per second.</summary>
    public float DetectionFps { get; private set; }
    /// <summary>Capture -> result available on the main thread, smoothed (ms). From the sensor exposure with the native camera.</summary>
    public float LatencyMs { get; private set; }
    public bool LatencyFromSensor => _source == (int)CameraSource.Native;
    /// <summary>Time MediaPipe spent per frame, smoothed (ms).</summary>
    public float InferenceMs => _inferenceMs;
    /// <summary>New camera frames per second actually delivered (drops in dim light).</summary>
    public float CameraFps { get; private set; }
    /// <summary>"camera 1280x720 > 960x540": the mode the camera picked and the size MediaPipe gets.</summary>
    public string CameraInfo { get; private set; } = "";

    // Settings ----------------------------------------------------------

    /// <summary>Index into <see cref="CameraModes"/>, or -1 when the Inspector values match none of them.</summary>
    public int CameraModeIndex { get; private set; } = -1;
    /// <summary>The requested camera setting, e.g. "1280x720 30fps > 960".</summary>
    public string CameraModeLabel => $"{requestedWidth}x{requestedHeight} {requestedFps}fps > {processLongSide}";
    public bool SwitchingCamera { get; private set; }

    /// <summary>The model MediaPipe is running now.</summary>
    public Model ActiveModel => (Model)_activeModel;
    /// <summary>The model last asked for; differs from <see cref="ActiveModel"/> while it loads.</summary>
    public Model RequestedModel => (Model)_requestedModel;
    public bool SwitchingModel => _requestedModel != _activeModel;

    public CameraSource Source => (CameraSource)_source;
    public bool HalfRate => halfRate;
    public bool FastCoresOnly => fastCoresOnly;
    /// <summary>What the core pinning actually did, e.g. "cores 4,5,6,7".</summary>
    public string AffinityStatus => _affinityStatus;
    public bool GpuDirectRequested => gpuDirectInput;
    public bool GpuDirectActive => _gpuDirectActive;
    /// <summary>Why direct GPU input is requested but not in use, or "".</summary>
    public string GpuDirectNote
    {
      get
      {
        if (!gpuDirectInput || _gpuDirectActive) return "";
        if (_gpuDirectError != null) return "failed";
        if (_source != (int)CameraSource.Unity) return "Unity camera only";
        if (!_gpuInitialized) return "no GPU";
        return "needs the GPU backend";
      }
    }

    private static readonly int XformId = Shader.PropertyToID("_Xform");
    private static readonly int ProbeId = Shader.PropertyToID("_Probe");

    // Camera -------------------------------------------------------------
    private WebCamDevice _device;
    private bool _hasDevice;
    private WebCamTexture _cam;
    private volatile NdkCamera _native;
    private volatile int _source;
    private volatile int _displayRotation;
    private ScreenOrientation _lastOrientation;
    private bool _sourceTrial, _gpuDirectTrial, _gpuDirectTrialPending;
    private float _sourceTrialStart, _gpuDirectTrialStart;
    private int _gpuDirectFrames;
    private bool _pausedNative;
    private bool _frameParity;

    // GPU ----------------------------------------------------------------
    private RenderTexture _rt;
    private Texture2D _cpuReadback;
    private Material _blitMaterial;
    private bool _flipRows;
    private bool _readbackPending;
    private double _pendingTime;
    private Action<AsyncGPUReadbackRequest> _onReadback;
    private bool _gpuInitialized;
    private volatile bool _backendIsGpu;
    private bool _gpuDirectActive;
    private volatile string _gpuDirectError;
    private float _gpuNoSlotSince = -1f;

    // Preview --------------------------------------------------------------
    private Texture _previewTexture;
    private bool _previewFlipped;
    private Texture2D _nativePreview;
    private readonly object _previewLock = new object();
    private NativeArray<byte> _previewData;
    private int _previewW, _previewH;
    private bool _previewFresh;

    // Frames handed to the worker --------------------------------------
    // Triple buffer: main thread fills _write, the worker reads _busy, _ready holds the newest unprocessed frame.
    private readonly object _frameLock = new object();
    private FrameBuffer _write = new FrameBuffer(), _ready = new FrameBuffer(), _busy = new FrameBuffer();
    private readonly FrameBuffer _nativeBuffer = new FrameBuffer(); // worker-owned
    private bool _readyFresh;
    private GpuSlot _gpuReady;
    private volatile int _nativeOutW, _nativeOutH;

    // Results ----------------------------------------------------------------
    private readonly object _resultLock = new object();
    private readonly HandFrame _shared = new HandFrame();
    private int _sharedId;

    // Worker ------------------------------------------------------------------
    private Thread _worker;
    private readonly AutoResetEvent _signal = new AutoResetEvent(false);
    private volatile bool _run;
    private volatile bool _workerReady;
    private volatile string _status = "Starting...";
    private volatile string _backend = "-";
    private volatile string _tuningSummary = "";
    private volatile string _affinityStatus = "";
    private volatile float _inferenceMs;
    private volatile int _activeModel, _requestedModel;
    private volatile string _tunedChoice;   // set by the worker once Auto tuning finishes; saved on the main thread
    private string _tuningKey;
    private readonly object _rebuildLock = new object();
    private Rebuild _pendingRebuild;
    private int _excludedKinds;              // bit per Kind that crashed on this device
    private volatile bool _acceleratorsProven;
    private bool _retuneRequested;           // main thread: wait for the worker to start the retune before trusting "proven"
    private volatile bool _retuneApplied;

    // Stats ---------------------------------------------------------------------
    private int _lastStatsId;
    private int _statsCount;
    private int _cameraFrames;
    private float _statsStart;
    private int _infoCamW, _infoCamH, _infoW, _infoH, _infoSource = -1;

    // ======================================================================== startup

    /// <summary>Bump when the defaults change: saved choices for these settings are cleared once, so the new defaults apply.</summary>
    private const int DefaultsVersion = 2;

    private void Awake()
    {
      // Runs before HandInput.Awake (execution order -100 vs -50), which reads the prediction setting.
      if (PlayerPrefs.GetInt("hh.defaults.version", 0) >= DefaultsVersion) return;
      foreach (var key in new[] { CameraModeKey, SourceKey, SourceTrialKey, ModelKey, HalfRateKey, FastCoresKey, "hh.prediction" })
        PlayerPrefs.DeleteKey(key);
      PlayerPrefs.SetInt("hh.defaults.version", DefaultsVersion);
      PlayerPrefs.Save();
    }

    private IEnumerator Start()
    {
      Mediapipe.Protobuf.SetLogHandler(Mediapipe.Protobuf.DefaultLogHandler);
      _onReadback = OnReadback;

#if UNITY_ANDROID && !UNITY_EDITOR
      if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
      {
        _status = "Waiting for camera permission...";
        UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Camera);
        while (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
        {
          yield return new WaitForSecondsRealtime(0.25f);
        }
      }
#endif

      var devices = WebCamTexture.devices;
      _hasDevice = devices.Length > 0;
      if (_hasDevice)
      {
        _device = devices[0];
        foreach (var d in devices)
        {
          if (d.isFrontFacing == preferFrontCamera) { _device = d; break; }
        }
      }

      LoadSettings();
      _displayRotation = QueryDisplayRotation();
      _lastOrientation = Screen.orientation;

      // Camera.
      if (cameraSource == CameraSource.Native)
      {
        yield return StartNative();
        if (_native == null) cameraSource = CameraSource.Unity;
      }
      if (cameraSource == CameraSource.Unity)
      {
        if (!_hasDevice)
        {
          _status = "No camera found";
          yield break;
        }
        yield return OpenCamera();
        if (_cam == null) yield break;
      }

      var shader = Resources.Load<Shader>("HandHuntCamBlit");
      if (shader == null || !shader.isSupported)
      {
        _status = "Camera shader missing or unsupported";
        yield break;
      }
      _blitMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
      // MediaPipe wants the top image row first in memory. If readback starts with the bottom row,
      // render the image upside down so it comes out top-first (for GPU input this also puts the top at v = 0).
      _flipRows = ReadbackStartsWithBottomRow(_blitMaterial);

      // Backends. The key changed when NNAPI joined the candidates, so every device measures again once.
      _tuningKey = $"hh.backend3.{SystemInfo.deviceModel}.{Application.version}";
      if (retuneOnStart) PlayerPrefs.DeleteKey(_tuningKey);
      var cached = inference == Inference.Auto ? PlayerPrefs.GetString(_tuningKey, "") : "";
      if (!string.IsNullOrEmpty(cached)) _tuningSummary = PlayerPrefs.GetString(_tuningKey + ".summary", "");
      var candidates = BuildCandidates(cached);

      if (candidates.Exists(c => c.kind == Kind.Gpu))
      {
        _status = "Starting GPU...";
        yield return GpuManager.Initialize();
        _gpuInitialized = GpuManager.IsInitialized;
        if (!_gpuInitialized) Debug.LogWarning("[HandTracker] GPU unavailable, using CPU");
      }

      _status = "Loading hand model...";
      yield return null;
      var startModel = (Model)Mathf.Clamp(PlayerPrefs.GetInt(ModelKey, 0), 0, 1);
      var modelBytes = LoadModelBytes(startModel);
      if (modelBytes == null && startModel != Model.Full)
      {
        startModel = Model.Full;
        modelBytes = LoadModelBytes(startModel);
      }
      if (modelBytes == null)
      {
        _status = "hand_landmarker model missing";
        yield break;
      }
      _activeModel = _requestedModel = (int)startModel;

      if (!_gpuInitialized) candidates.RemoveAll(c => c.kind == Kind.Gpu);
      if (candidates.Count == 0) candidates.Add(new Candidate("XNNPACK x4", Kind.Xnnpack, 4));
      StartAcceleratorTrial(candidates);

      _run = true;
      _worker = new Thread(() => WorkerLoop(modelBytes, candidates)) { Name = "HandTracker", IsBackground = true };
      _worker.Start();
    }

    private void LoadSettings()
    {
      var saved = PlayerPrefs.GetInt(CameraModeKey, -1);
      if (saved >= 0 && saved < CameraModes.Length) ApplyCameraMode(saved);
      else
        CameraModeIndex = Array.FindIndex(CameraModes, m =>
          m.width == requestedWidth && m.height == requestedHeight && m.fps == requestedFps && m.processLongSide == processLongSide);

      halfRate = PlayerPrefs.GetInt(HalfRateKey, halfRate ? 1 : 0) == 1;
      fastCoresOnly = PlayerPrefs.GetInt(FastCoresKey, fastCoresOnly ? 1 : 0) == 1;
      gpuDirectInput = PlayerPrefs.GetInt(GpuDirectKey, gpuDirectInput ? 1 : 0) == 1;
      _gpuDirectTrialPending = gpuDirectInput; // re-proven on every launch
      cameraSource = (CameraSource)Mathf.Clamp(PlayerPrefs.GetInt(SourceKey, (int)cameraSource), 0, 1);

      // A native path that was still on trial when the app last stopped may have crashed it: fall back this time.
      if (PlayerPrefs.HasKey(SourceTrialKey))
      {
        PlayerPrefs.DeleteKey(SourceTrialKey);
        PlayerPrefs.SetInt(SourceKey, 0);
        cameraSource = CameraSource.Unity;
        SetNotice("The native camera did not finish starting last time, so Unity's camera is used.");
      }
      _excludedKinds = PlayerPrefs.GetInt(AccelExcludedKey, 0);
      if (PlayerPrefs.HasKey(AccelTrialKey))
      {
        // The app stopped while an accelerator was still unproven: it may have crashed it. Leave it out until Retune.
        _excludedKinds |= PlayerPrefs.GetInt(AccelTrialKey, 0);
        PlayerPrefs.DeleteKey(AccelTrialKey);
        PlayerPrefs.SetInt(AccelExcludedKey, _excludedKinds);
        PlayerPrefs.DeleteKey($"hh.backend3.{SystemInfo.deviceModel}.{Application.version}");
        SetNotice("Left out " + DescribeKinds(_excludedKinds) + ": the app stopped while testing it last time. Retune to try again.");
      }
      if (PlayerPrefs.HasKey(GpuDirectTrialKey))
      {
        PlayerPrefs.DeleteKey(GpuDirectTrialKey);
        PlayerPrefs.SetInt(GpuDirectKey, 0);
        gpuDirectInput = false;
        SetNotice("Direct GPU input did not finish starting last time, so it is off.");
      }
      PlayerPrefs.Save();
    }

    // ======================================================================== settings

    /// <summary>Switches to <see cref="CameraModes"/>[index] while running and remembers the choice.</summary>
    public void SetCameraMode(int index)
    {
      if (index < 0 || index >= CameraModes.Length || SwitchingCamera) return;
      if (_cam == null && _native == null) return;
      var previous = CameraModeIndex;
      ApplyCameraMode(index);
      PlayerPrefs.SetInt(CameraModeKey, index);
      PlayerPrefs.Save();
      StartCoroutine(_source == (int)CameraSource.Native ? RestartNative() : RestartCamera(previous));
    }

    /// <summary>Switches the landmark model while running (the worker swaps it in) and remembers the choice.</summary>
    public void SetModel(Model model)
    {
      if ((int)model == _requestedModel) return;
      PlayerPrefs.SetInt(ModelKey, (int)model);
      PlayerPrefs.Save();
      if (_worker == null) return; // not started yet: Start loads the saved choice
      if (RequestRebuild(model, false)) _requestedModel = (int)model;
    }

    /// <summary>Measures every backend again with the current model and settings (including any left out after a crash).</summary>
    public void Retune()
    {
      if (_worker == null || _tuningKey == null) return;
      PlayerPrefs.DeleteKey(_tuningKey);
      PlayerPrefs.DeleteKey(_tuningKey + ".summary");
      _excludedKinds = 0;
      PlayerPrefs.DeleteKey(AccelExcludedKey);
      var all = BuildCandidates("");
      if (!_gpuInitialized) all.RemoveAll(c => c.kind == Kind.Gpu);
      _retuneRequested = true;
      _retuneApplied = false;
      StartAcceleratorTrial(all, false);
      RequestRebuild(RequestedModel, true);
    }

    private void StartAcceleratorTrial(List<Candidate> candidates, bool atStartup = true)
    {
      var mask = 0;
      foreach (var c in candidates)
        if (c.kind == Kind.Gpu || c.kind == Kind.Nnapi) mask |= 1 << (int)c.kind;
      if (atStartup) _acceleratorsProven = mask == 0;
      if (mask != 0) PlayerPrefs.SetInt(AccelTrialKey, mask);
      else PlayerPrefs.DeleteKey(AccelTrialKey);
      PlayerPrefs.Save();
    }

    private static string DescribeKinds(int mask)
    {
      var gpu = (mask & (1 << (int)Kind.Gpu)) != 0;
      var nnapi = (mask & (1 << (int)Kind.Nnapi)) != 0;
      return gpu && nnapi ? "GPU and NNAPI" : gpu ? "GPU" : nnapi ? "NNAPI" : "nothing";
    }

    public void SetFastCoresOnly(bool on)
    {
      if (on == fastCoresOnly) return;
      fastCoresOnly = on;
      PlayerPrefs.SetInt(FastCoresKey, on ? 1 : 0);
      PlayerPrefs.Save();
      // Pinning is inherited when threads are created, so MediaPipe is rebuilt to apply it.
      if (_worker != null) RequestRebuild(RequestedModel, false);
    }

    public void SetHalfRate(bool on)
    {
      halfRate = on;
      PlayerPrefs.SetInt(HalfRateKey, on ? 1 : 0);
      PlayerPrefs.Save();
    }

    public void SetGpuDirect(bool on)
    {
      if (on == gpuDirectInput) return;
      gpuDirectInput = on;
      _gpuDirectError = null;
      PlayerPrefs.SetInt(GpuDirectKey, on ? 1 : 0);
      // The trial starts when it is first actually used (see Update).
      _gpuDirectTrialPending = on;
      if (!on)
      {
        PlayerPrefs.DeleteKey(GpuDirectTrialKey);
        _gpuDirectTrial = false;
      }
      PlayerPrefs.Save();
    }

    public void SetCameraSource(CameraSource source)
    {
      if (SwitchingCamera || (int)source == _source || _blitMaterial == null) return;
      StartCoroutine(SwitchSource(source));
    }

    private void SetNotice(string text)
    {
      Notice = text;
      NoticeTime = Time.unscaledTime;
      Debug.Log("[HandTracker] " + text);
    }

    private void ApplyCameraMode(int index)
    {
      var mode = CameraModes[index];
      requestedWidth = mode.width;
      requestedHeight = mode.height;
      requestedFps = mode.fps;
      processLongSide = mode.processLongSide;
      CameraModeIndex = index;
    }

    private static byte[] LoadModelBytes(Model model)
    {
      var asset = Resources.Load<TextAsset>(model == Model.Lite ? "hand_landmarker_lite" : "hand_landmarker");
      if (asset == null) return null;
      var bytes = asset.bytes;
      Resources.UnloadAsset(asset);
      return bytes;
    }

    private bool RequestRebuild(Model model, bool retune)
    {
      var bytes = LoadModelBytes(model);
      if (bytes == null)
      {
        SetNotice($"The {model} model is missing from Resources");
        return false;
      }
      lock (_rebuildLock)
      {
        var previous = _pendingRebuild;
        _pendingRebuild = new Rebuild(model, bytes, retune || (previous != null && previous.retune));
      }
      _signal.Set();
      return true;
    }

    // ======================================================================== cameras

    private IEnumerator OpenCamera()
    {
      _status = "Starting camera...";
      var cam = new WebCamTexture(_device.name, requestedWidth, requestedHeight, requestedFps);
      cam.Play();
      var timeout = Time.realtimeSinceStartup + 10f;
      while (cam.width <= 16 && Time.realtimeSinceStartup < timeout)
      {
        yield return null;
      }
      if (cam.width <= 16)
      {
        cam.Stop();
        Destroy(cam);
        _status = "Camera did not start";
        yield break;
      }
      _cam = cam;
      _source = (int)CameraSource.Unity;
      LogCameraModes(_device);
    }

    private void CloseUnityCamera()
    {
      if (_cam == null) return;
      var old = _cam;
      _cam = null; // Update skips frames until a camera runs again
      old.Stop();
      Destroy(old);
    }

    private IEnumerator RestartCamera(int previous)
    {
      SwitchingCamera = true;
      CloseUnityCamera();
      yield return OpenCamera();
      if (_cam == null && previous >= 0)
      {
        Debug.LogWarning("[HandTracker] That camera mode did not start; going back to the previous one");
        ApplyCameraMode(previous);
        PlayerPrefs.SetInt(CameraModeKey, previous);
        PlayerPrefs.Save();
        yield return OpenCamera();
      }
      SwitchingCamera = false;
    }

    /// <summary>Opens the native camera, on trial until it has delivered frames for a few seconds.</summary>
    private IEnumerator StartNative()
    {
      PlayerPrefs.SetInt(SourceTrialKey, 1);
      PlayerPrefs.Save();
      string error = null;
      // Retry for a moment: the previous camera user (WebCamTexture) may still be releasing the device.
      for (var attempt = 0; attempt < 6 && _native == null; attempt++)
      {
        var cam = NdkCamera.Open(requestedWidth, requestedHeight, requestedFps, preferFrontCamera, OnNativeFrame, out error);
        if (cam != null)
        {
          _native = cam;
          break;
        }
        yield return new WaitForSecondsRealtime(0.4f);
      }
      if (_native == null)
      {
        PlayerPrefs.DeleteKey(SourceTrialKey);
        PlayerPrefs.SetInt(SourceKey, 0);
        PlayerPrefs.Save();
        SetNotice("Native camera unavailable: " + error);
        yield break;
      }
      _source = (int)CameraSource.Native;
      _sourceTrial = true;
      _sourceTrialStart = Time.unscaledTime;
      Debug.Log("[HandTracker] Native camera: " + _native.Description);
    }

    private void CloseNative()
    {
      var cam = _native;
      _native = null;
      cam?.Dispose();
    }

    private IEnumerator RestartNative()
    {
      SwitchingCamera = true;
      CloseNative();
      yield return StartNative();
      if (_native == null) yield return SwitchToUnity();
      SwitchingCamera = false;
    }

    private IEnumerator SwitchSource(CameraSource source)
    {
      SwitchingCamera = true;
      if (source == CameraSource.Native)
      {
        CloseUnityCamera();
        yield return new WaitForSecondsRealtime(0.3f);
        yield return StartNative();
        if (_native == null) yield return SwitchToUnity();
        else
        {
          PlayerPrefs.SetInt(SourceKey, 1);
          PlayerPrefs.Save();
        }
      }
      else
      {
        yield return SwitchToUnity();
      }
      SwitchingCamera = false;
    }

    private IEnumerator SwitchToUnity()
    {
      CloseNative();
      _sourceTrial = false;
      PlayerPrefs.SetInt(SourceKey, 0);
      PlayerPrefs.DeleteKey(SourceTrialKey);
      PlayerPrefs.Save();
      _source = (int)CameraSource.Unity;
      if (!_hasDevice) yield break;
      yield return new WaitForSecondsRealtime(0.3f);
      yield return OpenCamera();
    }

    private void OnNativeFrame() => _signal.Set(); // camera thread

    private void LogCameraModes(WebCamDevice device)
    {
      var modes = new System.Text.StringBuilder();
      var supported = device.availableResolutions;
      if (supported == null || supported.Length == 0) modes.Append("not reported");
      else
        foreach (var r in supported) modes.Append(r.width).Append('x').Append(r.height).Append('@').Append(r.refreshRate).Append(' ');
      Debug.Log($"[HandTracker] Camera '{device.name}': asked {requestedWidth}x{requestedHeight}@{requestedFps}, got {_cam.width}x{_cam.height} " +
                $"(rotation {_cam.videoRotationAngle}). Supported modes: {modes}");
    }

    /// <summary>Display rotation (0/90/180/270) relative to the device's natural orientation, as Camera2 needs it.</summary>
    private static int QueryDisplayRotation()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
      try
      {
        using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
        using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
        using var windowManager = activity.Call<AndroidJavaObject>("getWindowManager");
        using var display = windowManager.Call<AndroidJavaObject>("getDefaultDisplay");
        return display.Call<int>("getRotation") * 90;
      }
      catch (Exception e)
      {
        Debug.LogWarning("[HandTracker] Display rotation unknown: " + e.Message);
        return 0;
      }
#else
      return 0;
#endif
    }

    // ======================================================================== per frame (main thread)

    private void Update()
    {
      UpdateStats();
      var tuned = _tunedChoice;
      if (tuned != null)
      {
        _tunedChoice = null;
        PlayerPrefs.SetString(_tuningKey, tuned);
        PlayerPrefs.SetString(_tuningKey + ".summary", _tuningSummary);
        PlayerPrefs.Save();
        Debug.Log($"[HandTracker] Auto tuning chose {tuned} for {SystemInfo.deviceModel}: {_tuningSummary}");
      }
      ConfirmTrials();
      if (Screen.orientation != _lastOrientation)
      {
        _lastOrientation = Screen.orientation;
        _displayRotation = QueryDisplayRotation();
      }

      if (_source == (int)CameraSource.Native)
      {
        UpdateNative();
        return;
      }

      if (_cam != null && _cam.isPlaying && _cam.didUpdateThisFrame) _cameraFrames++;
      if (!_workerReady || _cam == null || !_cam.isPlaying || !_cam.didUpdateThisFrame) return;
      // Every-other-frame tracking: skip alternate camera frames before doing any work on them.
      if (halfRate && (_frameParity = !_frameParity)) return;

      var rotation = ((_cam.videoRotationAngle % 360) + 360) % 360;
      var sideways = rotation == 90 || rotation == 270;
      var uprightW = sideways ? _cam.height : _cam.width;
      var uprightH = sideways ? _cam.width : _cam.height;
      var scale = Mathf.Min(1f, processLongSide / (float)Mathf.Max(uprightW, uprightH));
      var w = Mathf.Max(16, Mathf.RoundToInt(uprightW * scale) & ~1);
      var h = Mathf.Max(16, Mathf.RoundToInt(uprightH * scale) & ~1);
      UpdateCameraInfo((int)CameraSource.Unity, _cam.width, _cam.height, w, h);
      _blitMaterial.SetVector(XformId, BuildTransform(rotation, _cam.videoVerticallyMirrored, mirror, _flipRows));
      _previewFlipped = _flipRows;

      _gpuDirectActive = gpuDirectInput && _backendIsGpu && _gpuDirectError == null && _gpuInitialized;
      if (_gpuDirectActive && _gpuDirectTrialPending)
      {
        // First real use: on trial until it has worked for a few seconds, so a crash in it can't repeat on every start.
        _gpuDirectTrialPending = false;
        _gpuDirectTrial = true;
        _gpuDirectFrames = 0;
        _gpuDirectTrialStart = Time.unscaledTime;
        PlayerPrefs.SetInt(GpuDirectTrialKey, 1);
        PlayerPrefs.Save();
      }
      if (_gpuDirectActive && SubmitGpuFrame(w, h)) return;

      if (_readbackPending) return;
      EnsureRenderTexture(w, h);
      Graphics.Blit(_cam, _rt, _blitMaterial);
      _previewTexture = _rt;
      _pendingTime = Now;
      _write.Ensure(w, h);

      if (SystemInfo.supportsAsyncGPUReadback)
      {
        // Read straight into the buffer MediaPipe will use: no extra copy.
        _readbackPending = true;
        AsyncGPUReadback.RequestIntoNativeArray(ref _write.data, _rt, 0, TextureFormat.RGBA32, _onReadback);
      }
      else
      {
        if (_cpuReadback == null || _cpuReadback.width != w || _cpuReadback.height != h)
        {
          if (_cpuReadback != null) Destroy(_cpuReadback);
          _cpuReadback = new Texture2D(w, h, TextureFormat.RGBA32, false);
        }
        var prev = RenderTexture.active;
        RenderTexture.active = _rt;
        _cpuReadback.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
        RenderTexture.active = prev;
        NativeArray<byte>.Copy(_cpuReadback.GetRawTextureData<byte>(), _write.data);
        Publish(_pendingTime);
      }
    }

    private void UpdateNative()
    {
      var cam = _native;
      if (cam == null) return;
      if (cam.Error != null && !SwitchingCamera)
      {
        SetNotice($"Native camera stopped ({cam.Error}); using Unity's camera.");
        StartCoroutine(SwitchSourceAndClear());
        return;
      }
      UpdateCameraInfo((int)CameraSource.Native, cam.Width, cam.Height, _nativeOutW, _nativeOutH);
      _previewFlipped = true; // the preview texture is filled top row first
      lock (_previewLock)
      {
        if (!_previewFresh) return;
        _previewFresh = false;
        if (_nativePreview == null || _nativePreview.width != _previewW || _nativePreview.height != _previewH)
        {
          if (_nativePreview != null) Destroy(_nativePreview);
          _nativePreview = new Texture2D(_previewW, _previewH, TextureFormat.RGBA32, false) { name = "NativeCameraPreview" };
        }
        _nativePreview.LoadRawTextureData(_previewData);
      }
      _nativePreview.Apply(false);
      _previewTexture = _nativePreview;
    }

    private IEnumerator SwitchSourceAndClear()
    {
      SwitchingCamera = true;
      yield return SwitchToUnity();
      SwitchingCamera = false;
    }

    private void ConfirmTrials()
    {
      if (_retuneRequested && _retuneApplied)
      {
        _retuneRequested = false;
        _retuneApplied = false;
      }
      if (!_retuneRequested && _acceleratorsProven && PlayerPrefs.HasKey(AccelTrialKey))
      {
        PlayerPrefs.DeleteKey(AccelTrialKey);
        PlayerPrefs.Save();
      }
      if (_sourceTrial && _native != null && Time.unscaledTime - _sourceTrialStart > TrialSeconds && DetectionFps > 1f)
      {
        _sourceTrial = false;
        PlayerPrefs.DeleteKey(SourceTrialKey);
        PlayerPrefs.Save();
      }
      if (_gpuDirectTrial)
      {
        if (_gpuDirectError != null)
        {
          SetNotice("Direct GPU input failed (" + _gpuDirectError + "); using readback.");
          _gpuDirectTrial = false;
          PlayerPrefs.DeleteKey(GpuDirectTrialKey);
          PlayerPrefs.Save();
        }
        else if (_gpuDirectFrames > 60 && Time.unscaledTime - _gpuDirectTrialStart > TrialSeconds)
        {
          _gpuDirectTrial = false;
          PlayerPrefs.DeleteKey(GpuDirectTrialKey);
          PlayerPrefs.Save();
        }
      }
    }

    private void UpdateCameraInfo(int source, int camW, int camH, int w, int h)
    {
      if (source == _infoSource && camW == _infoCamW && camH == _infoCamH && w == _infoW && h == _infoH) return;
      _infoSource = source;
      _infoCamW = camW;
      _infoCamH = camH;
      _infoW = w;
      _infoH = h;
      CameraInfo = $"{(source == (int)CameraSource.Native ? "native" : "camera")} {camW}x{camH} > {w}x{h}";
    }

    private void OnReadback(AsyncGPUReadbackRequest request)
    {
      _readbackPending = false;
      if (request.hasError || !_run) return;
      Publish(_pendingTime);
    }

    private void Publish(double captureTime)
    {
      var buffer = _write;
      buffer.captureTime = captureTime;
      lock (_frameLock)
      {
        _write = _ready;
        _ready = buffer;
        _readyFresh = true;
      }
      _signal.Set();
    }

    /// <summary>Copies the newest result into <paramref name="frame"/> if it is newer than <paramref name="lastId"/>.</summary>
    public bool TryGetLatest(HandFrame frame, ref int lastId)
    {
      lock (_resultLock)
      {
        if (_sharedId == lastId) return false;
        frame.CopyFrom(_shared);
        lastId = _sharedId;
      }
      return true;
    }

    // ======================================================================== direct GPU input

    /// <summary>
    ///   A render texture MediaPipe reads directly. Free -> Rendering (Unity blits into it) -> Queued (the blit is
    ///   known to be finished) -> InUse (MediaPipe holds it) -> Free (MediaPipe's release callback).
    /// </summary>
    private sealed class GpuSlot
    {
      public const int Free = 0, Rendering = 1, Queued = 2, InUse = 3;
      public RenderTexture rt;
      public uint name;
      public int width, height;
      public volatile int state;
      public double captureTime;
      public Action<AsyncGPUReadbackRequest> onFence;
    }

    private const int GpuSlotCount = 4;
    private static GpuSlot[] s_gpuSlots;

    /// <summary>Blits the camera into a free slot. Returns false when no slot is free (the caller falls back to readback).</summary>
    private bool SubmitGpuFrame(int w, int h)
    {
      var slot = FreeGpuSlot(w, h);
      if (slot == null)
      {
        if (_gpuNoSlotSince < 0f) _gpuNoSlotSince = Time.unscaledTime;
        else if (Time.unscaledTime - _gpuNoSlotSince > 1.5f) _gpuDirectError = "MediaPipe kept the camera textures";
        return false;
      }
      _gpuNoSlotSince = -1f;
      Graphics.Blit(_cam, slot.rt, _blitMaterial);
      slot.state = GpuSlot.Rendering;
      slot.captureTime = Now;
      _previewTexture = slot.rt;
      // A 1-pixel readback as a fence: its callback means the GPU has finished the blit, so MediaPipe's
      // context (a different GL context sharing the texture) can safely read it.
      AsyncGPUReadback.Request(slot.rt, 0, 0, 1, 0, 1, 0, 1, TextureFormat.RGBA32, slot.onFence);
      return true;
    }

    private GpuSlot FreeGpuSlot(int w, int h)
    {
      if (s_gpuSlots == null || s_gpuSlots[0].width != w || s_gpuSlots[0].height != h)
      {
        if (s_gpuSlots != null)
        {
          foreach (var s in s_gpuSlots)
            if (s.state != GpuSlot.Free) return null; // resize only once MediaPipe released them all
          DestroyGpuSlots();
        }
        s_gpuSlots = new GpuSlot[GpuSlotCount];
        for (var i = 0; i < GpuSlotCount; i++)
        {
          var rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { name = "HandTrackerGpuInput" + i, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
          rt.Create();
          var slot = new GpuSlot { rt = rt, width = w, height = h, name = (uint)rt.GetNativeTexturePtr() };
          slot.onFence = request => OnGpuFence(slot, request);
          s_gpuSlots[i] = slot;
        }
      }
      foreach (var s in s_gpuSlots)
        if (s.state == GpuSlot.Free) return s;
      return null;
    }

    private void OnGpuFence(GpuSlot slot, AsyncGPUReadbackRequest request)
    {
      if (request.hasError || !_run)
      {
        slot.state = GpuSlot.Free;
        return;
      }
      lock (_frameLock)
      {
        if (_gpuReady != null) _gpuReady.state = GpuSlot.Free; // replaced before MediaPipe took it
        slot.state = GpuSlot.Queued;
        _gpuReady = slot;
      }
      _signal.Set();
    }

    private static void DestroyGpuSlots()
    {
      if (s_gpuSlots == null) return;
      foreach (var s in s_gpuSlots)
      {
        if (s?.rt == null) continue;
        s.rt.Release();
        Destroy(s.rt);
      }
      s_gpuSlots = null;
    }

    private static readonly Mediapipe.GlTextureBuffer.DeletionCallback GpuTextureReleased = OnGpuTextureReleased;

    /// <summary>MediaPipe thread: MediaPipe no longer needs the texture.</summary>
    [AOT.MonoPInvokeCallback(typeof(Mediapipe.GlTextureBuffer.DeletionCallback))]
    private static void OnGpuTextureReleased(uint name, IntPtr syncToken)
    {
      // The slot is reused only several frames later, long after MediaPipe's GPU reads, so the token isn't needed.
      if (syncToken != IntPtr.Zero)
      {
        try { new Mediapipe.GlSyncPoint(syncToken).Dispose(); }
        catch (Exception) { /* nothing to free */ }
      }
      var slots = s_gpuSlots;
      if (slots == null) return;
      foreach (var s in slots)
      {
        if (s == null || s.name != name) continue;
        s.state = GpuSlot.Free;
        return;
      }
    }

    // ======================================================================== worker thread

    private enum Kind { Gpu, Nnapi, Xnnpack, TfliteCpu }

    private sealed class Candidate
    {
      public readonly string name;
      public readonly Kind kind;
      public readonly int threads; // XNNPACK only
      public HandLandmarker landmarker;
      public readonly List<float> samples = new List<float>();
      public int handFrames;
      public int frames; // any frames run, hand or not (proves the backend works)

      public Candidate(string name, Kind kind, int threads)
      {
        this.name = name;
        this.kind = kind;
        this.threads = threads;
      }
    }

    private sealed class Rebuild
    {
      public readonly Model model;
      public readonly byte[] bytes;
      public readonly bool retune;
      public Rebuild(Model model, byte[] bytes, bool retune) { this.model = model; this.bytes = bytes; this.retune = retune; }
    }

    private List<Candidate> BuildCandidates(string cached)
    {
      var all = new List<Candidate>();
      switch (inference)
      {
        case Inference.Gpu: all.Add(new Candidate("GPU", Kind.Gpu, 0)); break;
        case Inference.Nnapi: all.Add(new Candidate("NNAPI", Kind.Nnapi, 0)); break;
        case Inference.CpuXnnpack: all.Add(new Candidate($"XNNPACK x{cpuThreads}", Kind.Xnnpack, cpuThreads)); break;
        case Inference.CpuDefault: all.Add(new Candidate("CPU default", Kind.TfliteCpu, -1)); break;
        default:
#if UNITY_ANDROID && !UNITY_EDITOR
          all.Add(new Candidate("GPU", Kind.Gpu, 0));
          all.Add(new Candidate("NNAPI", Kind.Nnapi, 0));
#endif
          var cores = Mathf.Max(1, SystemInfo.processorCount);
          foreach (var t in new[] { 4, 3, 2 })
            if (t <= cores) all.Add(new Candidate($"XNNPACK x{t}", Kind.Xnnpack, t));
          break;
      }
      if (inference == Inference.Auto && _excludedKinds != 0)
      {
        all.RemoveAll(c => (_excludedKinds & (1 << (int)c.kind)) != 0);
        if (all.Count == 0) all.Add(new Candidate("XNNPACK x4", Kind.Xnnpack, 4));
      }
      if (!string.IsNullOrEmpty(cached))
      {
        var match = all.Find(c => c.name == cached);
        if (match != null) return new List<Candidate> { match };
      }
      return all;
    }

    private HandLandmarker CreateLandmarker(byte[] modelBytes, Candidate c)
    {
      var backend = c.kind switch
      {
        Kind.Gpu => BaseOptions.Delegate.GPU,
        Kind.Nnapi => BaseOptions.Delegate.NNAPI,
        Kind.Xnnpack => BaseOptions.Delegate.XNNPACK,
        _ => BaseOptions.Delegate.CPU,
      };
      var options = new HandLandmarkerOptions(
        new BaseOptions(backend, modelAssetBuffer: modelBytes, numThreads: c.threads),
        runningMode: RunningMode.VIDEO,
        numHands: 1,
        minHandDetectionConfidence: minHandDetectionConfidence,
        minHandPresenceConfidence: minHandPresenceConfidence,
        minTrackingConfidence: minTrackingConfidence);
      return HandLandmarker.CreateFromOptions(options, c.kind == Kind.Gpu ? GpuManager.GpuResources : null);
    }

    /// <summary>Creates a landmarker for each candidate; returns the ones that started.</summary>
    private List<Candidate> CreateAll(byte[] modelBytes, List<Candidate> candidates)
    {
      var started = new List<Candidate>();
      foreach (var c in candidates)
      {
        try
        {
          c.landmarker = CreateLandmarker(modelBytes, c);
          started.Add(c);
        }
        catch (Exception e)
        {
          Debug.LogWarning($"[HandTracker] {c.name} failed to start: {e.Message}");
        }
      }
      return started;
    }

    /// <summary>
    ///   Pins this thread to the chosen cores. MediaPipe's executor and XNNPACK threads are created later from this
    ///   thread and inherit the setting.
    /// </summary>
    private void ApplyAffinity()
    {
      var mask = fastCoresOnly ? CpuAffinity.FastCoreMask : CpuAffinity.AllCoreMask;
      var pinned = CpuAffinity.PinCurrentThread(mask);
      _affinityStatus = !fastCoresOnly ? "all cores"
        : pinned ? (mask == CpuAffinity.AllCoreMask ? "all cores (all alike)" : "cores " + CpuAffinity.Description)
        : "pinning unsupported";
    }

    private unsafe void WorkerLoop(byte[] modelBytes, List<Candidate> candidates)
    {
      try
      {
        ApplyAffinity();
        candidates = CreateAll(modelBytes, candidates);
        if (candidates.Count == 0)
        {
          var fallback = new Candidate("XNNPACK x4", Kind.Xnnpack, 4);
          fallback.landmarker = CreateLandmarker(modelBytes, fallback);
          candidates.Add(fallback);
        }
        modelBytes = null;

        var tuning = candidates.Count > 1;
        var turn = 0;
        var active = candidates[0];
        SetBackend(tuning, active);
        if (tuning) _tuningSummary = "measuring...";

        Mediapipe.GlContext glContext = null;
#if UNITY_ANDROID || UNITY_EDITOR_LINUX || UNITY_STANDALONE_LINUX
        if (_gpuInitialized) glContext = GpuManager.GetGlContext();
#endif

        var result = HandLandmarkerResult.Alloc(1);
        var frame = new HandFrame();
        long lastTimestamp = -1;
        var watch = new System.Diagnostics.Stopwatch();
        _status = "Ready";
        _workerReady = true;

        while (_run)
        {
          _signal.WaitOne(250);

          Rebuild rebuild;
          lock (_rebuildLock)
          {
            rebuild = _pendingRebuild;
            _pendingRebuild = null;
          }
          if (rebuild != null && ApplyRebuild(candidates, rebuild))
          {
            tuning = candidates.Count > 1;
            turn = 0;
            active = candidates[0];
            SetBackend(tuning, active);
          }

          if (!TakeFrame(out var cpu, out var gpu, out var captureTime)) continue;

          // VIDEO mode needs strictly increasing timestamps.
          var timestamp = (long)(captureTime * 1000.0);
          if (timestamp <= lastTimestamp) timestamp = lastTimestamp + 1;
          lastTimestamp = timestamp;

          if (tuning) active = candidates[turn++ % candidates.Count];

          watch.Restart();
          bool found;
          int width, height;
          if (gpu != null)
          {
            width = gpu.width;
            height = gpu.height;
            if (active.kind != Kind.Gpu || glContext == null)
            {
              gpu.state = GpuSlot.Free;
              continue;
            }
            try
            {
#if UNITY_ANDROID || UNITY_EDITOR_LINUX || UNITY_STANDALONE_LINUX
              using (var image = new Mediapipe.Image(Mediapipe.Gl.GL_TEXTURE_2D, gpu.name, gpu.width, gpu.height,
                       Mediapipe.GpuBufferFormat.kBGRA32, GpuTextureReleased, glContext))
              {
                found = active.landmarker.TryDetectForVideo(image, timestamp, null, ref result);
              }
              _gpuDirectFrames++;
#else
              found = false;
#endif
            }
            catch (Exception e)
            {
              _gpuDirectError = e.Message;
              gpu.state = GpuSlot.Free;
              Debug.LogWarning("[HandTracker] Direct GPU input failed, back to readback: " + e.Message);
              continue;
            }
          }
          else
          {
            width = cpu.width;
            height = cpu.height;
            using (var image = new Mediapipe.Image(Mediapipe.ImageFormat.Types.Format.Srgba, cpu.width, cpu.height, cpu.width * 4, cpu.pointer, KeepPixels))
            {
              found = active.landmarker.TryDetectForVideo(image, timestamp, null, ref result);
            }
          }
          var ms = (float)watch.Elapsed.TotalMilliseconds;
          _inferenceMs = _inferenceMs <= 0f ? ms : _inferenceMs + (ms - _inferenceMs) * 0.1f;
          active.frames++;
          if (!_acceleratorsProven && candidates.TrueForAll(c => c.frames >= 3)) _acceleratorsProven = true;

          // Auto tuning: time only frames with a tracked hand (the steady-state cost), after a few warm-up frames.
          if (tuning && found)
          {
            if (++active.handFrames > 3) active.samples.Add(ms);
            if (candidates.TrueForAll(c => c.samples.Count >= tuningSamples))
            {
              var best = candidates[0];
              var summary = new System.Text.StringBuilder();
              foreach (var c in candidates)
              {
                c.samples.Sort();
                var median = c.samples[c.samples.Count / 2];
                Debug.Log($"[HandTracker] {c.name}: median {median:0.0} ms");
                summary.Append(summary.Length > 0 ? " · " : "").Append(c.name).Append(' ').Append(median.ToString("0.0"));
                if (median < best.samples[best.samples.Count / 2]) best = c;
              }
              foreach (var c in candidates)
                if (c != best) c.landmarker.Close();
              candidates.RemoveAll(c => c != best);
              active = best;
              tuning = false;
              _tuningSummary = summary.Append(" ms").ToString();
              SetBackend(false, best);
              _tunedChoice = best.name;
            }
          }

          frame.hasHand = found && result.handLandmarks != null && result.handLandmarks.Count > 0
            && result.handWorldLandmarks != null && result.handWorldLandmarks.Count > 0;
          if (frame.hasHand)
          {
            var image2d = result.handLandmarks[0].landmarks;
            var world = result.handWorldLandmarks[0].landmarks;
            for (var i = 0; i < HandFrame.LandmarkCount; i++)
            {
              frame.image[i] = new Vector3(image2d[i].x, image2d[i].y, image2d[i].z);
              frame.world[i] = new Vector3(world[i].x, world[i].y, world[i].z);
            }
          }
          frame.captureTime = captureTime;
          frame.aspect = width / (float)height;

          lock (_resultLock)
          {
            frame.id = ++_sharedId;
            _shared.CopyFrom(frame);
          }
        }
      }
      catch (Exception e)
      {
        _status = "Hand tracking error: " + e.Message;
        Debug.LogException(e);
      }
      finally
      {
        _workerReady = false;
        foreach (var c in candidates) c.landmarker?.Close();
      }
    }

    private void SetBackend(bool tuning, Candidate active)
    {
      _backend = tuning ? "tuning" : active.name;
      _backendIsGpu = !tuning && active.kind == Kind.Gpu;
    }

    /// <summary>
    ///   Worker thread: rebuilds MediaPipe for a model change, a core-pinning change or a retune. The new landmarkers
    ///   are created before the old ones close, so a failure leaves tracking running as it was.
    /// </summary>
    private bool ApplyRebuild(List<Candidate> candidates, Rebuild rebuild)
    {
      var watch = System.Diagnostics.Stopwatch.StartNew();
      ApplyAffinity();
      List<Candidate> wanted;
      if (rebuild.retune)
      {
        wanted = BuildCandidates("");
        if (!_gpuInitialized) wanted.RemoveAll(c => c.kind == Kind.Gpu);
        _acceleratorsProven = false; // the main thread put them on trial in Retune()
        _retuneApplied = true;
      }
      else
      {
        wanted = candidates.ConvertAll(c => new Candidate(c.name, c.kind, c.threads));
      }
      var started = CreateAll(rebuild.bytes, wanted);
      if (started.Count == 0)
      {
        Debug.LogWarning($"[HandTracker] Could not load the {rebuild.model} model; keeping {ActiveModel}");
        _requestedModel = _activeModel;
        return false;
      }
      foreach (var c in candidates) c.landmarker?.Close();
      candidates.Clear();
      candidates.AddRange(started);
      _activeModel = (int)rebuild.model;
      _inferenceMs = 0f;
      if (rebuild.retune) _tuningSummary = "measuring...";
      Debug.Log($"[HandTracker] Rebuilt MediaPipe ({rebuild.model} model, {_affinityStatus}{(rebuild.retune ? ", retuning" : "")}) in {watch.ElapsedMilliseconds} ms");
      return true;
    }

    /// <summary>Worker thread: the newest frame from whichever path is active.</summary>
    private unsafe bool TakeFrame(out FrameBuffer cpu, out GpuSlot gpu, out double captureTime)
    {
      cpu = null;
      gpu = null;
      captureTime = 0;

      if (_source == (int)CameraSource.Native)
      {
        var cam = _native;
        if (cam == null) return false;
        if (halfRate && (NdkCamera.TotalFrames & 1) == 1)
        {
          cam.Skip();
          return false;
        }
        // Rotation to upright for the current screen orientation (Android's Camera.setDisplayOrientation rule).
        var rotation = cam.FrontFacing
          ? (cam.SensorOrientation + _displayRotation) % 360
          : (cam.SensorOrientation - _displayRotation + 360) % 360;
        var sideways = rotation == 90 || rotation == 270;
        var uprightW = sideways ? cam.Height : cam.Width;
        var uprightH = sideways ? cam.Width : cam.Height;
        var scale = Mathf.Min(1f, processLongSide / (float)Mathf.Max(uprightW, uprightH));
        var w = Mathf.Max(16, Mathf.RoundToInt(uprightW * scale) & ~1);
        var h = Mathf.Max(16, Mathf.RoundToInt(uprightH * scale) & ~1);
        _nativeBuffer.Ensure(w, h);
        if (!cam.ConvertLatest((byte*)_nativeBuffer.pointer, w, h, YuvConverter.Matrix(rotation, mirror), out var age)) return false;
        _nativeOutW = w;
        _nativeOutH = h;
        captureTime = Now - age;
        cpu = _nativeBuffer;
        if (PreviewWanted)
        {
          lock (_previewLock)
          {
            if (!_previewData.IsCreated || _previewData.Length != w * h * 4)
            {
              if (_previewData.IsCreated) _previewData.Dispose();
              _previewData = new NativeArray<byte>(w * h * 4, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            }
            NativeArray<byte>.Copy(_nativeBuffer.data, _previewData);
            _previewW = w;
            _previewH = h;
            _previewFresh = true;
          }
        }
        return true;
      }

      lock (_frameLock)
      {
        if (_gpuReady != null)
        {
          gpu = _gpuReady;
          _gpuReady = null;
          gpu.state = GpuSlot.InUse;
          captureTime = gpu.captureTime;
          return true;
        }
        if (!_readyFresh) return false;
        var buffer = _ready;
        _ready = _busy;
        _busy = buffer;
        _readyFresh = false;
        cpu = buffer;
        captureTime = buffer.captureTime;
        return true;
      }
    }

    // The pixel buffers are owned by this class, so MediaPipe must not free them.
    private static readonly Mediapipe.ImageFrame.Deleter KeepPixels = NoDelete;
    [AOT.MonoPInvokeCallback(typeof(Mediapipe.ImageFrame.Deleter))]
    private static void NoDelete(IntPtr _) { }

    // ======================================================================== helpers

    /// <summary>
    ///   GPU readback row order differs between graphics APIs. Draw a known pattern once and look at it,
    ///   so the image handed to MediaPipe is always upright, with no per-platform guessing.
    /// </summary>
    public static bool ReadbackStartsWithBottomRow(Material blitMaterial)
    {
      var probe = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGB32);
      blitMaterial.SetFloat(ProbeId, 1f);
      Graphics.Blit(Texture2D.blackTexture, probe, blitMaterial);
      blitMaterial.SetFloat(ProbeId, 0f);

      // The pattern is white in the top half, black in the bottom half.
      byte firstRow;
      if (SystemInfo.supportsAsyncGPUReadback)
      {
        var req = AsyncGPUReadback.Request(probe, 0, TextureFormat.RGBA32);
        req.WaitForCompletion();
        firstRow = req.hasError ? (byte)0 : req.GetData<byte>()[0];
      }
      else
      {
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        var prev = RenderTexture.active;
        RenderTexture.active = probe;
        tex.ReadPixels(new Rect(0, 0, 4, 4), 0, 0, false);
        RenderTexture.active = prev;
        firstRow = tex.GetRawTextureData<byte>()[0];
        DestroyImmediate(tex);
      }
      if (RenderTexture.active == probe) RenderTexture.active = null; // Blit leaves its target active
      probe.Release();
      DestroyImmediate(probe);
      return firstRow < 128;
    }

    /// <summary>
    ///   Maps a centered output uv to a centered webcam uv. In order: undo the readback row flip,
    ///   mirror like a selfie, undo the camera's rotation (Unity's clockwise videoRotationAngle), undo its vertical flip.
    /// </summary>
    public static Vector4 BuildTransform(int rotationDeg, bool cameraFlippedVertically, bool mirror, bool flipRows)
    {
      var rad = rotationDeg * Mathf.Deg2Rad;
      var cos = Mathf.Round(Mathf.Cos(rad));
      var sin = Mathf.Round(Mathf.Sin(rad));
      // Counter-clockwise rotation.
      float a = cos, b = -sin, c = sin, d = cos;
      if (mirror) { a = -a; c = -c; }                  // multiply on the right by diag(-1, 1)
      if (flipRows) { b = -b; d = -d; }                // multiply on the right by diag(1, -1)
      if (cameraFlippedVertically) { c = -c; d = -d; } // multiply on the left by diag(1, -1)
      return new Vector4(a, b, c, d);
    }

    private void EnsureRenderTexture(int width, int height)
    {
      if (_rt != null && _rt.width == width && _rt.height == height) return;
      if (_rt != null)
      {
        _rt.Release();
        Destroy(_rt);
      }
      _rt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
      {
        name = "HandTrackerInput",
        filterMode = FilterMode.Bilinear,
        wrapMode = TextureWrapMode.Clamp,
      };
      _rt.Create();
    }

    private void UpdateStats()
    {
      int id;
      double capture;
      lock (_resultLock)
      {
        id = _sharedId;
        capture = _shared.captureTime;
      }
      if (id != _lastStatsId)
      {
        _statsCount += id - _lastStatsId;
        _lastStatsId = id;
        var latency = (float)((Now - capture) * 1000.0);
        LatencyMs = LatencyMs <= 0f ? latency : Mathf.Lerp(LatencyMs, latency, 0.1f);
      }
      var elapsed = Time.unscaledTime - _statsStart;
      if (elapsed >= 1f)
      {
        DetectionFps = _statsCount / elapsed;
        var cameraFrames = _source == (int)CameraSource.Native ? NdkCamera.TakeFrameCount() : _cameraFrames;
        CameraFps = cameraFrames / elapsed;
        _statsCount = 0;
        _cameraFrames = 0;
        _statsStart = Time.unscaledTime;
      }
    }

    private void OnApplicationPause(bool paused)
    {
      if (_cam != null)
      {
        if (paused) _cam.Pause();
        else _cam.Play();
      }
      // Android takes the camera away from paused apps: release the native one and reopen it on resume.
      if (paused && _native != null)
      {
        CloseNative();
        _pausedNative = true;
      }
      else if (!paused && _pausedNative)
      {
        _pausedNative = false;
        StartCoroutine(RestartNative());
      }
    }

    private void OnDestroy()
    {
      _run = false;
      _signal.Set();
      var stopped = _worker == null || _worker.Join(2000);
      if (!stopped) Debug.LogWarning("Hand tracking thread did not stop in time.");
      CloseNative();
      AsyncGPUReadback.WaitAllRequests();
      // Only free the pixel buffers once nothing can be reading them.
      if (stopped)
      {
        _write.Free();
        _ready.Free();
        _busy.Free();
        _nativeBuffer.Free();
        lock (_previewLock)
        {
          if (_previewData.IsCreated) _previewData.Dispose();
        }
        DestroyGpuSlots();
        if (_gpuInitialized) GpuManager.Shutdown();
      }
      if (_cam != null) _cam.Stop();
      if (_rt != null) _rt.Release();
      if (_blitMaterial != null) Destroy(_blitMaterial);
      if (_nativePreview != null) Destroy(_nativePreview);
      Mediapipe.Protobuf.ResetLogHandler();
    }

    /// <summary>A native RGBA32 pixel buffer: GPU readback (or the YUV converter) writes into it and MediaPipe reads it, with no copies.</summary>
    private sealed class FrameBuffer
    {
      public NativeArray<byte> data;
      public IntPtr pointer;
      public int width, height;
      public double captureTime;

      public unsafe void Ensure(int w, int h)
      {
        if (w == width && h == height && data.IsCreated) return;
        Free();
        width = w;
        height = h;
        data = new NativeArray<byte>(w * h * 4, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        pointer = (IntPtr)NativeArrayUnsafeUtility.GetUnsafeBufferPointerWithoutChecks(data);
      }

      public void Free()
      {
        if (data.IsCreated) data.Dispose();
        pointer = IntPtr.Zero;
        width = height = 0;
      }
    }
  }
}
