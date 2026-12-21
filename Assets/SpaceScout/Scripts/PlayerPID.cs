// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Neuroblast.ControlProcessors;

public class PlayerPID : MonoBehaviour {

  [SerializeField] float speedVertical = 1f;
  [SerializeField] GameObject shield;
  [SerializeField] GameObject mag;
  [SerializeField] ParticleSystem fireballParticle;
  [SerializeField] TextMeshProUGUI livesTMP;
  [SerializeField] TextMeshProUGUI scoreTMP;
  [SerializeField] SpriteRenderer alienSprite;
  [SerializeField] SpriteRenderer eyeSprite;
  [SerializeField] float flashingLenght = 1.5f;
  [SerializeField] ShieldBlinking shieldBlinking;
  [SerializeField] float filterThreshold = 0.1f;
  bool imomrtal = false;
  bool shielded = false;
  float maxHeight;
  float minHeight;
  float spriteExtentY;
  float targetY;
  int numberOfLives;
  [Header("Controller")]
  [SerializeField] float _p;
  [SerializeField] float _i;
  [SerializeField] float _d;
  IControlProcessor _processor;
  [SerializeField] bool _useMaxSpeed;
  float _maxSpeed;


  [Header("PowerUps")]
  [SerializeField] int numberOfBulletsShot = 5;
  [SerializeField] int numberOfShieldIterations = 3;
  [SerializeField] float shieldDuration = 5f;
  [SerializeField] float shieldPopUpTime = 0.3f;
  float shieldTime;

  float reloadTime = 0.4f;
  Coroutine shieldCorutine = null;
  Coroutine gunCorutine = null;
  GameManager gameManager;


  Vector2 shieldOriginalScale;

  void Awake() {
    gameManager = GameManager.Instance;
    speedVertical = SpaceSettings.Instance.PlayerSpeedVetricalReference * (SpaceSettings.Instance.PlayerSpeed / SpaceSettings.Instance.ReferenceSpeed);
    _maxSpeed = speedVertical;
    Camera camera = Camera.main;
    spriteExtentY = GetComponent<SpriteRenderer>().bounds.extents.y;
    maxHeight = camera.transform.position.y + camera.orthographicSize - spriteExtentY;
    minHeight = camera.transform.position.y - camera.orthographicSize + spriteExtentY;
    shieldOriginalScale = shield.transform.localScale;
    numberOfLives = SpaceSettings.Instance.StartingLives;
    livesTMP.text = numberOfLives.ToString();
    scoreTMP.text = gameManager.scoreCount.ToString();
    SoundManager.Instance.StopSoundGame();
    SoundManager.Instance.PlayMovingSound();
    SoundManager.Instance.PlayAmbienceSound();

    _processor = new CardinalController(horizontal: false, vertical: true, transform.position);
    if (_processor is CardinalController cc)
      cc.GetController(1).SetParameters(_p, _i, _d);

    SpaceSettings.Instance.OnSavedEvent.AddListener(changeSpeed);
  }

  void changeSpeed() {
    _maxSpeed = SpaceSettings.Instance.PlayerSpeedVetricalReference * (SpaceSettings.Instance.PlayerSpeed / SpaceSettings.Instance.ReferenceSpeed);
  }

  public void OnInput(Vector2 input) {
    targetY = Mathf.Lerp(minHeight, maxHeight, input.x);
  }

  void Update() {
    if (_processor is null) return;
    var dt = GlobalTime.Game.deltaTime;

    _processor.Target = new Vector2(0, targetY);
    var actualMaxSpeed = _useMaxSpeed ? _maxSpeed : float.PositiveInfinity;
    _processor.MaxSpeed = actualMaxSpeed;
    var input = _processor.Update(dt);

    _processor.Value += actualMaxSpeed * dt * input;
    transform.position = _processor.Value;

    //////////////////
    if (shieldTime < shieldDuration * 0.8f) shieldBlinking.enabled = false;
    else shieldBlinking.enabled = true;
  }

