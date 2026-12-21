using UnityEngine;

namespace HandHunt
{
  /// <summary>
  ///   1€ filter (Casiez et al., CHI 2012) for a 2D point: strong smoothing when the hand is still
  ///   (no jitter) and little smoothing when it moves fast (little lag). Uses the real time between samples.
  /// </summary>
  public sealed class OneEuroFilter2
  {
    /// <summary>Cutoff frequency (Hz) when still. Lower = steadier.</summary>
    public float minCutoff;
    /// <summary>How quickly the cutoff rises with speed. Higher = less lag on fast moves.</summary>
    public float beta;
    /// <summary>Cutoff (Hz) for the speed estimate.</summary>
    public float derivativeCutoff = 1f;

    private bool _initialized;
    private Vector2 _value, _derivative;
    private double _lastTime;

    public OneEuroFilter2(float minCutoff, float beta)
    {
      this.minCutoff = minCutoff;
      this.beta = beta;
    }

    public Vector2 Value => _value;

    public void Reset() => _initialized = false;

    public Vector2 Filter(Vector2 sample, double time)
    {
      if (!_initialized)
      {
        _initialized = true;
        _value = sample;
        _derivative = Vector2.zero;
        _lastTime = time;
        return _value;
      }

      var dt = (float)(time - _lastTime);
      _lastTime = time;
      if (dt <= 1e-4f) dt = 1f / 30f;

      var rawDerivative = (sample - _value) / dt;
      _derivative = Vector2.Lerp(_derivative, rawDerivative, Alpha(derivativeCutoff, dt));
      var cutoff = minCutoff + beta * _derivative.magnitude;
      _value = Vector2.Lerp(_value, sample, Alpha(cutoff, dt));
      return _value;
    }

    internal static float Alpha(float cutoff, float dt)
    {
      var tau = 1f / (2f * Mathf.PI * Mathf.Max(cutoff, 1e-3f));
      return 1f / (1f + tau / dt);
    }
  }

  /// <summary>1€ filter for a set of 3D points sharing one timestamp (e.g. the 21 hand landmarks).</summary>
  public sealed class OneEuroFilterPoints
  {
    public float minCutoff;
    public float beta;
    public float derivativeCutoff = 1f;

    private readonly Vector3[] _value, _derivative;
    private bool _initialized;
    private double _lastTime;

    public OneEuroFilterPoints(int count, float minCutoff, float beta)
    {
      _value = new Vector3[count];
      _derivative = new Vector3[count];
      this.minCutoff = minCutoff;
      this.beta = beta;
    }

    public Vector3[] Values => _value;

    public void Reset() => _initialized = false;

    public Vector3[] Filter(Vector3[] samples, double time)
    {
      if (!_initialized)
      {
        _initialized = true;
        _lastTime = time;
        for (var i = 0; i < _value.Length; i++)
        {
          _value[i] = samples[i];
          _derivative[i] = Vector3.zero;
        }
        return _value;
      }

      var dt = (float)(time - _lastTime);
      _lastTime = time;
      if (dt <= 1e-4f) dt = 1f / 30f;
      var derivativeAlpha = OneEuroFilter2.Alpha(derivativeCutoff, dt);
      for (var i = 0; i < _value.Length; i++)
      {
        _derivative[i] = Vector3.Lerp(_derivative[i], (samples[i] - _value[i]) / dt, derivativeAlpha);
        var cutoff = minCutoff + beta * _derivative[i].magnitude;
        _value[i] = Vector3.Lerp(_value[i], samples[i], OneEuroFilter2.Alpha(cutoff, dt));
      }
      return _value;
    }
  }
}
