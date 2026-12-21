// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// HandHunt port: early execution order (the gameplay objects use Instance in Awake) and cleared when the scene unloads.
[DefaultExecutionOrder(-90)]
public class PauseController : MonoBehaviour {
  public static PauseController Instance;
  bool manuallyPaused = false;
  void Awake() {
    Instance = this;
  }
  void OnDestroy() {
    if (Instance == this) Instance = null;
  }
  public bool IsManuallyPaused => manuallyPaused;
  public void Pause() {
    manuallyPaused = true;
    ApplyPause();
  }

  public void Resume() {
    manuallyPaused = false;
    ApplyResume();
  }

  public void ApplyPause() {
    GlobalTime.Game.PauseFlag = true;
  }

  public void ApplyResume() {
    GlobalTime.Game.PauseFlag = false;
  }

  public void ForcedPause(bool pause) {
    if (pause) {
      GlobalTime.UI.PauseFlag = true;
      if (!IsManuallyPaused)
        ApplyPause();
    }
    else {
      GlobalTime.UI.PauseFlag = false;
      if (!IsManuallyPaused)
        ApplyResume();
    }
  }
}
