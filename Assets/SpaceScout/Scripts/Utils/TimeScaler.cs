// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TimeScaler : MonoBehaviour {
  [SerializeField] float timeScale = 1;
  void Update() { GlobalTime.Game.timeScale = timeScale; }
}
