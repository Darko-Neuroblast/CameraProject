// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// HandHunt port: lives in the SpaceScout scene, which HandHunt loads and unloads as a whole, so no DontDestroyOnLoad.
// Early execution order: the gameplay objects read Instance in their Awake (in the original it came from the menu scene).
[DefaultExecutionOrder(-90)]
public class GameManager : MonoBehaviour {
  public int scoreCount {get; private set; }
  public static GameManager Instance { get; set; }


  void Awake() {
    Instance = this;
  }

  void OnDestroy() {
    if (Instance == this) Instance = null;
  }

  public void GameOver() {
    SoundManager.Instance.PlayGameOverSound();
    SoundManager.Instance.StopMovingSound();
    SoundManager.Instance.StopAmbienceSound();
    SoundManager.Instance.StopAlertSound();


    Debug.Log("GameOver");
    Leaderboard.Instance.LoadLeaderboard();
    Leaderboard.Instance.AddScore();
    Leaderboard.Instance.SaveLeaderboard();

    UIManagerGame.Instance.GameOver();
    scoreCount = 0;
    PauseController.Instance.Pause();
  }

  public void IncreaseScore() => scoreCount++;
  public void ResetScore() => scoreCount = 0;
}
