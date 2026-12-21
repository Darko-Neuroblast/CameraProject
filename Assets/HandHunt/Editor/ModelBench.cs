using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Mediapipe.Tasks.Vision.HandLandmarker;
using UnityEditor;
using UnityEngine;
using BaseOptions = Mediapipe.Tasks.Core.BaseOptions;
using Debug = UnityEngine.Debug;
using RunningMode = Mediapipe.Tasks.Vision.Core.RunningMode;

namespace HandHunt.EditorTools
{
  /// <summary>
  ///   Compares hand model bundles and input resolutions on a still photo of a hand:
  ///   speed (first-frame detection vs steady tracking), precision (error against a high-resolution reference)
  ///   and consistency (landmark jitter under simulated camera noise).
  ///   Errors and jitter are given in % of palm length (wrist to middle knuckle).
  ///   Unity.exe -batchmode -projectPath . -executeMethod HandHunt.EditorTools.ModelBench.Run
  ///     -rgba photo.rgba -size WxH -bundles "A=a.task;B=b.task"
  /// </summary>
  public static class ModelBench
  {
    private const int Frames = 40, Warmup = 8;
    private const int NoiseAmplitude = 6; // +-6 of 255, a typical phone-camera noise level indoors

    public static void Run()
    {
      var ok = true;
      try
      {
        RunBench(Environment.GetCommandLineArgs());
      }
      catch (Exception e)
      {
        Debug.LogException(e);
        ok = false;
      }
      if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
    }

    /// <summary>Same as <see cref="Run"/>, with the arguments passed in (for an open Editor, e.g. through MCP).</summary>
    public static void RunWith(params string[] args) => RunBench(args);

    private sealed class Img
    {
      public byte[] px;
      public int w, h, c; // c: bytes per pixel, 4 = RGBA, 1 = GRAY8
      public Img(int w, int h, int c = 4) { this.w = w; this.h = h; this.c = c; px = new byte[w * h * c]; }
    }

    // GrayTracking: the hand is found on a color frame, then tracked on gray frames (isolates the landmark model).
    private enum ColorMode { Rgb, GrayAsRgb, GrayTracking, Gray8 }

