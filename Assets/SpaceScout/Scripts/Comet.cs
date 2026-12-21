// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Comet : MonoBehaviour
{

  [SerializeField] float chargingTime = 5f;
  [SerializeField] float cometPassTime = 1f;
  [SerializeField] float exclamationMarkStayTime = 0.3f;
  [SerializeField] SpriteRenderer exclamationMark;
  [SerializeField] GameObject comet;
  [SerializeField] GameObject cometSprite;


  [SerializeField] float maxHeight;
  [SerializeField] float minHeight;
  [SerializeField] int numberOfIterations;
  float cometRight;
  float cometLeft;
  float cooldown;

  bool isEnabled;
  Coroutine chargeCorutine;


  void Awake() {
    // if (!SpaceSettings.Instance.CometEnabled) {
    //   enabled = false;
    //   return;
    // }
    isEnabled = SpaceSettings.Instance.CometEnabled;
    cooldown = SpaceSettings.Instance.CometSpawnTime;

    cometRight = Camera.main.transform.position.x + Camera.main.orthographicSize * Camera.main.aspect + cometSprite.GetComponent<SpriteRenderer>().bounds.extents.x * 2;
    cometLeft = Camera.main.transform.position.x - Camera.main.orthographicSize * Camera.main.aspect - cometSprite.GetComponent<SpriteRenderer>().bounds.extents.x * 2;
    cometPassTime = SpaceSettings.Instance.CometPassTime;
    StartCoroutine(manager());

    SpaceSettings.Instance.OnSavedEvent.AddListener(changeSpawnTime);
 }

  void changeSpawnTime() {
    isEnabled = SpaceSettings.Instance.CometEnabled;
    cooldown = SpaceSettings.Instance.CometSpawnTime;
    cometPassTime = SpaceSettings.Instance.CometPassTime;
  }

  IEnumerator manager() {
    for (float i = 0; i < (cooldown + chargingTime + cometPassTime + (numberOfIterations * exclamationMarkStayTime)); i+= isEnabled ? GlobalTime.Game.deltaTime : 0){
      yield return null;
    }
    chargeCorutine = StartCoroutine(spawnComet(chargingTime, cometPassTime,numberOfIterations));
    reposition();
    StartCoroutine(manager());
 }

  void reposition() {
    maxHeight = Camera.main.transform.position.y + Camera.main.orthographicSize - cometSprite.GetComponent<SpriteRenderer>().bounds.extents.y;
    minHeight = Camera.main.transform.position.y - Camera.main.orthographicSize + cometSprite.GetComponent<SpriteRenderer>().bounds.extents.y;
    transform.position = new Vector3(transform.position.x, Random.Range(minHeight, maxHeight), transform.position.z);
    exclamationMark.transform.position = transform.position;
  }

  IEnumerator spawnComet(float cooldown, float cometPassTime, int numberOfIterations) {
    EenableSprite();
    exclamationMark.gameObject.SetActive(true);
    SoundManager.Instance.PlayAlertSound();
    Color color = exclamationMark.color;
    color.a =1;
    exclamationMark.color = color;

    for (int j = 0; j < numberOfIterations; j++) {
      for (float i = 0; i < (cooldown / (2 * numberOfIterations)); i += GlobalTime.Game.deltaTime) {
        color.a = Mathf.Lerp(1, 0, i / (cooldown / (2 * numberOfIterations)));
        exclamationMark.color = color;
        yield return null;
      }
      for (float i = 0; i < (cooldown / (2 * numberOfIterations)); i += GlobalTime.Game.deltaTime) {
        color.a = Mathf.Lerp(0, 1, i / (cooldown / (2 * numberOfIterations)));
        exclamationMark.color = color;
        yield return null;
      }
      for (float i = 0; i < exclamationMarkStayTime; i += GlobalTime.Game.deltaTime){
        yield return null;
      }
    }
    SoundManager.Instance.StopAlertSound();
    exclamationMark.gameObject.SetActive(false);
    comet.SetActive(true);
    SoundManager.Instance.PlayCometSound();
    comet.transform.position = new Vector3(cometRight, comet.transform.position.y, comet.transform.position.z);

    for (float i = 0; i < cometPassTime; i += GlobalTime.Game.deltaTime) {
      comet.transform.position = new Vector3(Mathf.Lerp(cometRight, cometLeft, i / cometPassTime), transform.position.y, comet.transform.position.z);
      yield return null;
    }
  }

  public void DisableSprite() {
    comet.GetComponent<Collider2D>().enabled = false;
    if (!SpaceSettings.Instance.HitParticle)
      StartCoroutine(planetFadeAnimation(0.3f));
    else
      cometSprite.SetActive(false);
  }

  public void EenableSprite() {
    comet.GetComponent<Collider2D>().enabled = enabled;
    cometSprite.SetActive(true);

    SpriteRenderer spriteRenderer = cometSprite.GetComponent<SpriteRenderer>();
    Color color = spriteRenderer.color;
    color.a = 1;
    spriteRenderer.color = color;
  }

  IEnumerator planetFadeAnimation(float time) {
    SpriteRenderer spriteRenderer = cometSprite.GetComponent<SpriteRenderer>();
    Color color = spriteRenderer.color;
    for (float i = 0; i < time; i += GlobalTime.Game.deltaTime) {
      color.a = Mathf.Lerp(1, 0, i / time);
      spriteRenderer.color = color;
      yield return null;
    }
    color.a = 0;
    spriteRenderer.color = color;
    cometSprite.SetActive(false);
  }
}
