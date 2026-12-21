using System.Text;
using UnityEditor;
using UnityEngine;

namespace HandHunt.EditorTools
{
  /// <summary>
  ///   Checks the native camera's YUV converter against plain image operations: for every rotation and mirror setting,
  ///   each output pixel must come from the source pixel that rotating the image clockwise (then mirroring) puts there.
  ///   Menu: HandHunt / Check YUV Converter.
  /// </summary>
  public static class ConverterCheck
  {
    [MenuItem("HandHunt/Check YUV Converter")]
    public static void RunMenu() => Debug.Log(Run());

    public static unsafe string Run()
    {
      const int w = 8, h = 6;
      var y = new byte[w * h];
      var uv = new byte[w * h]; // generous; filled with 128 so the output is gray = Y
      for (var i = 0; i < y.Length; i++) y[i] = (byte)(i * 5); // unique per pixel (0..235)
      for (var i = 0; i < uv.Length; i++) uv[i] = 128;

      var report = new StringBuilder();
      var failures = 0;
      foreach (var rotation in new[] { 0, 90, 180, 270 })
      foreach (var mirror in new[] { false, true })
      {
        var sideways = rotation % 180 != 0;
        int ow = sideways ? h : w, oh = sideways ? w : h;
        var dst = new byte[ow * oh * 4];
        var m = YuvConverter.Matrix(rotation, mirror);
        fixed (byte* py = y)
        fixed (byte* puv = uv)
        fixed (byte* pd = dst)
          YuvConverter.ToRgba(py, puv, puv, w, w, 1, w, h, pd, ow, oh, m.x, m.y, m.z, m.w);

        var expected = Expected(y, w, h, rotation, mirror, out var ew, out var eh);
        var bad = ew != ow || eh != oh ? ow * oh : 0;
        for (var i = 0; bad == 0 && i < ow * oh; i++)
          if (dst[i * 4] != expected[i]) bad++;
        failures += bad > 0 ? 1 : 0;
        report.Append($"rot {rotation,3} mirror {(mirror ? "on " : "off")}: {(bad == 0 ? "ok" : bad + " pixels wrong")}\n");
      }
      return (failures == 0 ? "[ConverterCheck] all 8 cases match\n" : $"[ConverterCheck] {failures} of 8 cases FAILED\n") + report;
    }

    /// <summary>Reference: rotate the image clockwise in 90 degree steps, then mirror horizontally.</summary>
    private static byte[] Expected(byte[] src, int w, int h, int rotation, bool mirror, out int ow, out int oh)
    {
      var img = (byte[])src.Clone();
      int cw = w, ch = h;
      for (var r = 0; r < rotation / 90; r++)
      {
        // Clockwise: the top row becomes the right column.
        var next = new byte[cw * ch];
        int nw = ch, nh = cw;
        for (var yy = 0; yy < ch; yy++)
        for (var xx = 0; xx < cw; xx++)
          next[xx * nw + (nw - 1 - yy)] = img[yy * cw + xx];
        img = next;
        cw = nw;
        ch = nh;
      }
      if (mirror)
      {
        var next = new byte[cw * ch];
        for (var yy = 0; yy < ch; yy++)
        for (var xx = 0; xx < cw; xx++)
          next[yy * cw + (cw - 1 - xx)] = img[yy * cw + xx];
        img = next;
      }
      ow = cw;
      oh = ch;
      return img;
    }
  }
}