    private static void RunBench(string[] args)
    {
      var size = Arg(args, "-size").Split('x');
      var photo = new Img(int.Parse(size[0]), int.Parse(size[1])) { px = File.ReadAllBytes(Arg(args, "-rgba")) };
      var bundles = new List<(string name, byte[] bytes)>();
      foreach (var entry in Arg(args, "-bundles").Split(';'))
      {
        var kv = entry.Split('=');
        bundles.Add((kv[0], File.ReadAllBytes(kv[1])));
      }

      var sections = Array.IndexOf(args, "-sections") >= 0 ? Arg(args, "-sections") : "mix,res,backend";
      // "Near": hand fills much of the frame. "Far": the same hand at arm's length in a 16:9 frame.
      var near = Downscale(photo, photo.w / 4, photo.h / 4);
      var farFull = FarScene(photo, 2560, 1440, 0.8f);

      if (sections.Contains("backend"))
      {
        Debug.Log("[Bench] ===== CPU backends (first bundle) =====");
        var farScene = Downscale(FarScene(photo, 2560, 1440, 0.8f), 960, 540);
        foreach (var (label, backend, threads) in new[]
                 {
                   ("TFLite default", BaseOptions.Delegate.CPU, -1),
                   ("XNNPACK auto", BaseOptions.Delegate.XNNPACK, -1),
                   ("XNNPACK 1 thread", BaseOptions.Delegate.XNNPACK, 1),
                   ("XNNPACK 2 threads", BaseOptions.Delegate.XNNPACK, 2),
                   ("XNNPACK 4 threads", BaseOptions.Delegate.XNNPACK, 4),
                 })
        {
          try
          {
            var nearStats = VideoRun(bundles[0].bytes, near, 0.4f, backend, threads);
            var farStats = VideoRun(bundles[0].bytes, farScene, 0.4f, backend, threads);
            Debug.Log($"[Bench] {label,-18} near: first {nearStats.firstMs,5:0.0} ms, tracking {nearStats.trackMs,5:0.0} ms, jitter {nearStats.jitter:0.00}% | far@960: tracking {farStats.trackMs,5:0.0} ms, found {farStats.foundRate:P0}");
          }
          catch (Exception e)
          {
            Debug.LogError($"[Bench] {label}: failed: {e.Message}");
          }
        }
      }
      if (sections.Contains("mono")) ResolutionAndColor(photo, bundles[0].bytes);
      if (!sections.Contains("mix") && !sections.Contains("res")) return;

      Debug.Log("[Bench] ===== Model mixes =====");
      var reference = bundles[0];
      var farAt960 = Downscale(farFull, 960, 540);
      HandFrame nearRef = null, farRef = null;
      foreach (var (name, bytes) in bundles)
      {
        try
        {
          var nearStats = VideoRun(bytes, near);
          var farStats = VideoRun(bytes, farAt960);
          nearRef ??= nearStats.mean;
          farRef ??= farStats.mean;
          Debug.Log($"[Bench] {name,-18} size {bytes.Length / 1048576f:0.00} MB | " +
                    $"near: first {nearStats.firstMs,5:0.0} ms, tracking {nearStats.trackMs,5:0.0} ms, jitter {nearStats.jitter,5:0.00}%, vs {reference.name} {Error(nearStats.mean, nearRef, near),5:0.00}% | " +
                    $"far@960: found {farStats.foundRate:P0}, tracking {farStats.trackMs,5:0.0} ms, jitter {farStats.jitter,5:0.00}%, vs {reference.name} {Error(farStats.mean, farRef, farAt960),5:0.00}%");
        }
        catch (Exception e)
        {
          Debug.LogError($"[Bench] {name}: failed: {e.Message}");
        }
      }

      // Resolution x presence threshold, over six arm's-length scenes (three hand sizes, two positions).
      Debug.Log("[Bench] ===== Input resolution x presence threshold (6 arm's-length scenes, first bundle) =====");
      var scenes = new List<(Img full, HandFrame truth)>();
      foreach (var fraction in new[] { 0.65f, 0.8f, 1f })
      foreach (var x in new[] { 0.35f, 0.65f })
      {
        var full = FarScene(photo, 2560, 1440, fraction, x);
        var truth = ImageRun(reference.bytes, full);
        if (truth == null) continue;
        float minY = 1f, maxY = 0f;
        foreach (var p in truth.image) { minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); }
        Debug.Log($"[Bench] scene {scenes.Count}: hand spans {100f * (maxY - minY):0}% of frame height, palm {PalmPixels(truth, full):0} px at 2560x1440");
        scenes.Add((full, truth));
      }
      foreach (var presence in new[] { 0.5f, 0.4f, 0.3f })
      foreach (var longSide in new[] { 640, 960, 1280 })
      {
        float found = 0f, jitter = 0f, error = 0f, ms = 0f;
        var counted = 0;
        foreach (var (full, truth) in scenes)
        {
          var img = Downscale(full, longSide, longSide * 1440 / 2560);
          var stats = VideoRun(reference.bytes, img, presence);
          found += stats.foundRate;
          ms += stats.trackMs;
          if (stats.mean == null) continue;
          jitter += stats.jitter;
          error += Error(stats.mean, truth, img);
          counted++;
        }
        var n = scenes.Count;
        Debug.Log($"[Bench] presence {presence:0.0} @ {longSide,4}: found {found / n:P0} | jitter {jitter / Mathf.Max(1, counted),5:0.00}% | " +
                  $"error vs full-res {error / Mathf.Max(1, counted),5:0.00}% | tracking {ms / n,5:0.0} ms");
      }
    }

