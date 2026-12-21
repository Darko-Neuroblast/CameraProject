// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SparkleManager : MonoBehaviour {
  [SerializeField] bool useCameraHeightAsMax = false;
  [SerializeField] bool MinimalPossibleMinHeight = false;
  [SerializeField] bool randomSpeed = false;
  [SerializeField] bool randomAngle = false;
  [SerializeField] bool randomSize = false;
  [SerializeField] bool randomFlipY = false;
  [SerializeField] bool randomFlipZ = false;

  float maxHeight;
  float minHeight;
  [SerializeField] SpriteRenderer referenceSprite;
  [SerializeField] List<GameObject> objectAvailable;
  [SerializeField] List<GameObject> objectsUsed;
  [field: SerializeField] public float spawnTime { get; set; } = 3f;
  [SerializeField] float maxRandomSpeedMultiplier = 1.2f;
  [SerializeField] float minRandomSpeedMultiplier = 0.8f;
  [SerializeField] float maxAndMinRandomAngle = 12f;
  [SerializeField] float maxRandomSizeMultiplier = 1.5f;
  [SerializeField] float minRandomSizeMultiplier = 0.5f;

  [SerializeField] int objectsSpawnedAtAwake = 5;

  // [field: SerializeField] public float speed { get; set; }
  // float originalSpeed;

  // const float referenceSpeed = 1.2f;
  const float referenceSpawnTime = 1.8f;

  void Awake() {

    spawnTime = referenceSpawnTime * (SpaceSettings.Instance.ReferenceSpeed / SpaceSettings.Instance.PlayerSpeed);
    // speed = referenceSpeed * (SpaceSettings.Instance.PlayerSpeed / SpaceSettings.Instance.ReferenceSpeed);
    // originalSpeed = speed;

    for (int i = 0; i < transform.childCount; i++) objectAvailable.Add(transform.GetChild(i).gameObject);
    if (useCameraHeightAsMax) maxHeight = Camera.main.transform.position.y + Camera.main.orthographicSize - referenceSprite.bounds.extents.y;
    if (MinimalPossibleMinHeight) minHeight = Camera.main.transform.position.y - Camera.main.orthographicSize + referenceSprite.bounds.extents.y;
    SpawnObjectsAtAwake();
    StartSpawning();

    SpaceSettings.Instance.OnSavedEvent.AddListener(changeSpeed);
  }
  void changeSpeed() {
    spawnTime = referenceSpawnTime * (SpaceSettings.Instance.ReferenceSpeed / SpaceSettings.Instance.PlayerSpeed);
    // speed = referenceSpeed * (SpaceSettings.Instance.PlayerSpeed / SpaceSettings.Instance.ReferenceSpeed);
    // originalSpeed = speed;
  }

  public void StartSpawning() {
    StartCoroutine(SpawnObject());
  }

  IEnumerator SpawnObject() {
    while (true) {
      // if (randomSpeed) speed = originalSpeed * Random.Range(minRandomSpeedMultiplier, maxRandomSpeedMultiplier);
      for (float i = 0; i < spawnTime; i += GlobalTime.Game.deltaTime) yield return null;
      while (objectAvailable.Count == 0)
        yield return null;
      int numberOfObjectUsed = Random.Range(0, objectAvailable.Count);
      objectAvailable[numberOfObjectUsed].transform.position = new Vector3(transform.position.x, Random.Range(minHeight, maxHeight), objectAvailable[numberOfObjectUsed].transform.position.z);
      objectAvailable[numberOfObjectUsed].SetActive(true);
      if (randomAngle) objectAvailable[numberOfObjectUsed].GetComponent<MoveSparkle>().spriteRenderer.transform.rotation = Quaternion.Euler(transform.rotation.eulerAngles.x, transform.rotation.eulerAngles.y, Random.Range(-maxAndMinRandomAngle, maxAndMinRandomAngle));
      if (randomSize) objectAvailable[numberOfObjectUsed].transform.localScale = Vector3.one * Random.Range(minRandomSizeMultiplier, maxRandomSizeMultiplier);
      if (randomFlipY) objectAvailable[numberOfObjectUsed].transform.rotation = (Random.Range(0f, 1f) > 0.5f) ? Quaternion.Euler(0, 180, 0) : Quaternion.Euler(0, 0, 0);
      if (randomFlipZ) objectAvailable[numberOfObjectUsed].transform.rotation = (Random.Range(0f, 1f) > 0.5f) ? Quaternion.Euler(0, 0, 180) : Quaternion.Euler(0, 0, 0);
      var move = objectAvailable[numberOfObjectUsed].GetComponent<MoveSparkle>();
      if (move != null) move.enableSprite();
      objectsUsed.Add(objectAvailable[numberOfObjectUsed]);
      objectAvailable.Remove(objectAvailable[numberOfObjectUsed]);
    }
  }

  public void DisableObject(GameObject objectToDisable) {
    objectToDisable.SetActive(false);
    objectsUsed.Remove(objectToDisable);
    objectAvailable.Add(objectToDisable);
  }

  public void DisableAll() {
    objectAvailable.Clear();
    objectsUsed.Clear();
    for (int i = 0; i < transform.childCount; i++) {
      DisableObject(transform.GetChild(i).gameObject);
    }
  }

    void SpawnObjectsAtAwake() {
    for (int i = 0; i < objectsSpawnedAtAwake; i++) {
      // if (randomSpeed) speed = originalSpeed * Random.Range(minRandomSpeedMultiplier, maxRandomSpeedMultiplier);
      int numberOfObjectUsed = Random.Range(0, objectAvailable.Count);
      objectAvailable[numberOfObjectUsed].SetActive(true);
      if (randomAngle) objectAvailable[numberOfObjectUsed].GetComponent<MoveSparkle>().spriteRenderer.transform.rotation = Quaternion.Euler(transform.rotation.eulerAngles.x, transform.rotation.eulerAngles.y, Random.Range(-maxAndMinRandomAngle, maxAndMinRandomAngle));
      if (randomSize) objectAvailable[numberOfObjectUsed].transform.localScale = Vector3.one * Random.Range(minRandomSizeMultiplier, maxRandomSizeMultiplier);
      if (randomFlipY) objectAvailable[numberOfObjectUsed].transform.rotation = (Random.Range(0f, 1f) > 0.5f) ? Quaternion.Euler(0, 180, 0) : Quaternion.Euler(0, 0, 0);
      if (randomFlipZ) objectAvailable[numberOfObjectUsed].transform.rotation = (Random.Range(0f, 1f) > 0.5f) ? Quaternion.Euler(0, 0, 180) : Quaternion.Euler(0, 0, 0);
      objectAvailable[numberOfObjectUsed].transform.position = new Vector3(Camera.main.transform.position.x + Camera.main.orthographicSize * Camera.main.aspect - referenceSprite.bounds.extents.x * i * objectAvailable[numberOfObjectUsed].transform.localScale.x, Random.Range(minHeight, maxHeight), objectAvailable[numberOfObjectUsed].transform.position.z);
      var move = objectAvailable[numberOfObjectUsed].GetComponent<MoveSparkle>();
      if (move != null) move.enableSprite();
      objectsUsed.Add(objectAvailable[numberOfObjectUsed]);
      objectAvailable.Remove(objectAvailable[numberOfObjectUsed]);
    }
  }
}

