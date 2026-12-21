using System;
using System.IO;
using System.Runtime.InteropServices;
using Mediapipe.Tasks.Vision.HandLandmarker;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using BaseOptions = Mediapipe.Tasks.Core.BaseOptions;
using RunningMode = Mediapipe.Tasks.Vision.Core.RunningMode;

namespace HandHunt.EditorTools
{
  /// <summary>
  ///   Headless check of the camera -> MediaPipe pipeline using a still photo of a hand.
  ///   Simulates cameras with every rotation / vertical flip, runs them through the same GPU transform,
  ///   row-order probe and readback as <see cref="HandTracker"/>, and compares the landmarks with a direct
  ///   MediaPipe run on the upright photo.
  ///   Unity.exe -batchmode -projectPath . -executeMethod HandHunt.EditorTools.PipelineCheck.Run -rgba photo.rgba -size 640x480
  /// </summary>
  public static class PipelineCheck
  {
    private const float Tolerance = 0.03f;

    public static void Run()
    {
      var failures = 0;
      try
      {
        failures = RunChecks();
      }
      catch (Exception e)
      {
        Debug.LogException(e);
        failures = 99;
      }
      Debug.Log(failures == 0 ? "[PipelineCheck] ALL PASSED" : $"[PipelineCheck] FAILURES: {failures}");
      if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
    }

    private static int RunChecks()
    {
      var args = Environment.GetCommandLineArgs();
      var rgbaPath = Arg(args, "-rgba");
      var size = Arg(args, "-size").Split('x');
      int w = int.Parse(size[0]), h = int.Parse(size[1]);
      var topDown = File.ReadAllBytes(rgbaPath);

      // Downscale 4x (nearest) to keep the CPU-side simulation cheap.
      var (small, sw, sh) = Downscale(topDown, w, h, 4);

      var model = File.ReadAllBytes("Assets/HandHunt/Resources/hand_landmarker.bytes");
      using var landmarker = HandLandmarker.CreateFromOptions(new HandLandmarkerOptions(
        new BaseOptions(BaseOptions.Delegate.CPU, modelAssetBuffer: model), RunningMode.IMAGE, 1));

      var reference = Detect(landmarker, small, sw, sh);
      if (reference == null)
      {
        Debug.LogError("[PipelineCheck] No hand found in the reference image");
        return 1;
      }
      Debug.Log($"[PipelineCheck] reference: wrist {reference.image[0]:F3} thumbTip {reference.image[4]:F3} indexTip {reference.image[8]:F3}");
      LogGestures("reference", reference);

      var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/HandHunt/Resources/HandHuntCamBlit.shader");
      var material = new Material(shader);
      var flipRows = HandTracker.ReadbackStartsWithBottomRow(material);
      Debug.Log($"[PipelineCheck] graphics {SystemInfo.graphicsDeviceType}, async readback {SystemInfo.supportsAsyncGPUReadback}, flipRows {flipRows}");

      var failures = 0;
      foreach (var rotation in new[] { 0, 90, 180, 270 })
      foreach (var vflip in new[] { false, true })
      foreach (var mirror in new[] { false, true })
      {
        var (camPixels, cw, ch) = SimulateCamera(small, sw, sh, rotation, vflip);
        var camTex = new Texture2D(cw, ch, TextureFormat.RGBA32, false);
        camTex.LoadRawTextureData(ReverseRows(camPixels, cw, ch)); // Unity textures start at the bottom row
        camTex.Apply();

        var sideways = rotation == 90 || rotation == 270;
        int ow = sideways ? ch : cw, oh = sideways ? cw : ch;
        var rt = new RenderTexture(ow, oh, 0, RenderTextureFormat.ARGB32);
        material.SetVector("_Xform", HandTracker.BuildTransform(rotation, vflip, mirror, flipRows));
        Graphics.Blit(camTex, rt, material);
        var req = AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32);
        req.WaitForCompletion();
        var pixels = req.GetData<byte>().ToArray();

        var frame = Detect(landmarker, pixels, ow, oh);
        string verdict;
        if (frame == null)
        {
          verdict = "FAIL (no hand)";
          failures++;
        }
        else
        {
          var error = 0f;
          for (var i = 0; i < HandFrame.LandmarkCount; i++)
          {
            var expected = reference.image[i];
            if (mirror) expected.x = 1f - expected.x;
            error += Mathf.Abs(frame.image[i].x - expected.x) + Mathf.Abs(frame.image[i].y - expected.y);
          }
          error /= HandFrame.LandmarkCount * 2;
          var ok = error < Tolerance;
          if (!ok) failures++;
          verdict = $"{(ok ? "ok" : "FAIL")} mean error {error:F4}";
        }
        Debug.Log($"[PipelineCheck] rotation {rotation,3} vflip {vflip,-5} mirror {mirror,-5}: {verdict}");
        UnityEngine.Object.DestroyImmediate(camTex);
        rt.Release();
        UnityEngine.Object.DestroyImmediate(rt);
      }
      return failures;
    }

