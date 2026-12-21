// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.

// HandHunt port: a plain stand-in for the Neuroblast settings SDK page (GlobalSettings / UserSetting).
// Same members and the same default values as the original, without the SDK's settings UI.
// The selectors are Inspector fields on the Settings object in the SpaceScout scene; the leaderboard is kept in PlayerPrefs.

using UnityEngine;
using UnityEngine.Events;

[DefaultExecutionOrder(-95)]
public sealed class SpaceSettings : MonoBehaviour {

  [SerializeField] bool _logChangesInEditor = false;

  public UnityEvent OnSavedEvent = new UnityEvent();

  static SpaceSettings _instance;

  public static SpaceSettings Instance {
    get {
      if (_instance == null) _instance = FindObjectOfType<SpaceSettings>();
      if (_instance == null) _instance = new GameObject("SpaceSettings").AddComponent<SpaceSettings>();
      return _instance;
    }
  }

  void Awake() {
    if (_instance == null) _instance = this;
  }

  void OnDestroy() {
    if (_instance == this) _instance = null;
  }

  public string Name => "Space Scout";

  // ----------------------------------------------------------------- selectors (original defaults)

  [Header("Gameplay (original Space Scout defaults)")]
  [Tooltip("0 Very Slow, 1 Slow, 2 Medium, 3 Fast, 4 Very Fast")]
  [SerializeField, Range(0, 4)] int speedSelector = 2;
  [Tooltip("0 Low, 1 Medium, 2 High, 3 Very High")]
  [SerializeField, Range(0, 3)] int enemySpawnRateSelector = 1;
  [Tooltip("0 = 1 life, 1 = 3, 2 = 5, 3 = 7, 4 = infinite")]
  [SerializeField, Range(0, 4)] int livesSelector = 1;
  [Tooltip("Shields: 0 Never, 1 Rare (30 s), 2 Medium (20 s), 3 Frequent (15 s)")]
  [SerializeField, Range(0, 3)] int powerUpSpawnTimeSelector = 1;
  [SerializeField] float collectibleSpawnTime = 5f;
  [Tooltip("Comets: 0 Never, 1 every 30 s, 2 20 s, 3 15 s, 4 10 s")]
  [SerializeField, Range(0, 4)] int cometSpawnTimeSelector = 3;
  [Tooltip("Comet speed: 0 Slow, 1 Medium, 2 Fast")]
  [SerializeField, Range(0, 2)] int cometPassTimeSecondsSelector = 1;
  [Tooltip("Game length in minutes; 30 = endless")]
  [SerializeField, Range(5f, 30f)] float gameTimeSelector = 15f;
  [SerializeField] bool autoContinue = true;
  [SerializeField] bool hitParticle = true;

  [Header("Reference values")]
  [SerializeField] float verticalSpeedReference = 5f;
  [SerializeField] float backgroundReferenceSpawnTime = 13f;
  [SerializeField] float sparkleReferenceSpeed = 1.2f;
  [SerializeField] float sparkleReferenceSpawnTime = 1.8f;
  [SerializeField] float starSpeedReference = 3f;
  [SerializeField] float powerUpSpeedReference = 3f;
  [SerializeField] float playerSpeedVetricalReference = 5f;

  // ----------------------------------------------------------------- the original API

  public int Difficulty { get => PlayerPrefs.GetInt("ss.difficulty", 2); set => PlayerPrefs.SetInt("ss.difficulty", value); }

  public int LeaderboardPlace1 { get => PlayerPrefs.GetInt("ss.lb1", 0); set => PlayerPrefs.SetInt("ss.lb1", value); }
  public int LeaderboardPlace2 { get => PlayerPrefs.GetInt("ss.lb2", 0); set => PlayerPrefs.SetInt("ss.lb2", value); }
  public int LeaderboardPlace3 { get => PlayerPrefs.GetInt("ss.lb3", 0); set => PlayerPrefs.SetInt("ss.lb3", value); }

  public bool AutoContinue => autoContinue;

  public int SpeedSelector { get => speedSelector; set => speedSelector = Mathf.Clamp(value, 0, 4); }
  public float PlayerSpeed => speedSelector switch { 0 => 1f, 1 => 2f, 2 => 2.5f, 3 => 3f, 4 => 3.5f, _ => 2.5f };
  public readonly float ReferenceSpeed = 2.5f;

  public float EnemySpawnTimeMultiplier => enemySpawnRateSelector switch { 0 => 1.3f, 1 => 1f, 2 => 0.7f, 3 => 0.5f, _ => 1f };

  public int StartingLives => livesSelector switch { 0 => 1, 1 => 3, 2 => 5, 3 => 7, 4 => 3, _ => 3 };
  public bool InfiniteLives => livesSelector == 4;

  public float PowerUpSpawnTime => powerUpSpawnTimeSelector switch { 1 => 30, 2 => 20, 3 => 15, _ => 10 };
  public bool ShouldSpawnPowerUp => powerUpSpawnTimeSelector != 0;

  public float CollectibleSpawnTime => collectibleSpawnTime;

  public bool CometEnabled => cometSpawnTimeSelector != 0;
  public float CometSpawnTime => cometSpawnTimeSelector switch { 1 => 30f, 2 => 20f, 3 => 15f, 4 => 10f, _ => 20f };
  public float CometPassTime => cometPassTimeSecondsSelector switch { 0 => 2.5f, 1 => 1.7f, 2 => 1f, _ => 1.7f };

  public bool Endless => gameTimeSelector >= 30f;
  public float GameTime => gameTimeSelector * 60f;

  public bool HitParticle => hitParticle;

  public float VerticalSpeedReference => verticalSpeedReference;
  public float BackgroundReferenceSpawnTime => backgroundReferenceSpawnTime;
  public float SparkleReferenceSpeed => sparkleReferenceSpeed;
  public float SparkleReferenceSpawnTime => sparkleReferenceSpawnTime;
  public float StarSpeedReference => starSpeedReference;
  public float PowerUpSpeedReference => powerUpSpeedReference;
  public float PlayerSpeedVetricalReference => playerSpeedVetricalReference;

  /// <summary>Saves (the leaderboard) and notifies listeners, like the SDK's save.</summary>
  public void SaveModified() {
    PlayerPrefs.Save();
#if UNITY_EDITOR
    if (_logChangesInEditor) Debug.Log($"[{Name} saved]");
#endif
    OnSavedEvent.Invoke();
  }
}
