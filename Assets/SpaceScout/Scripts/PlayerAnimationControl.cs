// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerAnimationControl : MonoBehaviour {

  [SerializeField] AnimationClip blinkAnimation;
  [SerializeField] Animator animator;
  [SerializeField] float timeBetweenBlinks;

  void Awake() {
    StartCoroutine(blinkTimer());
  }
  IEnumerator blinkTimer() {
    for (float i = 0; i < timeBetweenBlinks; i += GlobalTime.Game.deltaTime) {
      yield return null;
    }
    animator.Play(blinkAnimation.name);
    yield return new WaitForSeconds(blinkAnimation.length);
    StartCoroutine(blinkTimer());
  }

}
