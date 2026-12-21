// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GroundCheck : MonoBehaviour {
  SpriteRenderer spriteRenderer;

  float extentsX;
  float resetPointX;
  float spawnPointX;

  void Awake() {
    Camera camera = Camera.main;
    spriteRenderer = transform.GetChild(0).GetComponent<SpriteRenderer>();
    extentsX = transform.GetChild(0).GetComponent<SpriteRenderer>().bounds.extents.x;
    float spriteLenght = 2f * extentsX;
    float cameraBorderRight = camera.transform.position.x + camera.orthographicSize * camera.aspect;
    spawnPointX = cameraBorderRight + spriteLenght;
    resetPointX = spawnPointX - spriteLenght * transform.parent.childCount - extentsX;

  }

  void Update() {

    if (spriteRenderer.bounds.center.x - extentsX < resetPointX) { // spriteLeftBorder = renderer.bounds.center.x - extentsX;
      float distanceCompensationValue = resetPointX - (spriteRenderer.bounds.center.x - extentsX);
      this.transform.position = new Vector3(spawnPointX - distanceCompensationValue, transform.position.y, 2);
    }
  }
}
