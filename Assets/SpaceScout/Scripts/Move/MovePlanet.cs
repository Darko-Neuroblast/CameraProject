using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MovePlanet : MonoBehaviour {
  [SerializeField] float rotationSpeed = 5f;
  [SerializeField] ParticleSystem particleSystemObject;
  [field: SerializeField] public SpriteRenderer spriteRenderer { get; set; }
  [field: SerializeField] public int speedGroup { get; set; } = 0;
  [SerializeField] bool canMoveAtAngle = false;
  [SerializeField] bool shouldRotate = false;
  float resetPointX;
  Camera cameraMain;
  int typeOfManager;
  [SerializeField] GameObject childColliderObject;

  float speedFactorLower = 0.8f;
  float speedFactorHigher = 1.2f;

  float speed1;
  float speed2;
  float speed3;
  float speed;


  void Awake() {
    changeSpeed();
    SpaceSettings.Instance.OnSavedEvent.AddListener(changeSpeed);
  }

  void changeSpeed() {
    speed2 = SpaceSettings.Instance.PlayerSpeed;
    speed1 = speed2 * speedFactorHigher;
    speed3 = speed2 * speedFactorLower;
    speed = speedGroup switch { 1 => speed1, 2 => speed2, 3 => speed3, _ => speed2 };
  }

  void OnEnable() {
    cameraMain = Camera.main;
    resetPointX = cameraMain.transform.position.x - cameraMain.orthographicSize * cameraMain.aspect * 5f;
  }

  void Update() {
    if (canMoveAtAngle) transform.position -= transform.right * speed * GlobalTime.Game.deltaTime;
    else transform.position -= new Vector3(speed * GlobalTime.Game.deltaTime, 0, 0);
    if (shouldRotate) spriteRenderer.transform.Rotate(0, 0, speed * rotationSpeed * GlobalTime.Game.deltaTime);
    if (transform.position.x < resetPointX)
      transform.parent.GetComponent<EnemyManager>().disableObject(gameObject);
  }

  public void playParticle() {
    particleSystemObject.Play();
  }

  public void disableSprite() {
    GetComponent<Collider2D>().enabled = false;
    if (childColliderObject != null) childColliderObject.SetActive(false);
    if (!SpaceSettings.Instance.HitParticle)
      StartCoroutine(planetFadeAnimation(.3f));
    else
      spriteRenderer.enabled = false;

  }


  public void enableSprite() {
    if (GetComponent<Collider2D>() != null)
      GetComponent<Collider2D>().enabled = enabled;
    spriteRenderer.enabled = enabled;
    Color color = spriteRenderer.color;
    color.a = 1;
    spriteRenderer.color = color;
    if (childColliderObject != null) childColliderObject.SetActive(true);
  }

  IEnumerator planetFadeAnimation(float time) {
    Color color = spriteRenderer.color;
    for (float i = 0; i < time; i += GlobalTime.Game.deltaTime) {
      color.a = Mathf.Lerp(1, 0, i / time);
      spriteRenderer.color = color;
      yield return null;
    }
    color.a = 0;
    spriteRenderer.color = color;
    spriteRenderer.enabled = false;
  }
}
