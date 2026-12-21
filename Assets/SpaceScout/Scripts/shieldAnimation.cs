// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class shieldAnimation : MonoBehaviour
{
  [SerializeField ]float time = 1f;
  void OnEnable()
    {
     StartCoroutine(shieldAnimationCorutine());
    }

  IEnumerator shieldAnimationCorutine() {
    transform.rotation = Quaternion.Euler(0, 0, 0);
    for (float i = 0; i < time; i += GlobalTime.Game.deltaTime) {
      transform.rotation = Quaternion.Euler(0, 0, Mathf.Lerp(0, 360, i / time));
      yield return null;
    }
    transform.rotation = Quaternion.Euler(0, 0, 360);
    StartCoroutine(shieldAnimationCorutine());
  }
}