  void OnTriggerEnter2D(Collider2D collision) {
    if (collision.tag == "enemy") {
      int planetIndex;
      if (collision.transform.parent.tag == "enemy") {
        collision.transform.parent.GetComponent<MovePlanet>().disableSprite();
        if (SpaceSettings.Instance.HitParticle)
          collision.transform.parent.GetComponent<MovePlanet>().playParticle();
        planetIndex = collision.transform.parent.GetComponent<MovePlanet>().speedGroup;
      }
      else {
        collision.GetComponent<MovePlanet>().disableSprite();
        if (SpaceSettings.Instance.HitParticle)
          collision.GetComponent<MovePlanet>().playParticle();
        planetIndex = collision.GetComponent<MovePlanet>().speedGroup;
      }
      switch (planetIndex) {
        case 1:
          SoundManager.Instance.PlayPlanetPop1Sound();
          break;
        case 2:
          SoundManager.Instance.PlayPlanetPop2Sound();
          break;
        case 3:
          SoundManager.Instance.PlayPlanetPop3Sound();
          break;
      }
      if (!imomrtal && !shielded) {
        SoundManager.Instance.PlayHurtSound();
        if (!SpaceSettings.Instance.InfiniteLives) {
          numberOfLives--;
          UIManagerGame.Instance.scaleUpLives();

          if (numberOfLives <= 0) { Debug.Log("Before GameOver"); gameManager.GameOver(); }
          livesTMP.text = numberOfLives.ToString();
          StartCoroutine(oppacityFlashing());
        }
      }
    }
    if (collision.tag == "star") {
      SoundManager.Instance.PlayCollectSound();
      collision.GetComponent<MoveStar>().disableSprite();
      collision.GetComponent<MoveStar>().playParticle();
      gameManager.IncreaseScore();
      UIManagerGame.Instance.scaleUpScore();
      scoreTMP.text = gameManager.scoreCount.ToString();
    }
    if (collision.tag == "fireball") {
      collision.transform.parent.GetComponent<Comet>().DisableSprite();
      fireballParticle.transform.position = transform.position;
      if (SpaceSettings.Instance.HitParticle)
        fireballParticle.Play();
      SoundManager.Instance.PlayPlanetPop2Sound();
      if (!imomrtal && !shielded) {
        SoundManager.Instance.PlayHurtSound();
        if (!SpaceSettings.Instance.InfiniteLives) {
          numberOfLives--;
          //Camera.main.gameObject.GetComponent<Animator>().Play("shake");
          UIManagerGame.Instance.scaleUpLives();
          if (numberOfLives <= 0) gameManager.GameOver();

          livesTMP.text = numberOfLives.ToString();
          StartCoroutine(oppacityFlashing());
        }
      }
    }

    if (collision.tag == "shield") {
      collision.GetComponent<MovePowerUp>().disableSprite();
      collision.GetComponent<MovePowerUp>().playParticle();
      if (shieldCorutine == null)
        shieldCorutine = StartCoroutine(shieldAnimation(shieldDuration, shieldPopUpTime, false));
      else {
        StopCoroutine(shieldCorutine);
        shieldCorutine = StartCoroutine(shieldAnimation(shieldDuration, shieldPopUpTime, true));
      }
    }
    if (collision.tag == "gun") {
      collision.GetComponent<MovePowerUp>().disableSprite();
      collision.GetComponent<MovePowerUp>().playParticle();
      if (gunCorutine == null)
        gunCorutine = StartCoroutine(gun(reloadTime, numberOfBulletsShot));
      else {
        StopCoroutine(gunCorutine);
        gunCorutine = StartCoroutine(gun(reloadTime, numberOfBulletsShot));
      }
    }
  }

  IEnumerator shieldAnimation(float time, float timePopUp, bool isActive) {
    shield.SetActive(true);
    shielded = true;
    if (!isActive) {
      SoundManager.Instance.PlayShieldOnSound();
      SoundManager.Instance.PlayShieldLingerSound();
      shield.transform.localScale = Vector2.zero;
      for (float i = 0; i < timePopUp; i += GlobalTime.Game.deltaTime) {
        shield.transform.localScale = Vector2.Lerp(Vector2.zero, shieldOriginalScale, i / timePopUp);
        yield return null;
      }
    }
    shield.transform.localScale = shieldOriginalScale;

    for (shieldTime = 0; shieldTime < time; shieldTime += GlobalTime.Game.deltaTime) {
      yield return null;
    }

    for (float i = 0; i < timePopUp; i += GlobalTime.Game.deltaTime) {
      shield.transform.localScale = Vector2.Lerp(shieldOriginalScale, Vector2.zero, i / timePopUp);
      yield return null;
    }
    shielded = false;
    shieldCorutine = null;
    SoundManager.Instance.StopShieldLingerSound();
    SoundManager.Instance.PlayShieldOffSound();
    shield.SetActive(false);
  }


  IEnumerator gun(float reload, int numOfbullets) {

    for (int i = 0; i < mag.transform.childCount; i++) {
      mag.transform.GetChild(i).gameObject.SetActive(false);
    }

    for (int j = 0; j < numOfbullets; j++) {
      mag.transform.GetChild(j).transform.position = this.transform.position;
      mag.transform.GetChild(j).gameObject.SetActive(true);
      mag.transform.GetChild(j).GetComponent<Bullet>().FireballParticle = fireballParticle;
      yield return new WaitForSeconds(reload);
    }
  }

  IEnumerator oppacityFlashing() {
    imomrtal = true;
    for (int j = 0; j < 3; j++) {
      for (float i = 0; i < (flashingLenght / 3) / 2; i += GlobalTime.Game.deltaTime) {
        alienSprite.material.SetFloat("_SpriteOppacity", Mathf.Lerp(1, 0, i / ((flashingLenght / 3) / 2)));
        eyeSprite.material.SetFloat("_SpriteOppacity", Mathf.Lerp(1, 0, i / ((flashingLenght / 3) / 2)));

        yield return null;
      }
      for (float i = 0; i < (flashingLenght / 3) / 2; i += GlobalTime.Game.deltaTime) {
        alienSprite.material.SetFloat("_SpriteOppacity", Mathf.Lerp(0, 1, i / ((flashingLenght / 3) / 2)));
        eyeSprite.material.SetFloat("_SpriteOppacity", Mathf.Lerp(0, 1, i / ((flashingLenght / 3) / 2)));
        yield return null;
      }
    }
    alienSprite.material.SetFloat("_SpriteOppacity", 1);
    eyeSprite.material.SetFloat("_SpriteOppacity", 1);
    imomrtal = false;
  }

}

