// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;
public class MoveObject : MonoBehaviour {
  [SerializeField] float speed = 10;
  [SerializeField] float rotationSpeed = 5f;
  [SerializeField] ParticleSystem particleSystemObject;
  [field: SerializeField] public SpriteRenderer spriteRenderer { get; set; }
  [field: SerializeField] public int speedGroup { get; set; } = 0;
  [SerializeField] bool canMoveAtAngle = false;
  [SerializeField] bool shouldRotate = false;
  float resetPointX;
  Camera cameraMain;
  int typeOfManager;
  [SerializeField] GameObject childColliderObject;

  void Awake() {
    changeSpeed();
    SpaceSettings.Instance.OnSavedEvent.AddListener(changeSpeed);
  }

  void changeSpeed() {
    // if (transform.parent.GetComponent<EnemyManager>() != null) {
    //   speed = transform.parent.GetComponent<EnemyManager>().speed;
    //   typeOfManager = 0;
    // }
    // if (transform.parent.GetComponent<StarManager>() != null) {
    //   speed = transform.parent.GetComponent<StarManager>().speed;
    //   typeOfManager = 1;
    // }
    // if (transform.parent.GetComponent<PowerUpManager>() != null) {
    //   speed = transform.parent.GetComponent<PowerUpManager>().speed;
    //   typeOfManager = 2;
    // }
    // if (transform.parent.GetComponent<BackgroundManager>() != null) {
    //   speed = transform.parent.GetComponent<BackgroundManager>().Speed;
    //   typeOfManager = 3;
    // }
    // if (transform.parent.GetComponent<SparkleManager>() != null) {
    //   speed = transform.parent.GetComponent<SparkleManager>().speed;
    //   typeOfManager = 4;
    // }
  }

  void OnEnable() {
    cameraMain = Camera.main;
    resetPointX = cameraMain.transform.position.x - cameraMain.orthographicSize * cameraMain.aspect * 5f;
  }

  void Update() {
    if (canMoveAtAngle) transform.position -= transform.right * speed * GlobalTime.Game.deltaTime;
    else transform.position -= new Vector3(speed * GlobalTime.Game.deltaTime, 0, 0);
    if (shouldRotate) spriteRenderer.transform.Rotate(0, 0, speed * rotationSpeed * GlobalTime.Game.deltaTime);
    if (transform.position.x < resetPointX) {
      switch (typeOfManager) {
        case 0:
          transform.parent.GetComponent<EnemyManager>().disableObject(gameObject);
          break;
        case 1:
          transform.parent.GetComponent<StarManager>().DisableObject(gameObject);
          break;
        case 2:
          transform.parent.GetComponent<PowerUpManager>().DisableObject(gameObject);
          break;
        case 3:
          transform.parent.GetComponent<BackgroundManager>().DisableObject(gameObject);
          break;
        case 4:
          transform.parent.GetComponent<SparkleManager>().DisableObject(gameObject);
          break;
      }
    }
  }

  public void playParticle() {
    particleSystemObject.Play();
  }

  public void disableSprite() {
    GetComponent<Collider2D>().enabled = false;
    if (childColliderObject != null) childColliderObject.SetActive(false);
    if (!SpaceSettings.Instance.HitParticle)
      StartCoroutine(planetFadeAnimation(.3f));
    else
      spriteRenderer.enabled = false;

  }


  public void enableSprite() {
    if (GetComponent<Collider2D>() != null)
      GetComponent<Collider2D>().enabled = enabled;
    spriteRenderer.enabled = enabled;
    Color color = spriteRenderer.color;
    color.a = 1;
    spriteRenderer.color = color;
    if (childColliderObject != null) childColliderObject.SetActive(true);
  }

  IEnumerator planetFadeAnimation(float time) {
    Color color = spriteRenderer.color;
    for (float i = 0; i < time; i += GlobalTime.Game.deltaTime) {
      color.a = Mathf.Lerp(1, 0, i / time);
      spriteRenderer.color = color;
      yield return null;
    }
    color.a = 0;
    spriteRenderer.color = color;
    spriteRenderer.enabled = false;
  }
}
