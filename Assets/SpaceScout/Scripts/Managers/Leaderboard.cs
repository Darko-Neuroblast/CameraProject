// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections.Generic;
using UnityEngine;
using System.IO;

[DefaultExecutionOrder(-90)]
public class Leaderboard : MonoBehaviour {
  public LeaderboardData LeaderboardDataInstance;

  string savePath;
  [SerializeField] GameManager gameManager;
  public static Leaderboard Instance { get; set; }

  // HandHunt port: lives in the SpaceScout scene (loaded and unloaded as a whole), so no DontDestroyOnLoad.
  void Awake() {
    Instance = this;
    savePath = Application.persistentDataPath + "/leaderboard.json";
    LoadLeaderboard();
    //savePath = "C:/Neuroblast/NB_REPO/proj/games/My project Android/leaderboard.json";
  }

  void OnDestroy() {
    if (Instance == this) Instance = null;
  }

  public void LoadLeaderboard() {
    LeaderboardDataInstance = new LeaderboardData();
    LeaderboardDataInstance.Scores.Add(SpaceSettings.Instance.LeaderboardPlace1);
    LeaderboardDataInstance.Scores.Add(SpaceSettings.Instance.LeaderboardPlace2);
    LeaderboardDataInstance.Scores.Add(SpaceSettings.Instance.LeaderboardPlace3);
    Debug.Log("LoadLeaderBoard");
    Debug.Log(SpaceSettings.Instance.LeaderboardPlace1);
    Debug.Log(SpaceSettings.Instance.LeaderboardPlace2);
    Debug.Log(SpaceSettings.Instance.LeaderboardPlace3);

  }

  public void AddScore() {
    LeaderboardDataInstance.Scores.Add(gameManager.scoreCount);


    for (int i = 0; i < LeaderboardDataInstance.Scores.Count - 1; i++) {
      for (int j = i + 1; j < LeaderboardDataInstance.Scores.Count; j++) {
        if (LeaderboardDataInstance.Scores[i] < LeaderboardDataInstance.Scores[j]) {
          int temp = LeaderboardDataInstance.Scores[j];
          LeaderboardDataInstance.Scores[j] = LeaderboardDataInstance.Scores[i];
          LeaderboardDataInstance.Scores[i] = temp;
          Debug.Log(LeaderboardDataInstance.Scores[0] + " "+ LeaderboardDataInstance.Scores[1]+ " " + LeaderboardDataInstance.Scores[2]+ " " + LeaderboardDataInstance.Scores[3]);
        }
      }
    }
    Debug.Log("Removed " + LeaderboardDataInstance.Scores[LeaderboardDataInstance.Scores.Count - 1]);
    LeaderboardDataInstance.Scores.RemoveAt(LeaderboardDataInstance.Scores.Count - 1);
    SpaceSettings.Instance.LeaderboardPlace1 = LeaderboardDataInstance.Scores[0];
    SpaceSettings.Instance.LeaderboardPlace2 = LeaderboardDataInstance.Scores[1];
    SpaceSettings.Instance.LeaderboardPlace3 = LeaderboardDataInstance.Scores[2];

    SpaceSettings.Instance.SaveModified();

    Debug.Log("LeaderBoardData " + LeaderboardDataInstance.Scores[0] + " " + LeaderboardDataInstance.Scores[1] + " " + LeaderboardDataInstance.Scores[2]);
    Debug.Log("SpaceSettings " + SpaceSettings.Instance.LeaderboardPlace1 + " " + SpaceSettings.Instance.LeaderboardPlace2 + " " + SpaceSettings.Instance.LeaderboardPlace3);

  }

  public void SaveLeaderboard() {


    // Debug.Log("SaveLeaderboard");
    // Debug.Log(SpaceSettings.Instance.LeaderboardPlace1);
    // Debug.Log(SpaceSettings.Instance.LeaderboardPlace2);
    // Debug.Log(SpaceSettings.Instance.LeaderboardPlace3);

  }

  [System.Serializable]
  public class LeaderboardData {
    public List<int> Scores = new List<int>();
    public string Version;
  }
}