    private static HandFrame Detect(HandLandmarker landmarker, byte[] topDownRgba, int w, int h)
    {
      var handle = GCHandle.Alloc(topDownRgba, GCHandleType.Pinned);
      try
      {
        var result = HandLandmarkerResult.Alloc(1);
        bool found;
        using (var image = new Mediapipe.Image(Mediapipe.ImageFormat.Types.Format.Srgba, w, h, w * 4, handle.AddrOfPinnedObject(), Keep))
          found = landmarker.TryDetect(image, null, ref result);
        if (!found || result.handLandmarks == null || result.handLandmarks.Count == 0) return null;
        var frame = new HandFrame { hasHand = true };
        for (var i = 0; i < HandFrame.LandmarkCount; i++)
        {
          var p = result.handLandmarks[0].landmarks[i];
          var q = result.handWorldLandmarks[0].landmarks[i];
          frame.image[i] = new Vector3(p.x, p.y, p.z);
          frame.world[i] = new Vector3(q.x, q.y, q.z);
        }
        return frame;
      }
      finally
      {
        handle.Free();
      }
    }

    private static void LogGestures(string label, HandFrame frame)
    {
      var palm = HandPose.PalmSize(frame.world);
      var text = $"[PipelineCheck] {label}: palm center {HandPose.PalmCenter(frame.image):F3}, palm size {palm * 100f:F1} cm";
      for (var f = 0; f < 4; f++)
        text += $"\n  {HandPose.FingerNames[f],-6} bend {HandPose.FingerBendDegrees(frame.world, f),6:F1} deg, thumb distance {HandPose.ThumbToFingertip(frame.world, f, palm):F2} palms";
      Debug.Log(text);
    }

    /// <summary>
    ///   What a camera would deliver if Unity reported this videoRotationAngle (rotate clockwise to view)
    ///   and videoVerticallyMirrored: the upright photo turned counter-clockwise, then flipped.
    /// </summary>
    private static (byte[], int, int) SimulateCamera(byte[] upright, int w, int h, int rotation, bool vflip)
    {
      var pixels = upright;
      for (var r = 0; r < rotation / 90; r++)
      {
        pixels = RotateCounterClockwise(pixels, w, h);
        (w, h) = (h, w);
      }
      if (vflip) pixels = ReverseRows(pixels, w, h);
      return (pixels, w, h);
    }

    // Top-down buffers: (x, y) with y = 0 at the top.
    private static byte[] RotateCounterClockwise(byte[] src, int w, int h)
    {
      var dst = new byte[src.Length];
      for (var y = 0; y < h; y++)
      for (var x = 0; x < w; x++)
      {
        // CCW: source (x, y) -> destination (y, w - 1 - x) in a h-wide image.
        int dx = y, dy = w - 1 - x;
        Buffer.BlockCopy(src, (y * w + x) * 4, dst, (dy * h + dx) * 4, 4);
      }
      return dst;
    }

    private static byte[] ReverseRows(byte[] src, int w, int h)
    {
      var dst = new byte[src.Length];
      var stride = w * 4;
      for (var y = 0; y < h; y++) Buffer.BlockCopy(src, y * stride, dst, (h - 1 - y) * stride, stride);
      return dst;
    }

    private static (byte[], int, int) Downscale(byte[] src, int w, int h, int factor)
    {
      int sw = w / factor, sh = h / factor;
      var dst = new byte[sw * sh * 4];
      for (var y = 0; y < sh; y++)
      for (var x = 0; x < sw; x++)
        Buffer.BlockCopy(src, ((y * factor) * w + x * factor) * 4, dst, (y * sw + x) * 4, 4);
      return (dst, sw, sh);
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
