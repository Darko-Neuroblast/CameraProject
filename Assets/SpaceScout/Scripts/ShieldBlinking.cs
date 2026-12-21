// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ShieldBlinking : MonoBehaviour {
  [SerializeField] float maxTime = 5f;
  [SerializeField] SpriteRenderer spriteRenderer;

  bool oppacityGoingUp = false;
  float i = 0f;

  Color originalColor;
  Color newColor;
  void Awake() {
    originalColor = spriteRenderer.color;
    newColor = spriteRenderer.color;
  }

  void Update() {
    i += GlobalTime.Game.deltaTime;

    if (!oppacityGoingUp) {
      newColor.a = Mathf.Lerp(1, 0, i / maxTime);
      spriteRenderer.color = newColor;
      if (i >= maxTime) {
        oppacityGoingUp = true;
        i = 0;
      }
    }

    if (oppacityGoingUp) {
      newColor.a = Mathf.Lerp(0, 1, i / maxTime);
      spriteRenderer.color = newColor;
      if (i >= maxTime) {
        oppacityGoingUp = false;
        i = 0;
      }
    }
  }
  void OnDisable() {
    if(gameObject.activeSelf == true)
    StartCoroutine(smoothFade());
    i = 0;
    oppacityGoingUp = false;
  }

  IEnumerator smoothFade() {
    float startAlpha = newColor.a;
    for (float i = 0; i < 0.3f; i += GlobalTime.Game.deltaTime) {
      newColor.a = Mathf.Lerp(startAlpha, 1, i / 0.3f);
      spriteRenderer.color = newColor;
      yield return null;
    }
    newColor.a = 1;
    spriteRenderer.color = newColor;
  }

  void OnEnable() {
    newColor.a = 1;
    spriteRenderer.color = newColor;
  }
}
