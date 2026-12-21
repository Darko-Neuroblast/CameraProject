// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using UnityEngine.UI;

public class UIManagerGame : MonoBehaviour {
  GameManager gameManager;
  bool isPaused = false;

  [SerializeField] GameObject pauseMenu;
  [SerializeField] GameObject deathMenu;

  [SerializeField] TextMeshProUGUI timerCounter;
  [SerializeField] Image timerFillImage;

  [SerializeField] GameObject livesGameObject;
  [SerializeField] GameObject livesInfiniteGameObject;
  [SerializeField] GameObject scoreGameObject;

  [SerializeField] float timeScaleUp;

  [SerializeField] GameObject timerObject;

  float restartTimerTime = 8f;
  public static UIManagerGame Instance { get; set; }



  void Awake() {
    Instance = this;
    gameManager = GameManager.Instance;

    if (SpaceSettings.Instance.InfiniteLives) {
      livesGameObject.SetActive(false);
      livesInfiniteGameObject.SetActive(true);
    }
    else {
      livesGameObject.SetActive(true);
      livesInfiniteGameObject.SetActive(false);
    }
  }
  void OnDestroy() {
    Instance = null;
  }
  public void ButtonPause() {
    if (isPaused) {
      PauseController.Instance.Resume();
      isPaused = false;
      pauseMenu.SetActive(false);
      SoundManager.Instance.ResumeSoundGame();
    }
    else if (!isPaused) {
      PauseController.Instance.Pause();
      isPaused = true;
      pauseMenu.SetActive(true);
      SoundManager.Instance.PauseSoundGame();
    }
  }

  public void GameOver() {
    isPaused = true;
    deathMenu.SetActive(true);
    if ( SpaceSettings.Instance.AutoContinue) {
      timerObject.SetActive(true);
      StartCoroutine(restartTimer(restartTimerTime));
    }
    else {
      timerObject.SetActive(false);
    }
  }

  // HandHunt port: Space Scout runs as a scene inside HandHunt, so restarting reloads that scene only.
  public void Restart() {
    PauseController.Instance.Resume();
    HandHunt.SpaceScoutHost.Restart();
  }

  IEnumerator restartTimer(float time) {
    for (float i = time; i > 0; i -= GlobalTime.UI.deltaTime) {
      timerCounter.text = Mathf.Round(i).ToString();
      timerFillImage.fillAmount = Mathf.Lerp(0, 1, i / time);
      yield return null;
    }
    Restart();
  }

  // HandHunt port: back to HandHunt's menu instead of Space Scout's own menu scene.
  public void buttonMainMenu() {
    SoundManager.Instance.StopSoundGame();
    HandHunt.SpaceScoutHost.ExitToMenu();
  }

  public void scaleUpLives() {
    StartCoroutine(scaleUpCorutine(livesGameObject, timeScaleUp));
  }
  public void scaleUpScore() {
    StartCoroutine(scaleUpCorutine(scoreGameObject, timeScaleUp));
  }

  IEnumerator scaleUpCorutine(GameObject gameObject, float time) {
    Vector3 originalScale = gameObject.transform.localScale;
    for (float i = 0; i < time / 2; i += GlobalTime.Game.deltaTime) {
      gameObject.transform.localScale = Vector3.Lerp(originalScale, originalScale * 1.3f, i / (time / 2));
      yield return null;
    }
    gameObject.transform.localScale = originalScale * 1.3f;
    for (float i = 0; i < time / 2; i += GlobalTime.Game.deltaTime) {
      gameObject.transform.localScale = Vector3.Lerp(originalScale * 1.3f, originalScale, i / (time / 2));
      yield return null;
    }
    gameObject.transform.localScale = originalScale;
  }
}
