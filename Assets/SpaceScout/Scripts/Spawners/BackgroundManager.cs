// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BackgroundManager : MonoBehaviour {
  [SerializeField] bool useCameraHeightAsMax = false;
  [SerializeField] bool useHalfCameraHeightAsMax = false;
  [SerializeField] bool useHalfCameraHeightAsMin = false;
  [SerializeField] bool MinimalPossibleMinHeight = false;
  [SerializeField] bool randomSpeed = false;
  [SerializeField] bool randomAngle = false;
  [SerializeField] bool randomSize = false;
  [SerializeField] bool randomFlipY = false;
  [SerializeField] bool randomFlipZ = false;
  [SerializeField] bool spawnAtMiddle = false;
  [SerializeField] SpriteRenderer spriteRenderer;

  // [HideInInspector] public float Speed;

  float maxHeight;
  float minHeight;
  float maxRandomSpeedMultiplier = 1.2f;
  float minRandomSpeedMultiplier = 0.8f;
  float maxAndMinRandomAngle = 12f;
  float maxRandomSizeMultiplier = 1.5f;
  float minRandomSizeMultiplier = 0.5f;
  float originalSpeed;
  float SpawnTime = 3f;
  float referenceSpawnTime = 13f;
  List<GameObject> objectsUsed;
  List<GameObject> objectsAvailable;

  void Awake() {
    // Speed = SpaceSettings.Instance.PlayerSpeed;

    objectsUsed = new();
    objectsAvailable = new();

    SpawnTime = referenceSpawnTime * (SpaceSettings.Instance.ReferenceSpeed / SpaceSettings.Instance.PlayerSpeed);
    transform.position = new Vector3(Camera.main.orthographicSize * Camera.main.aspect + spriteRenderer.bounds.extents.x, transform.position.y, transform.position.z);
    // originalSpeed = Speed;
    for (int i = 0; i < transform.childCount; i++) objectsAvailable.Add(transform.GetChild(i).gameObject);
    if (useCameraHeightAsMax) maxHeight = Camera.main.transform.position.y + Camera.main.orthographicSize + spriteRenderer.bounds.extents.y / 4;
    if (MinimalPossibleMinHeight) minHeight = Camera.main.transform.position.y - Camera.main.orthographicSize - spriteRenderer.bounds.extents.y / 4;
    if (useHalfCameraHeightAsMax) maxHeight = Camera.main.transform.position.y - spriteRenderer.bounds.extents.y;
    if (useHalfCameraHeightAsMin) minHeight = Camera.main.transform.position.y + spriteRenderer.bounds.extents.y;

    if (spawnAtMiddle) {
      minHeight = Camera.main.transform.position.y - Camera.main.orthographicSize + spriteRenderer.bounds.extents.y;
      maxHeight = Camera.main.transform.position.y + Camera.main.orthographicSize - spriteRenderer.bounds.extents.y;

    }
    SpawnObjectsAtAwake();
    StartSpawning();

    SpaceSettings.Instance.OnSavedEvent.AddListener(changeSpeed);
  }

  void changeSpeed() {
    // Speed = SpaceSettings.Instance.PlayerSpeed;
    SpawnTime = referenceSpawnTime * (SpaceSettings.Instance.ReferenceSpeed / SpaceSettings.Instance.PlayerSpeed);
    // originalSpeed = Speed;
  }

  public void StartSpawning() {
    StartCoroutine(SpawnObject());
  }

  IEnumerator SpawnObject() {
    while (true) {
      // if (randomSpeed) Speed = originalSpeed * Random.Range(minRandomSpeedMultiplier, maxRandomSpeedMultiplier);


      int numberOfObjectUsed = Random.Range(0, objectsAvailable.Count);
      objectsAvailable[numberOfObjectUsed].transform.position = new Vector3(transform.position.x, Random.Range(minHeight, maxHeight), objectsAvailable[numberOfObjectUsed].transform.position.z);
      objectsAvailable[numberOfObjectUsed].SetActive(true);
      if (randomAngle) objectsAvailable[numberOfObjectUsed].GetComponent<MoveBackground>().spriteRenderer.transform.rotation = Quaternion.Euler(transform.rotation.eulerAngles.x, transform.rotation.eulerAngles.y, Random.Range(-maxAndMinRandomAngle, maxAndMinRandomAngle));
      if (randomSize) objectsAvailable[numberOfObjectUsed].transform.localScale = Vector3.one * Random.Range(minRandomSizeMultiplier, maxRandomSizeMultiplier);
      if (randomFlipY) objectsAvailable[numberOfObjectUsed].transform.rotation = (Random.Range(0f, 1f) > 0.5f) ? Quaternion.Euler(0, 180, 0) : Quaternion.Euler(0, 0, 0);
      if (randomFlipZ) objectsAvailable[numberOfObjectUsed].transform.rotation = (Random.Range(0f, 1f) > 0.5f) ? Quaternion.Euler(0, 0, 180) : Quaternion.Euler(0, 0, 0);
      if (numberOfObjectUsed >= 0 && numberOfObjectUsed < objectsAvailable.Count) {
        if (objectsAvailable[numberOfObjectUsed] != null) {
          objectsAvailable[numberOfObjectUsed].GetComponent<MoveBackground>().enableSprite();
        }
      }
      objectsUsed.Add(objectsAvailable[numberOfObjectUsed]);
      objectsAvailable.Remove(objectsAvailable[numberOfObjectUsed]);
      for (float i = 0; i < SpawnTime; i += GlobalTime.Game.deltaTime) yield return null;
      while (objectsAvailable.Count == 0)
        yield return null;
    }
  }

  public void DisableObject(GameObject objectToDisable) {
    objectToDisable.SetActive(false);
    objectsUsed.Remove(objectToDisable);
    objectsAvailable.Add(objectToDisable);
  }

  public void DisableAll() {
    objectsAvailable.Clear();
    objectsUsed.Clear();
    for (int i = 0; i < transform.childCount; i++) {
      DisableObject(transform.GetChild(i).gameObject);
    }
  }
    void SpawnObjectsAtAwake() {

    // if (randomSpeed) Speed = originalSpeed * Random.Range(minRandomSpeedMultiplier, maxRandomSpeedMultiplier);


    int numberOfObjectUsed = Random.Range(0, objectsAvailable.Count);
    objectsAvailable[numberOfObjectUsed].transform.position = new Vector3(Camera.main.transform.position.x + Camera.main.orthographicSize * Camera.main.aspect - spriteRenderer.bounds.extents.x, Random.Range(minHeight, maxHeight), objectsAvailable[numberOfObjectUsed].transform.position.z);
    objectsAvailable[numberOfObjectUsed].SetActive(true);
    if (randomAngle) objectsAvailable[numberOfObjectUsed].GetComponent<MoveBackground>().spriteRenderer.transform.rotation = Quaternion.Euler(transform.rotation.eulerAngles.x, transform.rotation.eulerAngles.y, Random.Range(-maxAndMinRandomAngle, maxAndMinRandomAngle));
    if (randomSize) objectsAvailable[numberOfObjectUsed].transform.localScale = Vector3.one * Random.Range(minRandomSizeMultiplier, maxRandomSizeMultiplier);
    if (randomFlipY) objectsAvailable[numberOfObjectUsed].transform.rotation = (Random.Range(0f, 1f) > 0.5f) ? Quaternion.Euler(0, 180, 0) : Quaternion.Euler(0, 0, 0);
    if (randomFlipZ) objectsAvailable[numberOfObjectUsed].transform.rotation = (Random.Range(0f, 1f) > 0.5f) ? Quaternion.Euler(0, 0, 180) : Quaternion.Euler(0, 0, 0);
    var move = objectsAvailable[numberOfObjectUsed].GetComponent<MoveBackground>();
    if (move != null) move.enableSprite();
    objectsUsed.Add(objectsAvailable[numberOfObjectUsed]);
    objectsAvailable.Remove(objectsAvailable[numberOfObjectUsed]);

  }
}

