using Unity.Burst;
using UnityEngine;

namespace HandHunt
{
  /// <summary>
  ///   Camera YUV_420_888 -> RGBA for MediaPipe, in one pass: rotation to upright, selfie mirror and downscale
  ///   (nearest sample) together. Burst-compiled, callable from any thread.
  /// </summary>
  [BurstCompile]
  public static unsafe class YuvConverter
  {
    /// <summary>
    ///   Fills <paramref name="dst"/> (dstW x dstH, RGBA32, top row first). The source pixel for each output pixel is
    ///   found with the 2x2 matrix (m00 m01; m10 m11) in centered, normalized coordinates (y down): src = M * out.
    /// </summary>
    [BurstCompile]
    public static void ToRgba(byte* y, byte* u, byte* v, int yRowStride, int uvRowStride, int uvPixelStride,
                              int srcW, int srcH, byte* dst, int dstW, int dstH,
                              float m00, float m01, float m10, float m11)
    {
      var invW = 1f / dstW;
      var invH = 1f / dstH;
      for (var oy = 0; oy < dstH; oy++)
      {
        var ny = (oy + 0.5f) * invH - 0.5f;
        // src = M * (nx, ny): linear in nx, so walk each row with a constant step.
        var nx0 = 0.5f * invW - 0.5f;
        var sx = (m00 * nx0 + m01 * ny + 0.5f) * srcW;
        var sy = (m10 * nx0 + m11 * ny + 0.5f) * srcH;
        var stepX = m00 * invW * srcW;
        var stepY = m10 * invW * srcH;
        var row = dst + (long)oy * dstW * 4;
        for (var ox = 0; ox < dstW; ox++)
        {
          var px = (int)sx;
          var py = (int)sy;
          px = px < 0 ? 0 : px >= srcW ? srcW - 1 : px;
          py = py < 0 ? 0 : py >= srcH ? srcH - 1 : py;

          int c = y[(long)py * yRowStride + px];
          var uv = (long)(py >> 1) * uvRowStride + (long)(px >> 1) * uvPixelStride;
          int d = u[uv] - 128;
          int e = v[uv] - 128;
          // Full-range BT.601 (what Android cameras produce), fixed point.
          var r = c + ((359 * e) >> 8);
          var g = c - ((88 * d + 183 * e) >> 8);
          var b = c + ((454 * d) >> 8);
          row[0] = (byte)(r < 0 ? 0 : r > 255 ? 255 : r);
          row[1] = (byte)(g < 0 ? 0 : g > 255 ? 255 : g);
          row[2] = (byte)(b < 0 ? 0 : b > 255 ? 255 : b);
          row[3] = 255;
          row += 4;
          sx += stepX;
          sy += stepY;
        }
      }
    }

    /// <summary>
    ///   Matrix mapping output to source for a camera image that must be turned <paramref name="clockwiseDegrees"/>
    ///   clockwise to look upright on screen, then optionally mirrored like a selfie: out = H^mirror * R(rot) * src,
    ///   so src = R(-rot) * H^mirror * out.
    /// </summary>
    public static Vector4 Matrix(int clockwiseDegrees, bool mirror)
    {
      var rad = clockwiseDegrees * Mathf.Deg2Rad;
      var cos = Mathf.Round(Mathf.Cos(rad));
      var sin = Mathf.Round(Mathf.Sin(rad));
      // R(-rot) with y pointing down: (cos, sin; -sin, cos).
      float a = cos, b = sin, c = -sin, d = cos;
      if (mirror) { a = -a; c = -c; } // multiply on the right by diag(-1, 1)
      return new Vector4(a, b, c, d);
    }
  }
}