    /// <summary>
    ///   Lower input resolutions and monochrome input, against a full-resolution color reference.
    ///   GrayAsRgb: luma copied into R, G and B (same buffer size; isolates the accuracy cost of losing color).
    ///   Gray8: one byte per pixel (what a monochrome readback would hand to MediaPipe).
    /// </summary>
    private static void ResolutionAndColor(Img photo, byte[] model)
    {
      Debug.Log("[Bench] ===== Input resolution x color (arm's-length scenes, XNNPACK 4 threads) =====");
      // Reference: tracking on the full 2560x1440 color frame, so every variant is compared like for like.
      var scenes = new List<(Img full, HandFrame truth, float span)>();
      foreach (var fraction in new[] { 0.45f, 0.55f, 0.65f, 0.8f, 0.9f, 1f })
      foreach (var x in new[] { 0.35f, 0.65f })
      {
        var full = FarScene(photo, 2560, 1440, fraction, x);
        var truth = VideoRun(model, full, 0.4f, BaseOptions.Delegate.XNNPACK, 4).mean;
        if (truth == null)
        {
          Debug.Log($"[Bench] scene {fraction:0.00}/{x:0.00}: no hand found even at 2560x1440, skipped");
          continue;
        }
        float minY = 1f, maxY = 0f;
        foreach (var p in truth.image) { minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); }
        Debug.Log($"[Bench] scene {scenes.Count}: hand spans {100f * (maxY - minY):0}% of frame height");
        scenes.Add((full, truth, maxY - minY));
      }
      // Gray on a close-up, where the hand fills the frame: does the palm detector work on gray at all?
      var nearGray = VideoRun(model, Convert(Downscale(photo, photo.w / 4, photo.h / 4), ColorMode.GrayAsRgb), 0.4f, BaseOptions.Delegate.XNNPACK, 4);
      Debug.Log($"[Bench] gray close-up (hand fills the frame): found {nearGray.foundRate:P0}");

