using System;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;

namespace HandHunt
{
  /// <summary>
  ///   Front camera through Android's native Camera2 API (libcamera2ndk + libmediandk), called directly from C#.
  ///   Frames arrive as YUV planes in CPU memory and are converted straight into the buffer MediaPipe reads:
  ///   no WebCamTexture, no GPU blit and no GPU-to-CPU readback (which Unity says adds a few frames of latency).
  ///   Android only; everything else returns an error.
  /// </summary>
  public sealed unsafe class NdkCamera : IDisposable
  {
    public int Width { get; private set; }
    public int Height { get; private set; }
    public int SensorOrientation { get; private set; }
    public bool FrontFacing { get; private set; }
    public int Fps { get; private set; }
    public string Description { get; private set; } = "";
    /// <summary>Set from the camera's own threads if the device disconnects or fails.</summary>
    public string Error => _error;

    /// <summary>Frames delivered by the camera since the last call (for the fps readout).</summary>
    public static int TakeFrameCount() => Interlocked.Exchange(ref s_frames, 0);
    /// <summary>Frames delivered since the app started; its parity drives every-other-frame tracking.</summary>
    public static long TotalFrames => Interlocked.Read(ref s_total);
    private static long s_total;

#pragma warning disable 0169, 0414, 0649 // set only by the Android code paths
    private static NdkCamera s_current;
    private static int s_frames;
    private volatile string _error;
    private Action _onFrame;
    private bool _realtimeTimestamps;
#pragma warning restore 0169, 0414, 0649
    private readonly object _lock = new object();
    private bool _disposed;

    private IntPtr _manager, _device, _reader, _window, _container, _sessionOutput, _target, _request, _session;
    private IntPtr _cameraId, _deviceCallbacks, _sessionCallbacks, _imageListener;

    /// <summary>Opens the camera closest to the requested size and frame rate. Returns null and an error on failure.</summary>
    public static NdkCamera Open(int width, int height, int fps, bool front, Action onFrame, out string error)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
      var camera = new NdkCamera { _onFrame = onFrame };
      try
      {
        error = camera.OpenInternal(width, height, fps, front);
      }
      catch (Exception e)
      {
        error = e.GetType().Name + ": " + e.Message;
      }
      if (error == null) return camera;
      camera.Dispose();
      return null;
#else
      error = "the native camera is Android only";
      return null;
#endif
    }

    /// <summary>
    ///   Worker thread: takes the newest camera frame (if any), converts it into <paramref name="dst"/>
    ///   (<paramref name="dstW"/> x <paramref name="dstH"/> RGBA, mapped with <paramref name="matrix"/>) and frees it.
    ///   Returns false when no new frame is waiting.
    /// </summary>
    public bool ConvertLatest(byte* dst, int dstW, int dstH, Vector4 matrix, out double ageSeconds)
    {
      ageSeconds = 0;
      lock (_lock)
      {
        if (_disposed || _reader == IntPtr.Zero) return false;
        if (AImageReader_acquireLatestImage(_reader, out var image) != 0 || image == IntPtr.Zero) return false;
        try
        {
          AImage_getWidth(image, out var w);
          AImage_getHeight(image, out var h);
          AImage_getPlaneRowStride(image, 0, out var yStride);
          AImage_getPlaneRowStride(image, 1, out var uvStride);
          AImage_getPlanePixelStride(image, 1, out var uvPixelStride);
          AImage_getPlaneData(image, 0, out var y, out _);
          AImage_getPlaneData(image, 1, out var u, out _);
          AImage_getPlaneData(image, 2, out var v, out _);
          AImage_getTimestamp(image, out var timestamp);
          YuvConverter.ToRgba((byte*)y, (byte*)u, (byte*)v, yStride, uvStride, uvPixelStride, w, h,
            dst, dstW, dstH, matrix.x, matrix.y, matrix.z, matrix.w);
          ageSeconds = Age(timestamp);
        }
        finally
        {
          AImage_delete(image);
        }
        return true;
      }
    }

    /// <summary>Worker thread: drops the newest frame without converting it (for every-other-frame tracking).</summary>
    public void Skip()
    {
      lock (_lock)
      {
        if (_disposed || _reader == IntPtr.Zero) return;
        if (AImageReader_acquireLatestImage(_reader, out var image) == 0 && image != IntPtr.Zero) AImage_delete(image);
      }
    }

