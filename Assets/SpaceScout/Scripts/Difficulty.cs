// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using UnityEngine;

[CreateAssetMenu(fileName = "Difficulty", menuName = "ScriptableObjects/Difficulty", order = 1)]
public class Difficulty : ScriptableObject {
  [field: SerializeField, Header("Speed")] public float speedVertical { get; set; }
  [field: SerializeField] public float speedStar { get; set; }
  [field: SerializeField] public float speedPowerUp { get; set; }
  [field: SerializeField] public float speedBackground { get; set; }
  [field: SerializeField] public float sparkleSpeed { get; set; }
  [field: SerializeField] public float speedEnemy1 { get; set; }
  [field: SerializeField] public float speedEnemy2 { get; set; }
  [field: SerializeField] public float speedEnemy3 { get; set; }
  [field: SerializeField] public float cometPassTimeSeconds { get; set; }

  [field: SerializeField, Header("Cooldowns")] public float backgroundSpawnTimeMax { get; set; }
  [field: SerializeField] public float backgroundSpawnTimeMin { get; set; }
  [field: SerializeField] public float enemySpawnTimeMax { get; set; }
  [field: SerializeField] public float enemySpawnTimeMin { get; set; }
  [field: SerializeField] public float starSpawnTimeMax { get; set; }
  [field: SerializeField] public float starSpawnTimeMin { get; set; }
  [field: SerializeField] public float powerUpSpawnTimeMax { get; set; }
  [field: SerializeField] public float powerUpSpawnTimeMin { get; set; }
  [field: SerializeField] public float sparkleSpawnTimeMax { get; set; }
  [field: SerializeField] public float sparkleSpawnTimeMin { get; set; }
  [field: SerializeField] public float laserMaxCooldown { get; set; }
  [field: SerializeField] public float laserMinCooldown { get; set; }

  [field: SerializeField, Header("Otheer")] public bool CometEnabled { get; set; } = true;

}
