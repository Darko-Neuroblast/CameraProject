// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
public class GameTimer : MonoBehaviour {
  [SerializeField] GameObject gameTimerUiObject;
  [SerializeField] TextMeshProUGUI gameTimerTMP;
  [SerializeField] Color originalColor;
  [SerializeField] Color pulsingColor;
  float gameTime;
  bool isRunning = false;
  bool endless;
  bool canEnableTimer = false;


  float showTimerTreshold = 15f;
  float pulsingTreshold = 5f;
  float scalingMax = 0.15f;
  float scalingMin = 1f;
  float popUpAnimationDuration = 2f;

  void Start() {
    restartTimer();
  }

  public void restartTimer() {
    isRunning = true;
    endless = SpaceSettings.Instance.Endless;
    // gameTime = SpaceSettings.Instance.GameTime;
    gameTime = 0f;
    if (SpaceSettings.Instance.Endless) {
      gameTimerUiObject.SetActive(false);
      return;
    }
    gameTimerUiObject.SetActive(true);
    gameTimerUiObject.transform.localScale = Vector3.one;
    canEnableTimer = true;
    gameTimerTMP.color = originalColor;
  }

  public void stopTimer() {
    isRunning = false;
    // gameTimerTMP.text = $"{SpaceSettings.Instance.GameTime}";
    int totalSeconds = Mathf.FloorToInt(SpaceSettings.Instance.GameTime);
    int minutes = totalSeconds / 60;
    int seconds = totalSeconds % 60;
    gameTimerTMP.text = $"<mspace=0.725em>{minutes:D2}</mspace>:<mspace=0.725em>{seconds:D2}</mspace>";
    canEnableTimer = false;
  }

  void Update() {
    if (isRunning) {
      if (!endless) {
        gameTime += GlobalTime.Game.deltaTime;
        // gameTimerTMP.text = $"<mspace=0.625em>{gameTime:F2}";
        int totalSeconds = Mathf.FloorToInt(gameTime);
        int minutes = totalSeconds / 60;
        int seconds = totalSeconds % 60;
        gameTimerTMP.text = $"<mspace=0.725em>{minutes:D2}</mspace>:<mspace=0.725em>{seconds:D2}</mspace>";
        if (gameTime >= SpaceSettings.Instance.GameTime) {
          stopTimer();
          GameManager.Instance.GameOver();
        }
      }
    }
  }

  // public void restartTimer() {
  //   isRunning = true;
  //   endless = FluffySettings.Instance.Endless;
  //   gameTime = FluffySettings.Instance.GameTime;
  //   gameTimerUiObject.SetActive(false);
  //   gameTimerUiObject.transform.localScale = Vector3.one;
  //   canEnableTimer = true;
  //   gameTimerTMP.color = originalColor;
  // }

  // public void stopTimer() {
  //   isRunning = false;
  //   gameTimerTMP.text = "0";
  //   canEnableTimer = false;
  // }

  // void Update() {
  //   if (isRunning) {
  //     if (!endless) {
  //       gameTime -= GlobalTime.Game.deltaTime;

  //       if (gameTime < showTimerTreshold) {
  //         if (canEnableTimer) {
  //           gameTimerUiObject.SetActive(true);
  //           canEnableTimer = false;
  //         }

  //         popUpAnimation();
  //         pulsingAnimation();
  //         gameTimerTMP.text = $"<mspace=0.625em>{gameTime:F2}";
  //       }

  //       if (gameTime < 0f) {
  //         stopTimer();
  //         GameManager.Instance.Death();
  //       }
  //     }
  //   }
  // }

  // void popUpAnimation() {
  //   float popUpAnimationTimeElapsed = Mathf.Abs(showTimerTreshold - gameTime);
  //   if (gameTime > showTimerTreshold - popUpAnimationDuration) {
  //     float t = popUpAnimationTimeElapsed / popUpAnimationDuration;

  //     float scale = Mathf.SmoothStep(0f, 1f, t);
  //     gameTimerUiObject.transform.localScale = Vector3.one * scale;
  //   }
  //   else gameTimerUiObject.transform.localScale = Vector3.one;
  // }
  // void pulsingAnimation() {
  //   if (gameTime < pulsingTreshold) {
  //     float t = gameTime;
  //     float scale = (System.MathF.Sin(t * 2 * System.MathF.PI - System.MathF.PI / 2) + 1f) / 2f;
  //     gameTimerTMP.color = Color.Lerp(originalColor, pulsingColor, scale);
  //     gameTimerUiObject.transform.localScale = Vector3.one + (Vector3.one * scale * scalingMax);
  //   }
  // }
}