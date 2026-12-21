// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using UnityEngine.Events;
public class TimeLayer {
  public double timeAsDouble { get; private set; } = 0.0;
  public float deltaTime { get; private set; } = 0f;
  public float timeScale = 1f;

  public UnityEvent<bool> OnPauseEvent = new();

  float pauseVal = 1f;


  public bool PauseFlag {
    get => pauseVal == 0f;
    set {
      float newPauseVal = value ? 0f : 1f;
      if (newPauseVal != pauseVal) {
        pauseVal = newPauseVal;
        OnPauseEvent?.Invoke(value);
      }
    }
  }

  public void Tick(float dt) {
    timeAsDouble += deltaTime = dt * pauseVal * timeScale;
  }

  public float time => (float)timeAsDouble;
}