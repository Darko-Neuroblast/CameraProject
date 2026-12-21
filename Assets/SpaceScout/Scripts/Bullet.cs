// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Bullet : MonoBehaviour {
  [SerializeField] float speed = 10f;
  public ParticleSystem FireballParticle { get; set; }
  GameManager gameManager;

  void Awake() {
    gameManager = GameManager.Instance;
  }

  void Update() {
    transform.position += Vector3.right * speed * GlobalTime.Game.deltaTime;
  }

  void OnTriggerEnter2D(Collider2D collision) {
    if (collision.tag == "enemy") {
      collision.GetComponent<MoveObject>().disableSprite();
      collision.GetComponent<MoveObject>().playParticle();
      gameObject.SetActive(false);
    }
    if (collision.tag == "fireball") {
      // collision.transform.parent.GetComponent<Laser>().disableSprite();
      // collision.transform.parent.GetComponent<Laser>().killCharge();
      FireballParticle.transform.position = transform.position;
      FireballParticle.Play();
      gameObject.SetActive(false);
    }
  }
}
