using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace HandHunt
{
  /// <summary>
  ///   Keeps hand tracking on the fast CPU cores. Android's scheduler can place short, bursty work like per-frame
  ///   inference on the slow cores (on the Snapdragon 685: 4x Cortex-A53 next to 4x Cortex-A73), which roughly
  ///   halves its speed. Affinity is per thread, and threads inherit it from the thread that creates them, so pinning
  ///   the tracker's worker before it creates MediaPipe also pins MediaPipe's own executor and XNNPACK threads.
  /// </summary>
  public static class CpuAffinity
  {
    /// <summary>Bit mask of the fast cores: max frequency above the midpoint of all cores (the rule ncnn uses).</summary>
    public static ulong FastCoreMask { get; } = DetectFastCores();
    public static ulong AllCoreMask { get; } = SystemInfo.processorCount >= 64 ? ulong.MaxValue : (1UL << SystemInfo.processorCount) - 1;
    public static string Description => Describe(FastCoreMask);

    /// <summary>Restricts the calling thread to <paramref name="mask"/>. Returns false where unsupported.</summary>
    public static bool PinCurrentThread(ulong mask)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
      try
      {
        // pid 0 = the calling thread. 8 bytes of mask covers 64 cores.
        return sched_setaffinity(0, (IntPtr)8, ref mask) == 0;
      }
      catch (Exception e)
      {
        Debug.LogWarning("[CpuAffinity] sched_setaffinity unavailable: " + e.Message);
        return false;
      }
#else
      return false;
#endif
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    [DllImport("libc", SetLastError = true)]
    private static extern int sched_setaffinity(int pid, IntPtr cpusetsize, ref ulong mask);
#endif

    private static ulong DetectFastCores()
    {
      var count = Mathf.Clamp(SystemInfo.processorCount, 1, 64);
      var freq = new long[count];
      long min = long.MaxValue, max = 0;
      for (var i = 0; i < count; i++)
      {
        try
        {
          var path = $"/sys/devices/system/cpu/cpu{i}/cpufreq/cpuinfo_max_freq";
          freq[i] = File.Exists(path) ? long.Parse(File.ReadAllText(path).Trim()) : 0;
        }
        catch (Exception)
        {
          freq[i] = 0;
        }
        if (freq[i] <= 0) continue;
        min = Math.Min(min, freq[i]);
        max = Math.Max(max, freq[i]);
      }
      var all = count >= 64 ? ulong.MaxValue : (1UL << count) - 1;
      if (max == 0 || max == min) return all; // unknown or all cores alike
      var mid = (min + max) / 2;
      ulong mask = 0;
      for (var i = 0; i < count; i++)
        if (freq[i] > mid) mask |= 1UL << i;
      return mask != 0 ? mask : all;
    }

    private static string Describe(ulong mask)
    {
      var text = "";
      for (var i = 0; i < 64; i++)
        if ((mask & (1UL << i)) != 0) text += (text.Length > 0 ? "," : "") + i;
      return text;
    }
  }
}
