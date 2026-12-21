// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class EnemyManager : MonoBehaviour {
  [SerializeField] bool useCameraHeightAsMax = false;
  [SerializeField] bool MinimalPossibleMinHeight = false;
  [SerializeField] bool randomSpeed = false;
  [SerializeField] bool randomAngle = false;
  [SerializeField] bool randomSize = false;

  float maxHeight;
  float minHeight;
  [SerializeField] SpriteRenderer referenceSprite;
  [SerializeField] List<GameObject> objectsAvailable;
  [SerializeField] List<GameObject> objectsUsed;
  [field: SerializeField] public float spawnTime { get; set; } = 3f;
  [SerializeField] float maxRandomSpeedMultiplier = 1.2f;
  [SerializeField] float minRandomSpeedMultiplier = 0.8f;
  [SerializeField] float maxAndMinRandomAngle = 12f;
  [SerializeField] float maxRandomSizeMultiplier = 1.5f;
  [SerializeField] float minRandomSizeMultiplier = 0.5f;

  // [field: SerializeField] public float speed1 { get; set; }
  // [field: SerializeField] public float speed2 { get; set; }
  // [field: SerializeField] public float speed3 { get; set; }

  int lastSpeedGroupUsed = 0;
  int numberOfRepeats = 0;
  [SerializeField] int maxNumberOfRepeats = 2;
  // public float speed;
  float speedFactorLower = 0.8f;
  float speedFactorHigher = 1.2f;

  const float referenceSpawnTime = 3.5f;


  void Awake() {
    spawnTime = referenceSpawnTime * (SpaceSettings.Instance.ReferenceSpeed / SpaceSettings.Instance.PlayerSpeed) * SpaceSettings.Instance.EnemySpawnTimeMultiplier;
    // speed2 = SpaceSettings.Instance.PlayerSpeed;
    // speed1 = speed2 * speedFactorHigher;
    // speed3 = speed2 * speedFactorLower;

    for (int i = 0; i < transform.childCount; i++) objectsAvailable.Add(transform.GetChild(i).gameObject);
    if (useCameraHeightAsMax) maxHeight = Camera.main.transform.position.y + Camera.main.orthographicSize - referenceSprite.bounds.extents.y;
    if (MinimalPossibleMinHeight) minHeight = Camera.main.transform.position.y - Camera.main.orthographicSize + referenceSprite.bounds.extents.y;

    SpaceSettings.Instance.OnSavedEvent.AddListener(changeSpeed);
  }
  void Start() {
    startSpawning();
  }

    void changeSpeed() {
    spawnTime = referenceSpawnTime * (SpaceSettings.Instance.ReferenceSpeed / SpaceSettings.Instance.PlayerSpeed) * SpaceSettings.Instance.EnemySpawnTimeMultiplier;
    // speed2 = SpaceSettings.Instance.PlayerSpeed;
    // speed1 = speed2 * speedFactorHigher;
    // speed3 = speed2 * speedFactorLower;

  }

  public void startSpawning() {
    StartCoroutine(SpawnObject());
  }

  IEnumerator SpawnObject() {
    while (true) {
      //if (randomSpeed) speed = originalSpeed * Random.Range(minRandomSpeedMultiplier, maxRandomSpeedMultiplier);
      int numberOfObjectUsed = fakeRandomNumber();

      // if (objectsAvailable[numberOfObjectUsed].GetComponent<MoveObject>().speedGroup == 1) speed = speed1;
      // if (objectsAvailable[numberOfObjectUsed].GetComponent<MoveObject>().speedGroup == 2) speed = speed2;
      // if (objectsAvailable[numberOfObjectUsed].GetComponent<MoveObject>().speedGroup == 3) speed = speed3;
      // if (randomSpeed) speed = speed * Random.Range(minRandomSpeedMultiplier, maxRandomSpeedMultiplier);
      objectsAvailable[numberOfObjectUsed].transform.position = new Vector3(transform.position.x, Random.Range(minHeight, maxHeight), objectsAvailable[numberOfObjectUsed].transform.position.z);
      objectsAvailable[numberOfObjectUsed].SetActive(true);
      if (randomAngle) objectsAvailable[numberOfObjectUsed].transform.rotation = Quaternion.Euler(transform.rotation.eulerAngles.x, transform.rotation.eulerAngles.y, Random.Range(-maxAndMinRandomAngle, maxAndMinRandomAngle));
      if (randomSize) objectsAvailable[numberOfObjectUsed].transform.localScale = Vector3.one * Random.Range(minRandomSizeMultiplier, maxRandomSizeMultiplier);
      var move = objectsAvailable[numberOfObjectUsed].GetComponent<MovePlanet>();
      if (move != null) move.enableSprite();
      objectsUsed.Add(objectsAvailable[numberOfObjectUsed]);
      objectsAvailable.Remove(objectsAvailable[numberOfObjectUsed]);
      for (float i = 0; i < spawnTime; i += GlobalTime.Game.deltaTime) yield return null;
      while (objectsAvailable.Count == 0)
        yield return null;
    }
  }

  public void disableObject(GameObject objectToDisable) {
    objectToDisable.SetActive(false);
    objectsUsed.Remove(objectToDisable);
    objectsAvailable.Add(objectToDisable);
  }

  public void disableAll() {
    objectsAvailable.Clear();
    objectsUsed.Clear();
    for (int i = 0; i < transform.childCount; i++) {
      disableObject(transform.GetChild(i).gameObject);
    }
  }
  int fakeRandomNumber() {
    int numberOfObjectUsed = Random.Range(0, objectsAvailable.Count);
    MovePlanet moveObj = objectsAvailable[numberOfObjectUsed].GetComponent<MovePlanet>();

    if (moveObj.GetComponent<MovePlanet>().speedGroup == lastSpeedGroupUsed) {
      numberOfRepeats++;
      if (numberOfRepeats >= maxNumberOfRepeats) {
        do {
          numberOfObjectUsed = Random.Range(0, objectsAvailable.Count);
          moveObj = objectsAvailable[numberOfObjectUsed].GetComponent<MovePlanet>();
        }
        while (moveObj.GetComponent<MovePlanet>().speedGroup == lastSpeedGroupUsed);
        numberOfRepeats = 1;
      }
    }
    else {
      numberOfRepeats = 1;
    }
    lastSpeedGroupUsed = moveObj.GetComponent<MovePlanet>().speedGroup;
    return numberOfObjectUsed;
  }

}

