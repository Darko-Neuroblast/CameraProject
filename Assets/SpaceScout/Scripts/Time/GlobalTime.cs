// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;
[DefaultExecutionOrder(-100)]
public class GlobalTime : MonoBehaviour {
  public static TimeLayer Game;
  public static TimeLayer UI;
  public static TimeLayer Real;

  void Awake() {
    Game = new TimeLayer();
    UI = new TimeLayer();
    Real = new TimeLayer();
  }

  void Update() {
    float dt = System.MathF.Min(Time.unscaledDeltaTime, Time.maximumDeltaTime);
    Game.Tick(dt);
    UI.Tick(dt);
    Real.Tick(dt);

  }
}