    public void Dispose()
    {
      lock (_lock)
      {
        if (_disposed) return;
        _disposed = true;
#if UNITY_ANDROID && !UNITY_EDITOR
        if (s_current == this) s_current = null;
        if (_reader != IntPtr.Zero) AImageReader_setImageListener(_reader, IntPtr.Zero);
        if (_session != IntPtr.Zero)
        {
          ACameraCaptureSession_stopRepeating(_session);
          ACameraCaptureSession_close(_session);
        }
        if (_device != IntPtr.Zero) ACameraDevice_close(_device);
        if (_request != IntPtr.Zero) ACaptureRequest_free(_request);
        if (_target != IntPtr.Zero) ACameraOutputTarget_free(_target);
        if (_sessionOutput != IntPtr.Zero) ACaptureSessionOutput_free(_sessionOutput);
        if (_container != IntPtr.Zero) ACaptureSessionOutputContainer_free(_container);
        if (_reader != IntPtr.Zero) AImageReader_delete(_reader);
        if (_manager != IntPtr.Zero) ACameraManager_delete(_manager);
#endif
        _session = _device = _request = _target = _sessionOutput = _container = _reader = _manager = IntPtr.Zero;
        Free(ref _cameraId);
        Free(ref _deviceCallbacks);
        Free(ref _sessionCallbacks);
        Free(ref _imageListener);
      }
    }

