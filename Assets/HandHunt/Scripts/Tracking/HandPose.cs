using UnityEngine;

namespace HandHunt
{
  /// <summary>Geometry helpers on MediaPipe's 21 hand landmarks.</summary>
  public static class HandPose
  {
    public const int Wrist = 0;
    public const int ThumbTip = 4;
    public const int MiddleMcp = 9;

    /// <summary>Index, middle, ring, pinky: MCP, PIP, DIP, TIP landmark indices.</summary>
    public static readonly int[][] Fingers =
    {
      new[] { 5, 6, 7, 8 },
      new[] { 9, 10, 11, 12 },
      new[] { 13, 14, 15, 16 },
      new[] { 17, 18, 19, 20 },
    };

    public static readonly string[] FingerNames = { "Index", "Middle", "Ring", "Pinky" };

    /// <summary>
    ///   Center of the palm in image space (x right, y UP, 0..1): the mean of the wrist and the four knuckles.
    ///   Unlike a fingertip or the wrist alone, it barely moves when the hand opens or closes.
    /// </summary>
    public static Vector2 PalmCenter(Vector3[] image)
    {
      var sum = image[Wrist] + image[5] + image[9] + image[13] + image[17];
      return new Vector2(sum.x / 5f, 1f - sum.y / 5f);
    }

    /// <summary>
    ///   Total bend of a finger in degrees (knuckle + middle joint + end joint), from 3D world landmarks.
    ///   About 10-40 when straight and 200+ in a fist, whatever the hand's angle to the camera.
    /// </summary>
    public static float FingerBendDegrees(Vector3[] world, int finger)
    {
      var f = Fingers[finger];
      return Bend(world[Wrist], world[f[0]], world[f[1]])
           + Bend(world[f[0]], world[f[1]], world[f[2]])
           + Bend(world[f[1]], world[f[2]], world[f[3]]);
    }

    /// <summary>Palm length (wrist to middle knuckle) in metres, used to make distances hand-size independent.</summary>
    public static float PalmSize(Vector3[] world) => Mathf.Max(1e-4f, Vector3.Distance(world[Wrist], world[MiddleMcp]));

    /// <summary>Distance from the thumb tip to a fingertip, in palm lengths.</summary>
    public static float ThumbToFingertip(Vector3[] world, int finger, float palmSize)
      => Vector3.Distance(world[ThumbTip], world[Fingers[finger][3]]) / palmSize;

    private static float Bend(Vector3 a, Vector3 b, Vector3 c) => Vector3.Angle(b - a, c - b);
  }
}