      foreach (var mode in new[] { ColorMode.Rgb, ColorMode.GrayAsRgb, ColorMode.GrayTracking, ColorMode.Gray8 })
      foreach (var longSide in new[] { 960, 800, 640, 480, 320 })
      {
        var shortSide = longSide * 1440 / 2560;
        float found = 0f, jitter = 0f, error = 0f, ms = 0f, firstMs = 0f;
        float smallFound = 0f, smallError = 0f;
        int counted = 0, small = 0, smallCounted = 0;
        try
        {
          foreach (var (full, truth, span) in scenes)
          {
            var color = Downscale(full, longSide, shortSide);
            var img = Convert(color, mode);
            var stats = VideoRun(model, img, 0.4f, BaseOptions.Delegate.XNNPACK, 4, mode == ColorMode.GrayTracking ? color : null);
            found += stats.foundRate;
            ms += stats.trackMs;
            firstMs += stats.firstMs;
            var isSmall = span < 0.15f; // a hand at ~1.5 m or more
            if (isSmall) { small++; smallFound += stats.foundRate; }
            if (stats.mean == null) continue;
            jitter += stats.jitter;
            var e = Error(stats.mean, truth, img);
            error += e;
            counted++;
            if (isSmall) { smallError += e; smallCounted++; }
          }
        }
        catch (Exception e)
        {
          var message = e.Message.Split('\n')[0];
          Debug.LogError($"[Bench] {mode} @ {longSide}: failed: {message.Substring(0, Math.Min(160, message.Length))}");
          break;
        }
        var n = scenes.Count;
        var kb = longSide * shortSide * (mode == ColorMode.Gray8 ? 1 : 4) / 1024f;
        var smallText = small > 0 ? $" | small hands: found {smallFound / small:P0}, error {smallError / Mathf.Max(1, smallCounted):0.00}%" : "";
        Debug.Log($"[Bench] {mode,-9} @ {longSide,4}x{shortSide,-3} {kb,6:0} KB/frame | found {found / n:P0} | jitter {jitter / Mathf.Max(1, counted),5:0.00}% | " +
                  $"error vs full-res color {error / Mathf.Max(1, counted),5:0.00}% | tracking {ms / n,5:0.00} ms | detect {firstMs / n,5:0.0} ms{smallText}");
      }
    }

    private static Img Convert(Img rgba, ColorMode mode)
    {
      if (mode == ColorMode.Rgb) return rgba;
      if (mode == ColorMode.GrayTracking) mode = ColorMode.GrayAsRgb;
      var dst = new Img(rgba.w, rgba.h, mode == ColorMode.Gray8 ? 1 : 4);
      var s = rgba.px;
      for (int i = 0, o = 0; i < s.Length; i += 4, o += dst.c)
      {
        var y = (byte)((77 * s[i] + 150 * s[i + 1] + 29 * s[i + 2]) >> 8); // BT.601 luma
        dst.px[o] = y;
        if (dst.c == 1) continue;
        dst.px[o + 1] = y;
        dst.px[o + 2] = y;
        dst.px[o + 3] = 255;
      }
      return dst;
    }

    private struct Stats
    {
      public float firstMs, trackMs, jitter, foundRate;
      public HandFrame mean;
    }

    /// <summary>Feeds the same scene with fresh camera noise each frame, like a phone held still.</summary>
    /// <param name="firstFrame">Optional different image for frame 0 (e.g. color, before switching to gray).</param>
    private static Stats VideoRun(byte[] model, Img scene, float presence = 0.4f, BaseOptions.Delegate backend = BaseOptions.Delegate.CPU, int threads = -1, Img firstFrame = null)
    {
      using var landmarker = HandLandmarker.CreateFromOptions(new HandLandmarkerOptions(
        new BaseOptions(backend, modelAssetBuffer: model, numThreads: threads), RunningMode.VIDEO, 1, 0.5f, presence, 0.4f));
      var result = HandLandmarkerResult.Alloc(1);
      var frames = new List<HandFrame>();
      var stats = new Stats();
      var trackTotal = 0.0;
      var trackCount = 0;
      var found = 0;
      var noisy = new Img(scene.w, scene.h, scene.c);
      var rng = new System.Random(1234);
      var watch = new Stopwatch();
      for (var i = 0; i < Frames; i++)
      {
        AddNoise(i == 0 && firstFrame != null ? firstFrame : scene, noisy, rng);
        watch.Restart();
        var frame = Detect(landmarker, noisy, i * 33L, ref result, true);
        var ms = watch.Elapsed.TotalMilliseconds;
        if (i == 0) stats.firstMs = (float)ms;
        if (i >= Warmup)
        {
          trackTotal += ms;
          trackCount++;
          if (frame != null)
          {
            found++;
            frames.Add(frame);
          }
        }
      }
      stats.trackMs = (float)(trackTotal / trackCount);
      stats.foundRate = found / (float)trackCount;
      if (frames.Count == 0) return stats;

      // Mean pose and jitter (RMS distance from the mean, averaged over landmarks).
      var mean = new HandFrame { hasHand = true };
      foreach (var f in frames)
        for (var k = 0; k < HandFrame.LandmarkCount; k++) mean.image[k] += f.image[k] / frames.Count;
      var palm = PalmPixels(mean, scene);
      var sum = 0f;
      foreach (var f in frames)
        for (var k = 0; k < HandFrame.LandmarkCount; k++)
          sum += Pixels(f.image[k] - mean.image[k], scene).sqrMagnitude;
      stats.jitter = 100f * Mathf.Sqrt(sum / (frames.Count * HandFrame.LandmarkCount)) / palm;
      stats.mean = mean;
      return stats;
    }

    private static HandFrame ImageRun(byte[] model, Img scene)
    {
      using var landmarker = HandLandmarker.CreateFromOptions(new HandLandmarkerOptions(
        new BaseOptions(BaseOptions.Delegate.CPU, modelAssetBuffer: model), RunningMode.IMAGE, 1));
      var result = HandLandmarkerResult.Alloc(1);
      return Detect(landmarker, scene, 0, ref result, false);
    }

    private static HandFrame Detect(HandLandmarker landmarker, Img img, long timestamp, ref HandLandmarkerResult result, bool video)
    {
      var handle = GCHandle.Alloc(img.px, GCHandleType.Pinned);
      try
      {
        bool found;
        var format = img.c == 1 ? Mediapipe.ImageFormat.Types.Format.Gray8 : Mediapipe.ImageFormat.Types.Format.Srgba;
        using (var image = new Mediapipe.Image(format, img.w, img.h, img.w * img.c, handle.AddrOfPinnedObject(), Keep))
          found = video ? landmarker.TryDetectForVideo(image, timestamp, null, ref result) : landmarker.TryDetect(image, null, ref result);
        if (!found || result.handLandmarks == null || result.handLandmarks.Count == 0) return null;
        var frame = new HandFrame { hasHand = true };
        for (var i = 0; i < HandFrame.LandmarkCount; i++)
        {
          var p = result.handLandmarks[0].landmarks[i];
          frame.image[i] = new Vector3(p.x, p.y, 0f);
        }
        return frame;
      }
      finally
      {
        handle.Free();
      }
    }

    /// <summary>Mean landmark distance between two results, in % of palm length.</summary>
    private static float Error(HandFrame a, HandFrame b, Img img)
    {
      if (a == null || b == null) return float.NaN;
      var sum = 0f;
      for (var k = 0; k < HandFrame.LandmarkCount; k++) sum += Pixels(a.image[k] - b.image[k], img).magnitude;
      return 100f * sum / HandFrame.LandmarkCount / PalmPixels(b, img);
    }

    private static Vector2 Pixels(Vector3 normalized, Img img) => new Vector2(normalized.x * img.w, normalized.y * img.h);
    private static float PalmPixels(HandFrame f, Img img) => Pixels(f.image[0] - f.image[9], img).magnitude;

    private static void AddNoise(Img src, Img dst, System.Random rng)
    {
      var s = src.px;
      var d = dst.px;
      if (src.c == 1)
      {
        for (var i = 0; i < s.Length; i++) d[i] = Clamp(s[i] + rng.Next(-NoiseAmplitude, NoiseAmplitude + 1));
        return;
      }
      for (var i = 0; i < s.Length; i += 4)
      {
        var n = rng.Next(-NoiseAmplitude, NoiseAmplitude + 1);
        d[i] = Clamp(s[i] + n);
        d[i + 1] = Clamp(s[i + 1] + n);
        d[i + 2] = Clamp(s[i + 2] + n);
        d[i + 3] = 255;
      }
    }

    private static byte Clamp(int v) => (byte)(v < 0 ? 0 : v > 255 ? 255 : v);

    /// <summary>Area-average downscale (what a good GPU downsample approximates).</summary>
    private static Img Downscale(Img src, int w, int h)
    {
      var dst = new Img(w, h);
      var sx = src.w / (float)w;
      var sy = src.h / (float)h;
      for (var y = 0; y < h; y++)
      {
        int y0 = (int)(y * sy), y1 = Math.Max(y0 + 1, (int)((y + 1) * sy));
        for (var x = 0; x < w; x++)
        {
          int x0 = (int)(x * sx), x1 = Math.Max(x0 + 1, (int)((x + 1) * sx));
          int r = 0, g = 0, b = 0, n = 0;
          for (var yy = y0; yy < y1 && yy < src.h; yy++)
          for (var xx = x0; xx < x1 && xx < src.w; xx++)
          {
            var i = (yy * src.w + xx) * 4;
            r += src.px[i];
            g += src.px[i + 1];
            b += src.px[i + 2];
            n++;
          }
          var o = (y * w + x) * 4;
          dst.px[o] = (byte)(r / n);
          dst.px[o + 1] = (byte)(g / n);
          dst.px[o + 2] = (byte)(b / n);
          dst.px[o + 3] = 255;
        }
      }
      return dst;
    }

    /// <summary>The photo shrunk to <paramref name="heightFraction"/> of a neutral 16:9 frame: a hand at arm's length.</summary>
    private static Img FarScene(Img photo, int w, int h, float heightFraction, float centerX = 0.6f)
    {
      var scene = new Img(w, h);
      for (var i = 0; i < scene.px.Length; i += 4)
      {
        scene.px[i] = 120;
        scene.px[i + 1] = 118;
        scene.px[i + 2] = 112;
        scene.px[i + 3] = 255;
      }
      var ph = (int)(h * heightFraction);
      var pw = ph * photo.w / photo.h;
      var small = Downscale(photo, pw, ph);
      int ox = Mathf.Clamp((int)(w * centerX) - pw / 2, 0, w - pw), oy = Mathf.Clamp(h / 2 - ph / 2, 0, h - ph);
      for (var y = 0; y < ph; y++)
        Buffer.BlockCopy(small.px, y * pw * 4, scene.px, ((oy + y) * w + ox) * 4, pw * 4);
      return scene;
    }

    private static string Arg(string[] args, string name)
    {
      var i = Array.IndexOf(args, name);
      if (i < 0 || i + 1 >= args.Length) throw new ArgumentException("Missing argument " + name);
      return args[i + 1];
    }

    private static readonly Mediapipe.ImageFrame.Deleter Keep = NoDelete;
    [AOT.MonoPInvokeCallback(typeof(Mediapipe.ImageFrame.Deleter))]
    private static void NoDelete(IntPtr _) { }
  }
}
