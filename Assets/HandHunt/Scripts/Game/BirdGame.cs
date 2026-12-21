using UnityEngine;
using UnityEngine.UI;

namespace HandHunt
{
  /// <summary>
  ///   The shooting game. Open your palm to reload, close it into a fist to shoot at the cursor.
  ///   Shots land where the cursor was just before the hand started closing, so the closing motion
  ///   itself does not pull the aim off target.
  /// </summary>
  public sealed class BirdGame : MonoBehaviour
  {
    [SerializeField] private HandInput input;

    [Header("Birds")]
    [SerializeField, Range(1, 5)] private int birdsPerWave = 2;
    [Tooltip("World units per second (the screen is 10 units tall).")]
    [SerializeField] private float birdSpeed = 2.4f;
    [SerializeField] private float speedIncreasePerWave = 0f;
    [Tooltip("Birds fly away after this many seconds. 0 = they stay until hit.")]
    [SerializeField] private float fleeAfterSeconds = 0f;
    [SerializeField] private float minWaypointDistance = 3f;

    [Header("Shooting")]
    [Tooltip("World units around a bird's center that count as a hit.")]
    [SerializeField] private float hitRadius = 0.7f;
    [Tooltip("Extra forgiveness added to the hit radius.")]
    [SerializeField] private float aimAssist = 0f;
    [Tooltip("Seconds. Upper limit on how far back in time a shot may take its aim.")]
    [SerializeField] private float maxAimLookback = 0.25f;

    [Header("Pacing")]
    [SerializeField] private float pauseBetweenWaves = 1.5f;

    public float FleeAfterSeconds => fleeAfterSeconds;
    public float FallFloor => -_halfHeight - 1f;
    public float EscapeHeight => _halfHeight + 1.5f;

    private const int MaxBirds = 5;

    private Camera _camera;
    private bool _built;
    private float _halfWidth, _halfHeight, _groundY;
    private Rect _flyArea;
    private Bird[] _birds;
    private Transform[] _clouds;
    private float[] _cloudSpeeds;
    private SpriteRenderer _crosshair, _burst;
    private float _burstUntil;
    private Canvas _hud;
    private Text _scoreText, _bannerText, _hintText;

    private int _wave, _hits, _shots, _launched, _resolved, _toLaunch;
    private float _nextLaunchAt, _nextWaveAt = -1f, _bannerUntil;
    private bool _armed;
    private long _shownScoreKey = -1;

    private void Awake()
    {
      if (input == null) input = FindObjectOfType<HandInput>();
    }

    public void Begin()
    {
      if (!_built) Build();
      foreach (var bird in _birds) bird.Hide();
      _wave = _hits = _shots = _launched = _resolved = _toLaunch = 0;
      _shownScoreKey = -1;
      _armed = false;
      _nextWaveAt = Time.time + 0.8f;
      ShowBanner("Get ready!", 1.2f);
    }

    private void OnEnable()
    {
      if (_hud != null) _hud.enabled = true;
    }

    private void OnDisable()
    {
      if (_hud != null) _hud.enabled = false;
    }

