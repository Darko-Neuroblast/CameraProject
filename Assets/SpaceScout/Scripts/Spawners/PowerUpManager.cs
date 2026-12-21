// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PowerUpManager : MonoBehaviour{
  [SerializeField] bool useCameraHeightAsMax = false;
  [SerializeField] bool MinimalPossibleMinHeight = false;
  [SerializeField] bool randomSpeed = false;
  [SerializeField] bool randomAngle = false;
  [SerializeField] bool randomSize = false;

  float maxHeight;
  float minHeight;
  [SerializeField] SpriteRenderer referenceSprite;
  [SerializeField] List<GameObject> objectAvailable;
  [SerializeField] List<GameObject> objectUsed;
  float spawnTime;
  [SerializeField] float maxRandomSpeedMultiplier = 1.2f;
  [SerializeField] float minRandomSpeedMultiplier = 0.8f;
  [SerializeField] float maxAndMinRandomAngle = 12f;
  [SerializeField] float maxRandomSizeMultiplier = 1.5f;
  [SerializeField] float minRandomSizeMultiplier = 0.5f;

  // [field: SerializeField] public float speed { get; set; }
  // float originalSpeed;

  // float speedFactor = 1.1f;

  void Awake() {
    spawnTime = SpaceSettings.Instance.PowerUpSpawnTime;
    // speed = SpaceSettings.Instance.PlayerSpeed * speedFactor;

    // originalSpeed = speed;
    for (int i = 0; i < transform.childCount; i++) objectAvailable.Add(transform.GetChild(i).gameObject);
    if (useCameraHeightAsMax) maxHeight = Camera.main.transform.position.y + Camera.main.orthographicSize - referenceSprite.bounds.extents.y;
    if (MinimalPossibleMinHeight) minHeight = Camera.main.transform.position.y - Camera.main.orthographicSize + referenceSprite.bounds.extents.y;
    StartSpawning();


    SpaceSettings.Instance.OnSavedEvent.AddListener(changeSpeed);
  }

  void changeSpeed() {
    // speed = SpaceSettings.Instance.PlayerSpeed * speedFactor;
    spawnTime = SpaceSettings.Instance.PowerUpSpawnTime;
    // originalSpeed = speed;
  }

  public void StartSpawning() {
    StartCoroutine(SpawnObject(spawnTime));
  }

  IEnumerator SpawnObject(float time) {
    while (true) {
      // if (randomSpeed) speed = originalSpeed * Random.Range(minRandomSpeedMultiplier, maxRandomSpeedMultiplier);

      for (float i = 0; i < time; i += SpaceSettings.Instance.ShouldSpawnPowerUp ? GlobalTime.Game.deltaTime : 0) yield return null;
      while (objectAvailable.Count == 0)
        yield return null;
      int numberOfObjectUsed = Random.Range(0, objectAvailable.Count);
      objectAvailable[numberOfObjectUsed].transform.position = new Vector3(transform.position.x, Random.Range(minHeight, maxHeight), objectAvailable[numberOfObjectUsed].transform.position.z);
      objectAvailable[numberOfObjectUsed].SetActive(true);
      if (randomAngle) objectAvailable[numberOfObjectUsed].transform.rotation = Quaternion.Euler(transform.rotation.eulerAngles.x, transform.rotation.eulerAngles.y, Random.Range(-maxAndMinRandomAngle, maxAndMinRandomAngle));
      if (randomSize) objectAvailable[numberOfObjectUsed].transform.localScale = Vector3.one * Random.Range(minRandomSizeMultiplier, maxRandomSizeMultiplier);
      var move = objectAvailable[numberOfObjectUsed].GetComponent<MovePowerUp>();
      if (move != null) move.enableSprite();
      objectUsed.Add(objectAvailable[numberOfObjectUsed]);
      objectAvailable.Remove(objectAvailable[numberOfObjectUsed]);
    }

  }

  public void DisableObject(GameObject objectToDisable) {
    objectToDisable.SetActive(false);
    objectUsed.Remove(objectToDisable);
    objectAvailable.Add(objectToDisable);
  }

  public void disableAll() {
    objectAvailable.Clear();
    objectUsed.Clear();
    for (int i = 0; i < transform.childCount; i++) {
      DisableObject(transform.GetChild(i).gameObject);
    }
  }
}

