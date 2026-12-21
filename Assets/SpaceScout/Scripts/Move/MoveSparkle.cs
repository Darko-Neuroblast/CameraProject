using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MoveSparkle : MonoBehaviour {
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

  float speed;


  void Awake() {
    changeSpeed();
    SpaceSettings.Instance.OnSavedEvent.AddListener(changeSpeed);
  }

  void changeSpeed() {
    speed = SpaceSettings.Instance.SparkleReferenceSpeed * (SpaceSettings.Instance.PlayerSpeed / SpaceSettings.Instance.ReferenceSpeed);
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
      transform.parent.GetComponent<SparkleManager>().DisableObject(gameObject);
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