    private void Build()
    {
      _built = true;
      _camera = Camera.main;
      _halfHeight = _camera.orthographicSize;
      _halfWidth = _halfHeight * _camera.aspect;
      var width = _halfWidth * 2f * 1.04f;

      // Background, back to front.
      var sky = AddSprite("Sky", Art.VerticalGradient("sky", new Color(0.36f, 0.62f, 0.86f), new Color(0.99f, 0.86f, 0.72f)), 0);
      sky.transform.localScale = new Vector3(width * 64f, _halfHeight * 2f * 1.04f, 1f);

      _clouds = new Transform[3];
      _cloudSpeeds = new float[3];
      for (var i = 0; i < _clouds.Length; i++)
      {
        var cloud = AddSprite("Cloud", Art.Cloud, 1);
        cloud.transform.position = new Vector3(Random.Range(-_halfWidth, _halfWidth), Random.Range(_halfHeight * 0.2f, _halfHeight * 0.8f), 0f);
        cloud.transform.localScale = Vector3.one * Random.Range(0.7f, 1.1f);
        _clouds[i] = cloud.transform;
        _cloudSpeeds[i] = Random.Range(0.12f, 0.3f);
      }

      var farHills = AddSprite("Far hills", Art.Hills("far_hills", 320, 48, 26f, 14f, 1.3f, new Color32(150, 150, 205, 255), new Color32(170, 170, 222, 255), false), 2);
      var nearHills = AddSprite("Near hills", Art.Hills("near_hills", 320, 36, 18f, 10f, 4.1f, new Color32(86, 150, 140, 255), new Color32(104, 172, 156, 255), false), 3);
      var ground = AddSprite("Meadow", Art.Hills("meadow", 320, 28, 16f, 4f, 7.7f, new Color32(92, 170, 76, 255), new Color32(132, 204, 92, 255), true), 10);
      var spriteWidth = 320f / 16f;
      foreach (var layer in new[] { farHills, nearHills, ground })
      {
        layer.transform.position = new Vector3(0f, -_halfHeight, 0f);
        layer.transform.localScale = Vector3.one * (width / spriteWidth);
      }
      _groundY = -_halfHeight + 16f / 16f * (width / spriteWidth);
      _flyArea = Rect.MinMaxRect(-_halfWidth + 1f, _groundY + 1f, _halfWidth - 1f, _halfHeight - 1.6f);

      _birds = new Bird[MaxBirds];
      for (var i = 0; i < MaxBirds; i++)
      {
        var go = new GameObject("Bird " + i);
        go.transform.SetParent(transform, false);
        _birds[i] = go.AddComponent<Bird>();
        _birds[i].Init(this, 5);
      }

      _burst = AddSprite("Shot", Art.Burst, 20);
      _burst.enabled = false;
      _crosshair = AddSprite("Crosshair", Art.Crosshair, 30);

      _hud = Ui.CreateCanvas("Bird HUD", 5, transform);
      _scoreText = Ui.CreateLabel("Score", _hud.transform, new Vector2(1f, 1f), new Vector2(-40f, -30f), new Vector2(900f, 60f), "", 40, TextAnchor.UpperRight, Color.white, FontStyle.Bold);
      _scoreText.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2f, -2f);
      _bannerText = Ui.CreateLabel("Banner", _hud.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1400f, 140f), "", 88, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
      _bannerText.gameObject.AddComponent<Outline>().effectDistance = new Vector2(3f, -3f);
      _hintText = Ui.CreateLabel("Hint", _hud.transform, new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(1400f, 50f), "", 32, TextAnchor.LowerCenter, Color.white);
      _hintText.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2f, -2f);
    }

    private SpriteRenderer AddSprite(string name, Sprite sprite, int order)
    {
      var go = new GameObject(name);
      go.transform.SetParent(transform, false);
      var r = Art.AddRenderer(go, order);
      r.sprite = sprite;
      return r;
    }

    private void Update()
    {
      if (!_built || input == null) return;
      var now = Time.time;

      UpdateClouds();
      UpdateAimAndShooting();

      if (_burst.enabled && Time.unscaledTime >= _burstUntil) _burst.enabled = false;

      // Staggered launches, then the next wave once every bird is resolved.
      if (_toLaunch > 0 && now >= _nextLaunchAt) LaunchBird();
      if (_nextWaveAt < 0f && _launched > 0 && _toLaunch == 0 && _resolved >= _launched)
      {
        ShowBanner($"Wave {_wave} cleared!", pauseBetweenWaves);
        _nextWaveAt = now + pauseBetweenWaves;
      }
      if (_nextWaveAt >= 0f && now >= _nextWaveAt) StartWave();

      _bannerText.enabled = Time.unscaledTime < _bannerUntil;
      // Rebuild the score string only when the score changes.
      var scoreKey = (_wave * 100000 + _shots) * 100000 + _hits;
      if (scoreKey != _shownScoreKey)
      {
        _shownScoreKey = scoreKey;
        var accuracy = _shots > 0 ? Mathf.RoundToInt(100f * _hits / _shots) : 0;
        _scoreText.text = $"Wave {Mathf.Max(1, _wave)}     Hits {_hits} / {_shots}  ({accuracy}%)";
      }
    }

    private void UpdateAimAndShooting()
    {
      var world = ViewportToWorld(input.Cursor);
      _crosshair.transform.position = world;

      if (input.Tracking)
      {
        if (input.IsOpen) _armed = true;
        if (input.FistStarted && _armed)
        {
          _armed = false;
          var aimTime = Mathf.Max(input.LastRelaxedTime, Time.unscaledTime - maxAimLookback);
          Shoot(ViewportToWorld(input.CursorAt(aimTime)));
        }
        _crosshair.color = _armed ? Ui.Good : Ui.Bad;
        _hintText.text = _armed ? "Close your hand to shoot" : "Open your hand to reload";
      }
      else if (input.UsingMouse)
      {
        if (input.MouseClicked) Shoot(world);
        _crosshair.color = Color.white;
        _hintText.text = "Mouse mode (no hand visible): click to shoot";
      }
      else
      {
        _crosshair.color = new Color(1f, 1f, 1f, 0.35f);
        _hintText.text = "Show your hand to the camera";
      }
    }

    private void Shoot(Vector2 point)
    {
      _shots++;
      _burst.transform.position = point;
      _burst.enabled = true;
      _burstUntil = Time.unscaledTime + 0.12f;

      Bird target = null;
      var best = hitRadius + aimAssist;
      foreach (var bird in _birds)
      {
        if (!bird.Shootable) continue;
        var d = Vector2.Distance(point, bird.transform.position);
        if (d <= best)
        {
          best = d;
          target = bird;
        }
      }
      if (target == null) return;
      target.Shoot();
      _hits++;
    }

    private void StartWave()
    {
      _wave++;
      _nextWaveAt = -1f;
      _launched = _resolved = 0;
      _toLaunch = birdsPerWave;
      _nextLaunchAt = Time.time;
    }

    private void LaunchBird()
    {
      foreach (var bird in _birds)
      {
        if (bird.Current != Bird.State.Idle) continue;
        var start = new Vector2(Random.Range(_flyArea.xMin, _flyArea.xMax), _groundY - 0.8f);
        var speed = (birdSpeed + speedIncreasePerWave * (_wave - 1)) * Random.Range(0.85f, 1.15f);
        bird.Launch(start, Random.Range(0, Art.BirdPalettes.Length), speed);
        _launched++;
        _toLaunch--;
        _nextLaunchAt = Time.time + 0.5f;
        return;
      }
      _nextLaunchAt = Time.time + 0.2f; // all birds still busy falling, try again shortly
    }

    /// <summary>A random point in the flying area, at least <c>minWaypointDistance</c> away when possible.</summary>
    public Vector2 NextWaypoint(Vector2 from)
    {
      var candidate = from;
      var needed = Mathf.Min(minWaypointDistance, 0.5f * Mathf.Min(_flyArea.width, _flyArea.height));
      for (var i = 0; i < 12; i++)
      {
        candidate = new Vector2(Random.Range(_flyArea.xMin, _flyArea.xMax), Random.Range(_flyArea.yMin, _flyArea.yMax));
        if (Vector2.Distance(candidate, from) >= needed) break;
      }
      return candidate;
    }

    public void OnBirdDown() => _resolved++;
    public void OnBirdEscaped() => _resolved++;

    private void ShowBanner(string text, float seconds)
    {
      _bannerText.text = text;
      _bannerUntil = Time.unscaledTime + seconds;
    }

    private void UpdateClouds()
    {
      for (var i = 0; i < _clouds.Length; i++)
      {
        var p = _clouds[i].position;
        p.x += _cloudSpeeds[i] * Time.deltaTime;
        if (p.x > _halfWidth + 3f) p.x = -_halfWidth - 3f;
        _clouds[i].position = p;
      }
    }

    private Vector2 ViewportToWorld(Vector2 viewport)
      => new Vector2(Mathf.Lerp(-_halfWidth, _halfWidth, viewport.x), Mathf.Lerp(-_halfHeight, _halfHeight, viewport.y)) + (Vector2)_camera.transform.position;
  }
}
