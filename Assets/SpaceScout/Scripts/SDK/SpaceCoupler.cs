// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.

// HandHunt port: the input now comes from the palm instead of the Neuroblast controller (GameCoupler).
// The same single-axis value (0..1) is sent through the same OnInput event, so PlayerPID is unchanged:
// 0 = the bottom of the player's calibrated reach, 1 = the top. HandHunt's HandInput has already applied the
// reach calibration, the 1€ filter and the optional cursor prediction.
// Losing the hand pauses the game after a moment (the controller's "forced pause"), and finding it resumes.

using UnityEngine;
using UnityEngine.Events;

[DefaultExecutionOrder(-5)]
public class SpaceCoupler : MonoBehaviour {

  public UnityEvent<Vector2> OnInput;

  [Tooltip("Seconds without a visible hand before the game pauses itself.")]
  [SerializeField] float pauseAfterHandLost = 0.75f;

  HandHunt.HandInput _hand;
  bool _forcedPause;
  float _lostSince = -1f;

  void OnEnable() {
    _hand = FindObjectOfType<HandHunt.HandInput>();
    Debug.Assert(_hand != null, "HandInput is not present: Space Scout runs inside HandHunt");
  }

  void OnDisable() {
    if (_forcedPause) {
      _forcedPause = false;
      if (PauseController.Instance != null) PauseController.Instance.ForcedPause(false);
    }
  }

  void Update() {
    if (_hand == null) return;

    // In the Editor without a hand, HandInput follows the mouse instead.
    if (_hand.Tracking || _hand.UsingMouse) {
      if (_forcedPause) {
        _forcedPause = false;
        PauseController.Instance.ForcedPause(false);
      }
      _lostSince = -1f;
      OnInput.Invoke(new Vector2(_hand.Cursor.y, 0f));
      return;
    }

    if (_lostSince < 0f) _lostSince = Time.unscaledTime;
    else if (!_forcedPause && Time.unscaledTime - _lostSince > pauseAfterHandLost && PauseController.Instance != null) {
      _forcedPause = true;
      PauseController.Instance.ForcedPause(true);
    }
  }
}
