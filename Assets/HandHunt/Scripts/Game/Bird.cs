using UnityEngine;

namespace HandHunt
{
  /// <summary>One bird: flies between random waypoints, and when hit, freezes briefly and tumbles down.</summary>
  public sealed class Bird : MonoBehaviour
  {
    public enum State { Idle, Flying, Hit, Falling }

    private const float HitPause = 0.35f;
    private const float Gravity = 14f;
    private const float FlapFramesPerSecond = 10f;
    private const float MaxTilt = 30f;

    public State Current { get; private set; } = State.Idle;
    public bool Shootable => Current == State.Flying;

    private BirdGame _game;
    private SpriteRenderer _renderer;
    private Sprite[] _frames;
    private Vector2 _from, _to;
    private float _segmentTime, _segmentDuration;
    private float _speed, _alive, _stateTime, _fallSpeed, _spin, _flap, _tilt, _targetTilt;
    private bool _escaping;

    public void Init(BirdGame game, int sortingOrder)
    {
      _game = game;
      _renderer = Art.AddRenderer(gameObject, sortingOrder);
      gameObject.SetActive(false);
    }

    public void Launch(Vector2 start, int palette, float speed)
    {
      _frames = Art.Bird(palette);
      _renderer.sprite = _frames[1];
      _speed = speed;
      _alive = 0f;
      _escaping = false;
      _tilt = 0f;
      transform.SetPositionAndRotation(start, Quaternion.identity);
      Current = State.Flying;
      gameObject.SetActive(true);
      BeginSegment(_game.NextWaypoint(start));
    }

    public void Shoot()
    {
      if (!Shootable) return;
      Current = State.Hit;
      _stateTime = 0f;
      _renderer.sprite = _frames[3];
      transform.rotation = Quaternion.identity;
    }

    public void Hide()
    {
      Current = State.Idle;
      gameObject.SetActive(false);
    }

    private void BeginSegment(Vector2 to)
    {
      _from = transform.position;
      _to = to;
      _segmentTime = 0f;
      _segmentDuration = Mathf.Max(0.15f, Vector2.Distance(_from, _to) / _speed);

      var dir = _to - _from;
      var facingLeft = dir.x < 0f;
      _renderer.flipX = facingLeft;
      var climb = Mathf.Atan2(dir.y, Mathf.Abs(dir.x)) * Mathf.Rad2Deg;
      _targetTilt = Mathf.Clamp(climb, -MaxTilt, MaxTilt) * (facingLeft ? -1f : 1f);
    }

    private void Update()
    {
      var dt = Time.deltaTime;
      switch (Current)
      {
        case State.Flying:
          _alive += dt;
          _segmentTime += dt;
          var t = Mathf.Clamp01(_segmentTime / _segmentDuration);
          transform.position = Vector2.Lerp(_from, _to, t);

          _tilt = Mathf.MoveTowardsAngle(_tilt, _targetTilt, 240f * dt);
          transform.rotation = Quaternion.Euler(0f, 0f, _tilt);

          // Ping-pong through up / level / down / level; flap faster while climbing.
          _flap += dt * FlapFramesPerSecond * (_to.y > _from.y ? 1.4f : 1f);
          var step = (int)_flap % 4;
          _renderer.sprite = _frames[step == 3 ? 1 : step];

          if (t >= 1f) NextSegment();
          break;

        case State.Hit:
          _stateTime += dt;
          if (_stateTime >= HitPause)
          {
            Current = State.Falling;
            _fallSpeed = 0f;
            _spin = Random.Range(0, 2) == 0 ? -540f : 540f;
          }
          break;

        case State.Falling:
          _fallSpeed += Gravity * dt;
          transform.position += Vector3.down * (_fallSpeed * dt);
          transform.Rotate(0f, 0f, _spin * dt);
          if (transform.position.y < _game.FallFloor)
          {
            Hide();
            _game.OnBirdDown();
          }
          break;
      }
    }

    private void NextSegment()
    {
      if (_escaping)
      {
        Hide();
        _game.OnBirdEscaped();
        return;
      }
      if (_game.FleeAfterSeconds > 0f && _alive >= _game.FleeAfterSeconds)
      {
        _escaping = true;
        BeginSegment(new Vector2(transform.position.x, _game.EscapeHeight));
        return;
      }
      BeginSegment(_game.NextWaypoint(_to));
    }
  }
}
