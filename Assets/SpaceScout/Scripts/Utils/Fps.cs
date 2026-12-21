// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using UnityEngine;
using System.Collections.Generic;

public class Fps : MonoBehaviour {
  [SerializeField] bool setTargetFramerate;
  [SerializeField] int fpsTarget;
  [SerializeField] SampleSize _sampleSize;
  // float[] sampled;
  Queue<float> q;
  float acc = 0f;
  float fps;

  void Awake() {
    if(setTargetFramerate) Application.targetFrameRate = fpsTarget;
    // sampled = new float[getSampleCount(_sampleSize)];
    createSampleQueue();
  }

  void createSampleQueue() {
    q = new(getSampleCount(_sampleSize));
    acc = 0f;
  }

  void Update() {
    var n = getSampleCount(_sampleSize);
    var dt = Time.unscaledDeltaTime;
    var s = (float)System.Math.Min(q.Count, n);
    if (q.Count == n) acc -= q.Dequeue();
    q.Enqueue(dt);
    acc += dt;
    fps = s / acc;
    //Debug.Log(Time.unscaledDeltaTime);
  }

  // void Update() {
  //   for (int i = 0; i < sampled.Length - 1; i++) {
  //     sampled[i] = sampled[i + 1];
  //   }
  //   sampled[sampled.Length - 1] = 1f / Time.unscaledDeltaTime;
  //   fps = 0f;
  //   for (int i = 0; i < sampled.Length; i++)
  //     fps += sampled[i];
  //   fps /= sampled.Length;
  // }

#if UNITY_EDITOR
  void OnValidate() {
    createSampleQueue();
  }
#endif

  int getSampleCount(SampleSize size)
    => size switch { SampleSize.Tiny => 2, SampleSize.Regular => 15, SampleSize.Big => 63, SampleSize.Huge => 255, _ => -1 };

  private enum SampleSize {
    Tiny,
    Regular,
    Big,
    Huge
  }

  void OnGUI() {
    GUIStyle style = new GUIStyle();
    style.fontSize = 30;
    style.normal.textColor = Color.red;
    GUI.Label(new Rect(5, 40, 1000, 250), $"FPS: {fps:F2}", style);
    GUI.Label(new Rect(5, 80, 1000, 250), $"Delta: {Time.unscaledDeltaTime}", style);
  }
}