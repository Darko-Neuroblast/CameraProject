// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MoveGround : MonoBehaviour {
  [SerializeField] float speed = 10;
  [SerializeField] List<GameObject> spriteObjects;

  SpriteRenderer spriteRenderer;
  GameManager gameManager;

  float extentsX;
  float extentsY;
  float resetPointX;
  float spawnPointX;



  void Awake() {
    gameManager = GameManager.Instance;
    speed = SpaceSettings.Instance.PlayerSpeed;
    Camera camera = Camera.main;
    spriteRenderer = transform.GetChild(0).transform.GetChild(0).GetComponent<SpriteRenderer>();
    extentsX = spriteRenderer.bounds.extents.x;
    extentsY = spriteRenderer.bounds.extents.y;
    float cameraBorderRight = camera.transform.position.x + camera.orthographicSize * camera.aspect;

    float spriteLenght = 2f * extentsX;
    float spawnHeight = camera.transform.position.y - camera.orthographicSize + extentsY;

    //spawnPointX = cameraBorderRight + spriteLenght;
    //resetPointX = spawnPointX - spriteLenght * transform.parent.childCount;

    for (int i = 0; i < transform.childCount; i++) {
      //transform.GetChild(i).transform.position = new Vector3(cameraBorderRight - i * spriteLenght, spawnHeight, 0);
      transform.GetChild(i).transform.position = new Vector3(cameraBorderRight + spriteLenght - i * spriteLenght, spawnHeight, 2);
    }
    SpaceSettings.Instance.OnSavedEvent.AddListener(changeSpeed);
  }
  void changeSpeed() {
    speed = SpaceSettings.Instance.PlayerSpeed;
  }


  void Update() {
    transform.position -= new Vector3(speed * GlobalTime.Game.deltaTime, 0, 0);
  }
}
