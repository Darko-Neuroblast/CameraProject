using UnityEngine;
using UnityEngine.UI;

namespace HandHunt
{
  /// <summary>
  ///   Thumb-opposition exercise: touch the thumb to the index, middle, ring and pinky fingertips in order,
  ///   as fast as possible. Touching the wrong finger ends the attempt.
  /// </summary>
  public sealed class FingerSequence : MonoBehaviour
  {
    private enum State { Waiting, Running, Complete, Wrong }

    [SerializeField] private HandInput input;
    [Tooltip("Abandon an attempt after this many seconds without progress. 0 = never.")]
    [SerializeField] private float stallTimeout = 15f;

    private static readonly Color Idle = new Color(1f, 1f, 1f, 0.18f);
    private static readonly Color Done = new Color(0.3f, 0.75f, 0.85f);

    private bool _built;
    private Canvas _canvas;
    private Text _instruction, _timer, _result, _best;
    private readonly Image[] _dots = new Image[4];
    private readonly Image[] _rings = new Image[4];
    private readonly Text[] _distances = new Text[4];

    private State _state;
    private int _next;       // finger expected next (0..3)
    private float _startTime, _lastProgress, _finalTime;
    private float _bestTime;
    private int _shownTenths = -1;
    private float _shownBest = -1f;
    private readonly int[] _shownDistance = { -2, -2, -2, -2 };
    private static readonly string[] NextFingerText =
    {
      "Now touch your index finger", "Now touch your middle finger", "Now touch your ring finger", "Now touch your pinky finger",
    };

    private void Awake()
    {
      if (input == null) input = FindObjectOfType<HandInput>();
    }

    public void Begin()
    {
      if (!_built) Build();
      _bestTime = PlayerPrefs.GetFloat("hh.sequence.best", 0f);
      SetState(State.Waiting);
    }

    private void OnEnable()
    {
      if (_canvas != null) _canvas.enabled = true;
    }

    private void OnDisable()
    {
      if (_canvas != null) _canvas.enabled = false;
    }

    private void Build()
    {
      _built = true;
      _canvas = Ui.CreateCanvas("Finger Sequence UI", 5, transform);
      var root = _canvas.transform;
      var center = new Vector2(0.5f, 0.5f);

      Ui.CreateLabel("Title", root, new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(1600f, 90f), "Finger Sequence", 72, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
      _instruction = Ui.CreateLabel("Instruction", root, new Vector2(0.5f, 1f), new Vector2(0f, -240f), new Vector2(1600f, 60f), "", 38, TextAnchor.MiddleCenter, Ui.Muted);

      for (var f = 0; f < 4; f++)
      {
        var x = -390f + f * 260f;
        _rings[f] = Ui.AddImage(Ui.CreateRect("Next " + f, root, center, new Vector2(x, 60f), new Vector2(236f, 236f)), Ui.Accent, Art.RingSprite);
        _dots[f] = Ui.AddImage(Ui.CreateRect("Finger " + f, root, center, new Vector2(x, 60f), new Vector2(196f, 196f)), Idle, Art.Circle);
        Ui.CreateLabel("Number " + f, root, center, new Vector2(x, 60f), new Vector2(196f, 196f), (f + 1).ToString(), 84, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
        Ui.CreateLabel("Name " + f, root, center, new Vector2(x, -95f), new Vector2(240f, 50f), HandPose.FingerNames[f], 38, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
        _distances[f] = Ui.CreateLabel("Distance " + f, root, center, new Vector2(x, -140f), new Vector2(240f, 40f), "", 26, TextAnchor.MiddleCenter, Ui.Muted);
      }

      _timer = Ui.CreateLabel("Timer", root, center, new Vector2(0f, -260f), new Vector2(800f, 130f), "0.0 s", 110, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
      _result = Ui.CreateLabel("Result", root, center, new Vector2(0f, -360f), new Vector2(1600f, 60f), "", 44, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
      _best = Ui.CreateLabel("Best", root, new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(800f, 50f), "", 32, TextAnchor.LowerCenter, Ui.Muted);
    }

    private void Update()
    {
      if (!_built || input == null) return;
      var now = Time.unscaledTime;

      if (input.TouchChanged && input.TouchedFinger >= 0) OnTouch(input.TouchedFinger, now);
      if (_state == State.Running && stallTimeout > 0f && now - _lastProgress > stallTimeout) SetState(State.Waiting);

      // Instruction and timer.
      if (!input.Tracking)
        _instruction.text = "Show your hand to the camera";
      else if (_state == State.Running)
        _instruction.text = NextFingerText[_next];
      else
        _instruction.text = "Touch your thumb to each fingertip in order. Start with the index finger.";

      // Strings are rebuilt only when the displayed value changes.
      var elapsed = _state == State.Running ? now - _startTime : _finalTime;
      var tenths = Mathf.FloorToInt(elapsed * 10f);
      if (tenths != _shownTenths)
      {
        _shownTenths = tenths;
        _timer.text = $"{tenths / 10f:0.0} s";
      }
      if (_bestTime != _shownBest)
      {
        _shownBest = _bestTime;
        _best.text = _bestTime > 0f ? $"Best: {_bestTime:0.00} s" : "";
      }

      for (var f = 0; f < 4; f++)
      {
        var touching = input.Tracking && input.TouchedFinger == f;
        var completed = (_state == State.Running && f < _next) || _state == State.Complete;
        _dots[f].color = touching ? Ui.Good : completed ? Done : Idle;
        var expected = _state == State.Running ? f == _next : f == 0 && _state != State.Complete;
        _rings[f].enabled = expected && input.Tracking;
        var hundredths = input.Tracking ? Mathf.RoundToInt(input.TouchDistance[f] * 100f) : -1;
        if (hundredths != _shownDistance[f])
        {
          _shownDistance[f] = hundredths;
          _distances[f].text = hundredths < 0 ? "" : (hundredths / 100f).ToString("0.00");
        }
      }
    }

    private void OnTouch(int finger, float now)
    {
      if (_state != State.Running)
      {
        if (finger != 0) return;
        _startTime = _lastProgress = now;
        _next = 1;
        SetState(State.Running);
        return;
      }

      if (finger == _next)
      {
        _lastProgress = now;
        if (_next == 3)
        {
          _finalTime = now - _startTime;
          var record = _bestTime <= 0f || _finalTime < _bestTime;
          if (record)
          {
            _bestTime = _finalTime;
            PlayerPrefs.SetFloat("hh.sequence.best", _bestTime);
            PlayerPrefs.Save();
          }
          SetState(State.Complete);
          _result.text = record ? $"Complete in {_finalTime:0.00} s. New best!" : $"Complete in {_finalTime:0.00} s";
          return;
        }
        _next++;
      }
      else if (finger != _next - 1)
      {
        // Re-touching the finger just completed is fine; anything else breaks the sequence.
        _finalTime = now - _startTime;
        SetState(State.Wrong);
        _result.text = $"That was the {HandPose.FingerNames[finger].ToLower()} finger. Touch the index finger to try again.";
      }
    }

    private void SetState(State state)
    {
      _state = state;
      if (state == State.Waiting)
      {
        _finalTime = 0f;
        _result.text = "";
      }
      _result.color = state == State.Wrong ? Ui.Bad : Ui.Good;
    }
  }
}