    private static void Free(ref IntPtr p)
    {
      if (p != IntPtr.Zero) Marshal.FreeHGlobal(p);
      p = IntPtr.Zero;
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private string OpenInternal(int reqW, int reqH, int reqFps, bool front)
    {
      _manager = ACameraManager_create();
      if (_manager == IntPtr.Zero) return "ACameraManager_create failed";

      // Pick the camera.
      if (ACameraManager_getCameraIdList(_manager, out var list) != 0) return "cannot list cameras";
      string chosen = null;
      var chosenFront = false;
      try
      {
        var count = Marshal.ReadInt32(list, 0);
        var ids = Marshal.ReadIntPtr(list, IntPtr.Size);
        for (var i = 0; i < count; i++)
        {
          var id = Marshal.PtrToStringAnsi(Marshal.ReadIntPtr(ids, i * IntPtr.Size));
          var isFront = Facing(id) == 0;
          if (chosen == null || (isFront == front && chosenFront != front))
          {
            chosen = id;
            chosenFront = isFront;
          }
        }
      }
      finally
      {
        ACameraManager_deleteCameraIdList(list);
      }
      if (chosen == null) return "no camera";
      FrontFacing = chosenFront;
      _cameraId = Marshal.StringToHGlobalAnsi(chosen);

      // Its orientation, YUV sizes, frame-rate ranges and timestamp clock.
      if (ACameraManager_getCameraCharacteristics(_manager, _cameraId, out var meta) != 0) return "cannot read camera characteristics";
      int bestW = 0, bestH = 0, fpsLow = 0, fpsHigh = 0;
      try
      {
        if (ACameraMetadata_getConstEntry(meta, SensorOrientationTag, out var e) == 0 && e.count > 0) SensorOrientation = ((int*)e.data)[0];
        if (ACameraMetadata_getConstEntry(meta, TimestampSourceTag, out e) == 0 && e.count > 0) _realtimeTimestamps = ((byte*)e.data)[0] == 1;
        if (ACameraMetadata_getConstEntry(meta, StreamConfigurationsTag, out e) == 0)
        {
          var cfg = (int*)e.data;
          var reqAspect = reqW / (float)reqH;
          var bestScore = float.MaxValue;
          for (var i = 0; i + 3 < e.count; i += 4)
          {
            if (cfg[i] != YuvFormat || cfg[i + 3] != 0) continue; // YUV outputs only
            int w = cfg[i + 1], h = cfg[i + 2];
            // Same aspect first, then closest size.
            var score = Mathf.Abs(w / (float)h - reqAspect) * 10f + Mathf.Abs(w * h - reqW * reqH) / (float)(reqW * reqH);
            if (score < bestScore)
            {
              bestScore = score;
              bestW = w;
              bestH = h;
            }
          }
        }
        if (ACameraMetadata_getConstEntry(meta, AvailableFpsRangesTag, out e) == 0)
        {
          var r = (int*)e.data;
          for (var i = 0; i + 1 < e.count; i += 2)
          {
            int lo = r[i], hi = r[i + 1];
            // Prefer a fixed [fps, fps] range (steady timing), else the range reaching closest to fps.
            var better = fpsHigh == 0
              || (hi == reqFps && lo == reqFps)
              || (Mathf.Abs(hi - reqFps) < Mathf.Abs(fpsHigh - reqFps) && !(fpsLow == reqFps && fpsHigh == reqFps));
            if (better)
            {
              fpsLow = lo;
              fpsHigh = hi;
            }
          }
        }
      }
      finally
      {
        ACameraMetadata_free(meta);
      }
      if (bestW == 0) return "no YUV output size";
      Width = bestW;
      Height = bestH;
      Fps = fpsHigh;

      // Image reader: the camera writes YUV frames into it, we read the newest.
      if (AImageReader_new(Width, Height, YuvFormat, 3, out _reader) != 0) return "AImageReader_new failed";
      if (AImageReader_getWindow(_reader, out _window) != 0) return "AImageReader_getWindow failed";
      _imageListener = Marshal.AllocHGlobal(2 * IntPtr.Size);
      Marshal.WriteIntPtr(_imageListener, 0, IntPtr.Zero);
      Marshal.WriteIntPtr(_imageListener, IntPtr.Size, Marshal.GetFunctionPointerForDelegate(OnImage));
      s_current = this;
      if (AImageReader_setImageListener(_reader, _imageListener) != 0) return "AImageReader_setImageListener failed";

      _deviceCallbacks = Marshal.AllocHGlobal(3 * IntPtr.Size);
      Marshal.WriteIntPtr(_deviceCallbacks, 0, IntPtr.Zero);
      Marshal.WriteIntPtr(_deviceCallbacks, IntPtr.Size, Marshal.GetFunctionPointerForDelegate(OnDisconnected));
      Marshal.WriteIntPtr(_deviceCallbacks, 2 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(OnDeviceError));
      var status = ACameraManager_openCamera(_manager, _cameraId, _deviceCallbacks, out _device);
      if (status != 0) return $"cannot open camera {chosen} (status {status}; is another app or WebCamTexture still using it?)";

      if (ACaptureSessionOutputContainer_create(out _container) != 0) return "output container failed";
      if (ACaptureSessionOutput_create(_window, out _sessionOutput) != 0) return "session output failed";
      if (ACaptureSessionOutputContainer_add(_container, _sessionOutput) != 0) return "adding session output failed";
      if (ACameraOutputTarget_create(_window, out _target) != 0) return "output target failed";
      if (ACameraDevice_createCaptureRequest(_device, TemplateRecord, out _request) != 0) return "capture request failed";
      if (ACaptureRequest_addTarget(_request, _target) != 0) return "adding request target failed";
      if (fpsHigh > 0)
      {
        var range = stackalloc int[2];
        range[0] = fpsLow;
        range[1] = fpsHigh;
        ACaptureRequest_setEntry_i32(_request, AeTargetFpsRangeTag, 2, range); // optional: keep the default on failure
      }

      _sessionCallbacks = Marshal.AllocHGlobal(4 * IntPtr.Size);
      Marshal.WriteIntPtr(_sessionCallbacks, 0, IntPtr.Zero);
      for (var i = 1; i <= 3; i++) Marshal.WriteIntPtr(_sessionCallbacks, i * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(OnSessionState));
      if (ACameraDevice_createCaptureSession(_device, _container, _sessionCallbacks, out _session) != 0) return "capture session failed";
      var request = _request;
      if (ACameraCaptureSession_setRepeatingRequest(_session, IntPtr.Zero, 1, &request, IntPtr.Zero) != 0) return "starting the camera stream failed";

      Description = $"{(FrontFacing ? "front" : "back")} camera {chosen}: {Width}x{Height} YUV, {fpsLow}-{fpsHigh} fps, sensor turned {SensorOrientation} deg";
      return null;
    }

    private int Facing(string id)
    {
      var idPtr = Marshal.StringToHGlobalAnsi(id);
      try
      {
        if (ACameraManager_getCameraCharacteristics(_manager, idPtr, out var meta) != 0) return -1;
        try
        {
          return ACameraMetadata_getConstEntry(meta, LensFacingTag, out var e) == 0 && e.count > 0 ? ((byte*)e.data)[0] : -1;
        }
        finally
        {
          ACameraMetadata_free(meta);
        }
      }
      finally
      {
        Marshal.FreeHGlobal(idPtr);
      }
    }

    /// <summary>Seconds between the sensor exposure and now, on the clock the camera stamps frames with.</summary>
    private double Age(long timestampNs)
    {
      if (clock_gettime(_realtimeTimestamps ? ClockBoottime : ClockMonotonic, out var now) != 0) return 0;
      var age = (now.sec * 1_000_000_000L + now.nsec - timestampNs) / 1e9;
      return age < 0 || age > 1 ? 0 : age;
    }

    // ------------------------------------------------------------------ callbacks (camera / reader threads)

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void ImageCallback(IntPtr context, IntPtr reader);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void DeviceStateCallback(IntPtr context, IntPtr device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void DeviceErrorCallback(IntPtr context, IntPtr device, int error);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SessionStateCallback(IntPtr context, IntPtr session);

    // Kept in static fields so the delegates behind the native function pointers are never collected.
    private static readonly ImageCallback OnImage = HandleImage;
    private static readonly DeviceStateCallback OnDisconnected = HandleDisconnected;
    private static readonly DeviceErrorCallback OnDeviceError = HandleDeviceError;
    private static readonly SessionStateCallback OnSessionState = HandleSessionState;

    [AOT.MonoPInvokeCallback(typeof(ImageCallback))]
    private static void HandleImage(IntPtr context, IntPtr reader)
    {
      Interlocked.Increment(ref s_frames);
      Interlocked.Increment(ref s_total);
      s_current?._onFrame?.Invoke();
    }

    [AOT.MonoPInvokeCallback(typeof(DeviceStateCallback))]
    private static void HandleDisconnected(IntPtr context, IntPtr device)
    {
      var cam = s_current;
      if (cam != null) cam._error = "camera disconnected";
    }

    [AOT.MonoPInvokeCallback(typeof(DeviceErrorCallback))]
    private static void HandleDeviceError(IntPtr context, IntPtr device, int error)
    {
      var cam = s_current;
      if (cam != null) cam._error = "camera error " + error;
    }

    [AOT.MonoPInvokeCallback(typeof(SessionStateCallback))]
    private static void HandleSessionState(IntPtr context, IntPtr session) { }

    // ------------------------------------------------------------------ NDK (values from NdkCameraMetadataTags.h / NdkImage.h)

    private const int YuvFormat = 0x23;                          // AIMAGE_FORMAT_YUV_420_888
    private const int TemplateRecord = 3;                        // steady frame rate
    private const uint LensFacingTag = (8u << 16) + 5;           // ACAMERA_LENS_FACING (0 = front)
    private const uint SensorOrientationTag = (14u << 16) + 14;  // ACAMERA_SENSOR_ORIENTATION
    private const uint StreamConfigurationsTag = (13u << 16) + 10; // ACAMERA_SCALER_AVAILABLE_STREAM_CONFIGURATIONS
    private const uint AeTargetFpsRangeTag = (1u << 16) + 5;     // ACAMERA_CONTROL_AE_TARGET_FPS_RANGE
    private const uint AvailableFpsRangesTag = (1u << 16) + 20;  // ACAMERA_CONTROL_AE_AVAILABLE_TARGET_FPS_RANGES
    private const uint TimestampSourceTag = (15u << 16) + 8;     // ACAMERA_SENSOR_INFO_TIMESTAMP_SOURCE (1 = realtime)
    private const int ClockMonotonic = 1, ClockBoottime = 7;

    [StructLayout(LayoutKind.Sequential)]
    private struct ConstEntry
    {
      public uint tag;
      public byte type;
      public uint count;
      public IntPtr data;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Timespec
    {
      public long sec;
      public long nsec;
    }

    private const string Cam = "camera2ndk";
    private const string Media = "mediandk";

    [DllImport(Cam)] private static extern IntPtr ACameraManager_create();
    [DllImport(Cam)] private static extern void ACameraManager_delete(IntPtr manager);
    [DllImport(Cam)] private static extern int ACameraManager_getCameraIdList(IntPtr manager, out IntPtr list);
    [DllImport(Cam)] private static extern void ACameraManager_deleteCameraIdList(IntPtr list);
    [DllImport(Cam)] private static extern int ACameraManager_getCameraCharacteristics(IntPtr manager, IntPtr cameraId, out IntPtr metadata);
    [DllImport(Cam)] private static extern void ACameraMetadata_free(IntPtr metadata);
    [DllImport(Cam)] private static extern int ACameraMetadata_getConstEntry(IntPtr metadata, uint tag, out ConstEntry entry);
    [DllImport(Cam)] private static extern int ACameraManager_openCamera(IntPtr manager, IntPtr cameraId, IntPtr callbacks, out IntPtr device);
    [DllImport(Cam)] private static extern int ACameraDevice_close(IntPtr device);
    [DllImport(Cam)] private static extern int ACameraDevice_createCaptureRequest(IntPtr device, int templateId, out IntPtr request);
    [DllImport(Cam)] private static extern void ACaptureRequest_free(IntPtr request);
    [DllImport(Cam)] private static extern int ACameraOutputTarget_create(IntPtr window, out IntPtr target);
    [DllImport(Cam)] private static extern void ACameraOutputTarget_free(IntPtr target);
    [DllImport(Cam)] private static extern int ACaptureRequest_addTarget(IntPtr request, IntPtr target);
    [DllImport(Cam)] private static extern int ACaptureRequest_setEntry_i32(IntPtr request, uint tag, uint count, int* data);
    [DllImport(Cam)] private static extern int ACaptureSessionOutputContainer_create(out IntPtr container);
    [DllImport(Cam)] private static extern void ACaptureSessionOutputContainer_free(IntPtr container);
    [DllImport(Cam)] private static extern int ACaptureSessionOutput_create(IntPtr window, out IntPtr output);
    [DllImport(Cam)] private static extern void ACaptureSessionOutput_free(IntPtr output);
    [DllImport(Cam)] private static extern int ACaptureSessionOutputContainer_add(IntPtr container, IntPtr output);
    [DllImport(Cam)] private static extern int ACameraDevice_createCaptureSession(IntPtr device, IntPtr outputs, IntPtr callbacks, out IntPtr session);
    [DllImport(Cam)] private static extern void ACameraCaptureSession_close(IntPtr session);
    [DllImport(Cam)] private static extern int ACameraCaptureSession_setRepeatingRequest(IntPtr session, IntPtr callbacks, int numRequests, IntPtr* requests, IntPtr sequenceId);
    [DllImport(Cam)] private static extern int ACameraCaptureSession_stopRepeating(IntPtr session);

    [DllImport(Media)] private static extern int AImageReader_new(int width, int height, int format, int maxImages, out IntPtr reader);
    [DllImport(Media)] private static extern void AImageReader_delete(IntPtr reader);
    [DllImport(Media)] private static extern int AImageReader_getWindow(IntPtr reader, out IntPtr window);
    [DllImport(Media)] private static extern int AImageReader_setImageListener(IntPtr reader, IntPtr listener);
    [DllImport("libc")] private static extern int clock_gettime(int clockId, out Timespec time);
#endif

    // Used on the worker thread; declared on every platform so the class compiles everywhere (never reached off Android).
    [DllImport("mediandk")] private static extern int AImageReader_acquireLatestImage(IntPtr reader, out IntPtr image);
    [DllImport("mediandk")] private static extern void AImage_delete(IntPtr image);
    [DllImport("mediandk")] private static extern int AImage_getTimestamp(IntPtr image, out long timestampNs);
    [DllImport("mediandk")] private static extern int AImage_getWidth(IntPtr image, out int width);
    [DllImport("mediandk")] private static extern int AImage_getHeight(IntPtr image, out int height);
    [DllImport("mediandk")] private static extern int AImage_getPlaneRowStride(IntPtr image, int plane, out int rowStride);
    [DllImport("mediandk")] private static extern int AImage_getPlanePixelStride(IntPtr image, int plane, out int pixelStride);
    [DllImport("mediandk")] private static extern int AImage_getPlaneData(IntPtr image, int plane, out IntPtr data, out int length);

#if !(UNITY_ANDROID && !UNITY_EDITOR)
    private double Age(long timestampNs) => 0;
#endif
  }
}
