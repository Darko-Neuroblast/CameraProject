// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using UnityEngine;

public static class ColorPalet {
  // Neutrals
  public static readonly Color32 White = new Color32(255, 255, 255, 255);
  public static readonly Color32 Black = new Color32(0, 0, 0, 255);
  public static readonly Color32 LightGray = new Color32(200, 200, 200, 255);
  public static readonly Color32 Gray = new Color32(130, 130, 130, 255);
  public static readonly Color32 DarkGray = new Color32(50, 50, 50, 255);

  // Primary colors
  public static readonly Color32 Red = new Color32(231, 76, 60, 255);
  public static readonly Color32 Green = new Color32(46, 204, 113, 255);
  public static readonly Color32 Blue = new Color32(52, 152, 219, 255);

  // Secondary colors
  public static readonly Color32 Yellow = new Color32(241, 196, 15, 255);
  public static readonly Color32 Orange = new Color32(230, 126, 34, 255);
  public static readonly Color32 Purple = new Color32(155, 89, 182, 255);

  // UI / Feedback
  public static readonly Color32 Success = new Color32(39, 174, 96, 255);
  public static readonly Color32 Warning = new Color32(243, 156, 18, 255);
  public static readonly Color32 Error = new Color32(192, 57, 43, 255);
  public static readonly Color32 Info = new Color32(41, 128, 185, 255);

  // Transparent variants
  public static readonly Color32 Transparent = new Color32(0, 0, 0, 0);
  public static readonly Color32 HalfBlack = new Color32(0, 0, 0, 128);
  public static readonly Color32 HalfWhite = new Color32(255, 255, 255, 128);

  public static Color32 TrafficLightSlider(float v) {
    v = Mathf.Clamp01(v);
    if (v < 0.5f) {
      float t = v / 0.5f;
      return Color32.Lerp(Red, Yellow, t);
    }
    else {
      float t = (v - 0.5f) / 0.5f;
      return Color32.Lerp(Yellow, Green, t);
    }
  }
}
