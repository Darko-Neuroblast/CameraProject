using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace HandHunt
{
  /// <summary>The part of the camera image the player can comfortably reach, mapped to the whole screen.</summary>
  [Serializable]
  public struct CalibrationBox
  {
    public Vector2 min;
    public Vector2 max;

    public static CalibrationBox Default => new CalibrationBox { min = new Vector2(0.2f, 0.2f), max = new Vector2(0.8f, 0.8f) };

    public Vector2 Map(Vector2 palm) => new Vector2(
      Mathf.Clamp01((palm.x - min.x) / Mathf.Max(1e-3f, max.x - min.x)),
      Mathf.Clamp01((palm.y - min.y) / Mathf.Max(1e-3f, max.y - min.y)));

    /// <summary>Builds a box from palm positions recorded while the player sweeps their reachable area.</summary>
    public static bool TryFromSamples(List<Vector2> samples, out CalibrationBox box)
    {
      box = Default;
      if (samples.Count < 20) return false;
      var xs = new float[samples.Count];
      var ys = new float[samples.Count];
      for (var i = 0; i < samples.Count; i++)
      {
        xs[i] = samples[i].x;
        ys[i] = samples[i].y;
      }
      Array.Sort(xs);
      Array.Sort(ys);
      // Ignore the most extreme 3% at each side: single bad detections should not stretch the box.
      var lo = Mathf.FloorToInt(samples.Count * 0.03f);
      var hi = samples.Count - 1 - lo;
      var min = new Vector2(xs[lo], ys[lo]);
      var max = new Vector2(xs[hi], ys[hi]);
      var span = max - min;
      if (span.x < 0.08f || span.y < 0.08f) return false;
      // Pull the edges in slightly so the screen edges are reachable without straining.
      var inset = span * 0.04f;
      box = new CalibrationBox { min = min + inset, max = max - inset };
      return true;
    }

    public static CalibrationBox Load()
    {
      if (!PlayerPrefs.HasKey("hh.calib.minx")) return Default;
      return new CalibrationBox
      {
        min = new Vector2(PlayerPrefs.GetFloat("hh.calib.minx"), PlayerPrefs.GetFloat("hh.calib.miny")),
        max = new Vector2(PlayerPrefs.GetFloat("hh.calib.maxx"), PlayerPrefs.GetFloat("hh.calib.maxy")),
      };
    }

    public void Save()
    {
      PlayerPrefs.SetFloat("hh.calib.minx", min.x);
      PlayerPrefs.SetFloat("hh.calib.miny", min.y);
      PlayerPrefs.SetFloat("hh.calib.maxx", max.x);
      PlayerPrefs.SetFloat("hh.calib.maxy", max.y);
      PlayerPrefs.Save();
    }
  }

  /// <summary>
  ///   Turns raw hand frames into what the games need: a steady cursor, open-palm / fist states,
  ///   and which finger the thumb is touching. Runs before the games each frame.
  /// </summary>
  [DefaultExecutionOrder(-50)]
  public sealed class HandInput : MonoBehaviour
  {
    /// <summary>
    ///   How far ahead the cursor is drawn along the hand's current velocity, to hide tracking delay.
    ///   Auto: by the age of the tracking data plus one display frame. Strong: 50 ms more, for the camera's own delay
    ///   that the Unity camera path cannot measure.
    /// </summary>
    public enum Prediction { Off, Auto, Strong }

    [SerializeField] private HandTracker tracker;

    [Header("Cursor")]
    [Tooltip("0 = most responsive, 1 = steadiest. Saved per device and adjustable in the app.")]
    [SerializeField, Range(0f, 1f)] private float smoothing = 0.5f;
    [Tooltip("How fast the 1€ filter stops smoothing as the hand speeds up.")]
    [SerializeField] private float speedResponse = 4f;
    [Tooltip("Seconds. Blends between tracking results so the cursor moves at the screen's frame rate.")]
    [SerializeField] private float displaySmoothing = 0.025f;
    [Tooltip("Seconds without a hand before tracking counts as lost.")]
    [SerializeField] private float lostAfter = 0.3f;

    [Header("Prediction (hides tracking delay; also an in-game setting)")]
    [SerializeField] private Prediction prediction = Prediction.Off;
    [Tooltip("Hz. Smoothing of the hand speed used for prediction: higher reacts faster, lower overshoots less.")]
    [SerializeField] private float velocityCutoff = 6f;
    [Tooltip("Seconds. Upper limit on how far ahead the cursor is drawn.")]
    [SerializeField] private float maxLead = 0.2f;
    [Tooltip("Viewport units. Upper limit on how far prediction moves the cursor.")]
    [SerializeField] private float maxLeadDistance = 0.12f;

    [Header("Landmark smoothing (used for gestures)")]
    [Tooltip("Hz. Cutoff for the 3D hand landmarks when the fingers are still. Lower = steadier gestures.")]
    [SerializeField] private float landmarkMinCutoff = 3f;
    [Tooltip("How quickly smoothing relaxes as fingers move (per m/s), so fast gestures are not delayed.")]
    [SerializeField] private float landmarkSpeedResponse = 20f;

    [Header("Open palm / fist (finger bend, 0 = straight, 1 = fully curled)")]
    [SerializeField] private float straightDegrees = 40f;
    [SerializeField] private float curledDegrees = 200f;
    [SerializeField, Range(0f, 1f)] private float fistEnter = 0.7f;
    [SerializeField, Range(0f, 1f)] private float fistExit = 0.5f;
    [SerializeField, Range(0f, 1f)] private float openEnter = 0.3f;
    [SerializeField, Range(0f, 1f)] private float openExit = 0.45f;
    [Tooltip("Below this average bend the hand still counts as open. Shots aim from the last such moment.")]
    [SerializeField, Range(0f, 1f)] private float relaxedBend = 0.3f;
    [Tooltip("Consecutive tracking results needed to change a gesture. Filters out single-frame glitches.")]
    [SerializeField, Range(1, 4)] private int confirmFrames = 2;

    [Header("Thumb touch (distance in palm lengths)")]
    [SerializeField] private float touchEnter = 0.3f;
    [SerializeField] private float touchExit = 0.42f;

    [Header("Testing")]
    [Tooltip("In the Editor / on desktop, use the mouse when no hand is visible. Click = shoot.")]
    [SerializeField] private bool mouseFallback = true;

    public HandTracker Tracker => tracker;
    public HandFrame Frame { get; } = new HandFrame();
    public bool Tracking { get; private set; }
    public bool UsingMouse { get; private set; }
    /// <summary>True during the Update in which a new tracking result arrived.</summary>
    public bool HasNewFrame { get; private set; }
    /// <summary>Cursor in viewport coordinates (0..1, y up), smoothed for display.</summary>
    public Vector2 Cursor { get; private set; } = new Vector2(0.5f, 0.5f);
    /// <summary>Palm center in camera image coordinates (0..1, y up), before calibration and filtering.</summary>
    public Vector2 RawPalm { get; private set; }

    public bool IsOpen { get; private set; }
    public bool IsFist { get; private set; }
    public bool OpenStarted { get; private set; }
    public bool FistStarted { get; private set; }
    public bool MouseClicked { get; private set; }
    /// <summary>Last time (unscaled) the hand was still open, i.e. just before it started closing.</summary>
    public float LastRelaxedTime { get; private set; }
    /// <summary>Bend per finger, 0 = straight, 1 = curled (index, middle, ring, pinky).</summary>
    public float[] Bend { get; } = new float[4];

    /// <summary>Finger the thumb is touching (0 index .. 3 pinky), or -1.</summary>
    public int TouchedFinger { get; private set; } = -1;
    public bool TouchChanged { get; private set; }
    /// <summary>Thumb-to-fingertip distance per finger, in palm lengths.</summary>
    public float[] TouchDistance { get; } = new float[4];

    public CalibrationBox Calibration
    {
      get => _calibration;
      set
      {
        _calibration = value;
        _calibration.Save();
        _filter.Reset();
      }
    }

    public float Smoothing
    {
      get => smoothing;
      set
      {
        smoothing = Mathf.Clamp01(value);
        PlayerPrefs.SetFloat("hh.smoothing", smoothing);
        ApplySmoothing();
      }
    }

    /// <summary>The 3D world landmarks after smoothing; what the gesture logic actually uses.</summary>
    public Vector3[] SmoothedWorld => _landmarkFilter.Values;

    public Prediction PredictionMode
    {
      get => prediction;
      set
      {
        prediction = value;
        PlayerPrefs.SetInt("hh.prediction", (int)value);
        PlayerPrefs.Save();
      }
    }

    /// <summary>How far ahead (ms) the cursor is currently drawn.</summary>
    public float PredictionMs { get; private set; }

    private CalibrationBox _calibration;
    private OneEuroFilter2 _filter;
    private OneEuroFilterPoints _landmarkFilter;
    private Vector2 _target = new Vector2(0.5f, 0.5f);
    private Vector2 _velocity, _lastTarget;
    private double _lastTargetTime;
    private bool _hasLastTarget;
    private int _lastFrameId;
    private double _lastHandTime = double.NegativeInfinity;
    private int _fistVotes, _openVotes, _touchVotes, _touchCandidate = -1;

    private const int HistorySize = 128;
    private readonly float[] _historyTime = new float[HistorySize];
    private readonly Vector2[] _historyPos = new Vector2[HistorySize];
    private int _historyHead, _historyCount;

    private void Awake()
    {
      if (tracker == null) tracker = FindObjectOfType<HandTracker>();
      _calibration = CalibrationBox.Load();
      smoothing = PlayerPrefs.GetFloat("hh.smoothing", smoothing);
      prediction = (Prediction)Mathf.Clamp(PlayerPrefs.GetInt("hh.prediction", (int)prediction), 0, 2);
      _filter = new OneEuroFilter2(1f, speedResponse);
      _landmarkFilter = new OneEuroFilterPoints(HandFrame.LandmarkCount, landmarkMinCutoff, landmarkSpeedResponse);
      ApplySmoothing();
    }

    private void ApplySmoothing()
    {
      if (_filter == null) return;
      // Still-hand cutoff from 4 Hz (responsive) down to 0.4 Hz (very steady).
      _filter.minCutoff = Mathf.Lerp(4f, 0.4f, smoothing);
      _filter.beta = speedResponse;
    }

    private void Update()
    {
      HasNewFrame = OpenStarted = FistStarted = TouchChanged = MouseClicked = false;

      if (tracker != null && tracker.TryGetLatest(Frame, ref _lastFrameId))
      {
        HasNewFrame = true;
        if (Frame.hasHand) ProcessHand(Frame);
      }

      var wasTracking = Tracking;
      Tracking = HandTracker.Now - _lastHandTime < lostAfter;
      if (!Tracking && wasTracking) ResetGestures();

      UsingMouse = false;
      if (Tracking)
      {
        var k = displaySmoothing <= 0f ? 1f : 1f - Mathf.Exp(-Time.unscaledDeltaTime / displaySmoothing);
        Cursor = Vector2.Lerp(Cursor, PredictedTarget(), k);
      }
      else
      {
        PredictionMs = 0f;
        UpdateMouseFallback();
      }
      PushHistory(Time.unscaledTime, Cursor);
    }

    /// <summary>
    ///   The filtered hand position moved ahead along its velocity by the age of the tracking data (plus one display
    ///   frame), so the cursor shows where the hand is now rather than where it was when the camera saw it.
    /// </summary>
    private Vector2 PredictedTarget()
    {
      if (prediction == Prediction.Off || !_hasLastTarget)
      {
        PredictionMs = 0f;
        return _target;
      }
      var lead = (float)(HandTracker.Now - _lastTargetTime) + Time.unscaledDeltaTime;
      if (prediction == Prediction.Strong) lead += 0.05f;
      lead = Mathf.Clamp(lead, 0f, prediction == Prediction.Strong ? maxLead + 0.05f : maxLead);
      PredictionMs = lead * 1000f;
      var offset = Vector2.ClampMagnitude(_velocity * lead, maxLeadDistance);
      return new Vector2(Mathf.Clamp01(_target.x + offset.x), Mathf.Clamp01(_target.y + offset.y));
    }

    private void ProcessHand(HandFrame frame)
    {
      if (HandTracker.Now - _lastHandTime >= lostAfter)
      {
        // Hand reacquired: jump straight to it instead of gliding from where it was lost.
        _filter.Reset();
        _landmarkFilter.Reset();
        _target = Cursor = _calibration.Map(HandPose.PalmCenter(frame.image));
        _velocity = Vector2.zero;
        _hasLastTarget = false;
      }
      _lastHandTime = frame.captureTime;

      RawPalm = HandPose.PalmCenter(frame.image);
      _target = _filter.Filter(_calibration.Map(RawPalm), frame.captureTime);

      // Hand velocity for prediction, from consecutive filtered positions (low-passed so jitter isn't amplified).
      if (_hasLastTarget)
      {
        var dt = (float)(frame.captureTime - _lastTargetTime);
        if (dt > 1e-3f) _velocity = Vector2.Lerp(_velocity, (_target - _lastTarget) / dt, OneEuroFilter2.Alpha(velocityCutoff, dt));
      }
      _lastTarget = _target;
      _lastTargetTime = frame.captureTime;
      _hasLastTarget = true;

      _landmarkFilter.minCutoff = landmarkMinCutoff;
      _landmarkFilter.beta = landmarkSpeedResponse;
      var world = _landmarkFilter.Filter(frame.world, frame.captureTime);
      UpdateOpenAndFist(world);
      UpdateThumbTouch(world);
    }

    private void UpdateOpenAndFist(Vector3[] world)
    {
      float sum = 0f, min = 1f, max = 0f;
      for (var f = 0; f < 4; f++)
      {
        var b = Mathf.InverseLerp(straightDegrees, curledDegrees, HandPose.FingerBendDegrees(world, f));
        Bend[f] = b;
        sum += b;
        min = Mathf.Min(min, b);
        max = Mathf.Max(max, b);
      }
      var mean = sum / 4f;

      // Hysteresis: harder to enter a state than to stay in it, so borderline poses don't flicker.
      var fistNow = IsFist ? mean > fistExit : mean > fistEnter && min > fistEnter - 0.2f;
      var openNow = IsOpen ? max < openExit : max < openEnter;

      if (Vote(fistNow, IsFist, ref _fistVotes))
      {
        IsFist = fistNow;
        FistStarted = fistNow;
      }
      if (Vote(openNow, IsOpen, ref _openVotes))
      {
        IsOpen = openNow;
        OpenStarted = openNow;
      }
      if (mean < relaxedBend) LastRelaxedTime = Time.unscaledTime;
    }

    private void UpdateThumbTouch(Vector3[] world)
    {
      var palm = HandPose.PalmSize(world);
      var best = 0;
      for (var f = 0; f < 4; f++)
      {
        TouchDistance[f] = HandPose.ThumbToFingertip(world, f, palm);
        if (TouchDistance[f] < TouchDistance[best]) best = f;
      }

      int candidate;
      if (TouchedFinger >= 0 && TouchDistance[TouchedFinger] < touchExit && (best == TouchedFinger || TouchDistance[best] >= touchEnter))
        candidate = TouchedFinger;
      else
        candidate = TouchDistance[best] < touchEnter ? best : -1;

      if (candidate == TouchedFinger)
      {
        _touchVotes = 0;
        return;
      }
      if (candidate != _touchCandidate)
      {
        _touchCandidate = candidate;
        _touchVotes = 0;
      }
      if (++_touchVotes >= confirmFrames)
      {
        TouchedFinger = candidate;
        TouchChanged = true;
        _touchVotes = 0;
      }
    }

    private bool Vote(bool wanted, bool current, ref int votes)
    {
      if (wanted == current)
      {
        votes = 0;
        return false;
      }
      if (++votes < confirmFrames) return false;
      votes = 0;
      return true;
    }

    private void ResetGestures()
    {
      IsOpen = IsFist = false;
      _fistVotes = _openVotes = _touchVotes = 0;
      _touchCandidate = -1;
      if (TouchedFinger != -1)
      {
        TouchedFinger = -1;
        TouchChanged = true;
      }
      for (var f = 0; f < 4; f++) Bend[f] = 0f;
    }

    private void UpdateMouseFallback()
    {
      if (!mouseFallback) return;
#if UNITY_EDITOR || UNITY_STANDALONE
      var mouse = Input.mousePosition;
      if (mouse.x < 0 || mouse.y < 0 || mouse.x > Screen.width || mouse.y > Screen.height) return;
      UsingMouse = true;
      Cursor = new Vector2(mouse.x / Screen.width, mouse.y / Screen.height);
      var overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
      MouseClicked = Input.GetMouseButtonDown(0) && !overUi;
#endif
    }

    private void PushHistory(float time, Vector2 position)
    {
      _historyTime[_historyHead] = time;
      _historyPos[_historyHead] = position;
      _historyHead = (_historyHead + 1) % HistorySize;
      _historyCount = Mathf.Min(_historyCount + 1, HistorySize);
    }

    /// <summary>Where the on-screen cursor was at <paramref name="time"/> (unscaled seconds), interpolated.</summary>
    public Vector2 CursorAt(float time)
    {
      if (_historyCount == 0) return Cursor;
      var newer = (_historyHead - 1 + HistorySize) % HistorySize;
      for (var n = 1; n < _historyCount; n++)
      {
        var older = (newer - 1 + HistorySize) % HistorySize;
        if (_historyTime[older] <= time)
        {
          var span = _historyTime[newer] - _historyTime[older];
          var t = span > 1e-5f ? (time - _historyTime[older]) / span : 1f;
          return Vector2.Lerp(_historyPos[older], _historyPos[newer], Mathf.Clamp01(t));
        }
        newer = older;
      }
      return _historyPos[newer];
    }
  }
}
