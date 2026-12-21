using System.Collections.Generic;
using UnityEngine;

namespace HandHunt
{
  /// <summary>Tiny software rasterizer for building pixel-art sprites at startup (y up, like textures).</summary>
  public sealed class PixelCanvas
  {
    public readonly int width, height;
    private readonly Color32[] _pixels;
    /// <summary>Added to every shape coordinate, to leave room for outlines.</summary>
    public Vector2 offset;

    public PixelCanvas(int width, int height)
    {
      this.width = width;
      this.height = height;
      _pixels = new Color32[width * height];
    }

    public bool Filled(int x, int y) => x >= 0 && y >= 0 && x < width && y < height && _pixels[y * width + x].a > 0;

    public void Set(int x, int y, Color32 c)
    {
      if (x >= 0 && y >= 0 && x < width && y < height) _pixels[y * width + x] = c;
    }

    public void Ellipse(float cx, float cy, float rx, float ry, Color32 c, bool onlyOnFilled = false)
    {
      cx += offset.x;
      cy += offset.y;
      for (var y = 0; y < height; y++)
      for (var x = 0; x < width; x++)
      {
        var dx = (x + 0.5f - cx) / rx;
        var dy = (y + 0.5f - cy) / ry;
        if (dx * dx + dy * dy > 1f) continue;
        if (onlyOnFilled && !Filled(x, y)) continue;
        _pixels[y * width + x] = c;
      }
    }

    public void Ring(float cx, float cy, float inner, float outer, Color32 c)
    {
      for (var y = 0; y < height; y++)
      for (var x = 0; x < width; x++)
      {
        var d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy) + offset);
        if (d >= inner && d <= outer) _pixels[y * width + x] = c;
      }
    }

    public void Polygon(Color32 c, params Vector2[] points)
    {
      for (var y = 0; y < height; y++)
      for (var x = 0; x < width; x++)
      {
        if (Inside(new Vector2(x + 0.5f, y + 0.5f) - offset, points)) _pixels[y * width + x] = c;
      }
    }

    public void Rect(int x0, int y0, int x1, int y1, Color32 c)
    {
      for (var y = y0; y <= y1; y++)
      for (var x = x0; x <= x1; x++)
        Set(x, y, c);
    }

    /// <summary>Paints every empty pixel next to a filled one.</summary>
    public void Outline(Color32 c)
    {
      var add = new List<int>();
      for (var y = 0; y < height; y++)
      for (var x = 0; x < width; x++)
      {
        if (Filled(x, y)) continue;
        if (Filled(x - 1, y) || Filled(x + 1, y) || Filled(x, y - 1) || Filled(x, y + 1)) add.Add(y * width + x);
      }
      foreach (var i in add) _pixels[i] = c;
    }

    public Texture2D ToTexture(string name, FilterMode filter = FilterMode.Point, bool keepReadable = false)
    {
      var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
      {
        name = name,
        filterMode = filter,
        wrapMode = TextureWrapMode.Clamp,
      };
      tex.SetPixels32(_pixels);
      tex.Apply(false, !keepReadable); // upload, and drop the CPU copy unless still needed
      return tex;
    }

    /// <param name="tight">
    ///   Outline-hugging mesh instead of a quad. Use for large, mostly transparent sprites (hills, clouds):
    ///   the GPU then skips the empty pixels, which matters on a low-end GPU at 1920x1200.
    /// </param>
    public Sprite ToSprite(string name, float pixelsPerUnit, Vector2? pivot = null, FilterMode filter = FilterMode.Point, Vector4 border = default, bool tight = false)
    {
      var tex = ToTexture(name, filter, tight);
      var sprite = Sprite.Create(tex, new UnityEngine.Rect(0, 0, width, height), pivot ?? new Vector2(0.5f, 0.5f), pixelsPerUnit, 0,
        tight ? SpriteMeshType.Tight : SpriteMeshType.FullRect, border);
      sprite.name = name;
      if (tight) tex.Apply(false, true); // mesh is built; the CPU copy is no longer needed
      return sprite;
    }

    private static bool Inside(Vector2 p, Vector2[] poly)
    {
      var inside = false;
      for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
      {
        if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
            p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
          inside = !inside;
      }
      return inside;
    }
  }

  /// <summary>All of HandHunt's art, generated once at startup. Original designs, no image files.</summary>
  public static class Art
  {
    public struct BirdPalette
    {
      public Color32 outline, body, belly, wing, beak;
    }

    public static readonly BirdPalette[] BirdPalettes =
    {
      new BirdPalette { outline = C(28, 36, 52), body = C(64, 178, 170), belly = C(236, 226, 190), wing = C(38, 118, 128), beak = C(247, 166, 48) },
      new BirdPalette { outline = C(46, 28, 40), body = C(232, 106, 88), belly = C(250, 222, 184), wing = C(170, 62, 74), beak = C(250, 204, 62) },
      new BirdPalette { outline = C(30, 26, 54), body = C(142, 112, 212), belly = C(232, 222, 246), wing = C(90, 70, 160), beak = C(250, 182, 60) },
    };

    /// <summary>Shared material for every SpriteRenderer (set by <see cref="App"/>). Null = pipeline default.</summary>
    public static Material SpriteMaterial;

    public static SpriteRenderer AddRenderer(GameObject go, int sortingOrder)
    {
      var r = go.AddComponent<SpriteRenderer>();
      if (SpriteMaterial != null) r.sharedMaterial = SpriteMaterial;
      r.sortingOrder = sortingOrder;
      return r;
    }

    private static Sprite _crosshair, _burst, _cloud, _roundedRect, _circle, _ring;
    private static readonly Dictionary<int, Sprite[]> BirdCache = new Dictionary<int, Sprite[]>();

    public static Color32 C(byte r, byte g, byte b, byte a = 255) => new Color32(r, g, b, a);

    /// <summary>Frames: 0 wings up, 1 wings level, 2 wings down, 3 hit.</summary>
    public static Sprite[] Bird(int paletteIndex)
    {
      paletteIndex = Mathf.Abs(paletteIndex) % BirdPalettes.Length;
      if (BirdCache.TryGetValue(paletteIndex, out var cached)) return cached;
      var p = BirdPalettes[paletteIndex];
      var frames = new[]
      {
        DrawBird(p, 0, false, $"bird{paletteIndex}_up"),
        DrawBird(p, 1, false, $"bird{paletteIndex}_mid"),
        DrawBird(p, 2, false, $"bird{paletteIndex}_down"),
        DrawBird(p, 0, true, $"bird{paletteIndex}_hit"),
      };
      BirdCache[paletteIndex] = frames;
      return frames;
    }

    private static Sprite DrawBird(BirdPalette p, int wing, bool hit, string name)
    {
      var c = new PixelCanvas(20, 17) { offset = new Vector2(1, 1) };
      c.Polygon(p.wing, V(3.5f, 7.5f), V(0.4f, 10.2f), V(0.6f, 5.8f));         // tail
      c.Ellipse(8f, 6.5f, 5.2f, 3.6f, p.body);                                 // body
      c.Ellipse(8.5f, 5.2f, 3.8f, 2.2f, p.belly, true);                        // belly
      c.Ellipse(12.6f, 8.6f, 2.7f, 2.7f, p.body);                              // head
      c.Polygon(p.beak, V(14.4f, 9.7f), V(17.3f, 8.6f), V(14.4f, 7.5f));       // beak
      switch (wing)
      {
        case 0: c.Polygon(p.wing, V(5.5f, 8.5f), V(9.5f, 8.5f), V(7f, 13.9f), V(4.5f, 13.3f)); break;
        case 1: c.Ellipse(7f, 7.6f, 3.4f, 1.5f, p.wing); break;
        default: c.Polygon(p.wing, V(5.5f, 7.5f), V(9.8f, 7.5f), V(8f, 2.1f), V(5.7f, 2.5f)); break;
      }
      if (hit)
      {
        // Dazed X eyes.
        foreach (var e in new[] { V(12, 8), V(14, 10), V(12, 10), V(14, 8), V(13, 9) })
          c.Set((int)e.x + 1, (int)e.y + 1, p.outline);
      }
      else
      {
        c.Set(14, 10, p.outline);
      }
      c.Outline(p.outline);
      return c.ToSprite(name, 16f);
    }

    public static Sprite Crosshair
    {
      get
      {
        if (_crosshair != null) return _crosshair;
        var c = new PixelCanvas(48, 48);
        var dark = C(20, 24, 36, 220);
        var white = C(255, 255, 255);
        c.Ring(24, 24, 15.5f, 21.5f, dark);
        c.Ring(24, 24, 16.5f, 20.5f, white);
        // Ticks with a gap in the middle so the target stays visible.
        c.Rect(22, 2, 25, 13, dark); c.Rect(23, 3, 24, 12, white);
        c.Rect(22, 34, 25, 45, dark); c.Rect(23, 35, 24, 44, white);
        c.Rect(2, 22, 13, 25, dark); c.Rect(3, 23, 12, 24, white);
        c.Rect(34, 22, 45, 25, dark); c.Rect(35, 23, 44, 24, white);
        c.Rect(22, 22, 25, 25, dark); c.Rect(23, 23, 24, 24, white);
        return _crosshair = c.ToSprite("crosshair", 48f);
      }
    }

    public static Sprite Burst
    {
      get
      {
        if (_burst != null) return _burst;
        var c = new PixelCanvas(40, 40);
        var star = new Vector2[16];
        for (var i = 0; i < star.Length; i++)
        {
          var a = i * Mathf.PI * 2f / star.Length;
          var r = i % 2 == 0 ? 19f : 9f;
          star[i] = new Vector2(20f + Mathf.Cos(a) * r, 20f + Mathf.Sin(a) * r);
        }
        c.Polygon(C(255, 196, 40), star);
        c.Ellipse(20, 20, 7, 7, C(255, 250, 220));
        c.Outline(C(214, 92, 30));
        return _burst = c.ToSprite("burst", 32f);
      }
    }

    public static Sprite Cloud
    {
      get
      {
        if (_cloud != null) return _cloud;
        var c = new PixelCanvas(44, 18);
        var white = C(255, 255, 255, 235);
        c.Ellipse(12, 7, 9, 5.5f, white);
        c.Ellipse(22, 10, 9, 7, white);
        c.Ellipse(32, 7, 9, 5.5f, white);
        c.Rect(4, 2, 39, 5, white);
        c.Rect(4, 2, 39, 2, C(220, 232, 245, 235));
        return _cloud = c.ToSprite("cloud", 8f, tight: true);
      }
    }

    /// <summary>A rolling silhouette (hills or meadow). <paramref name="seed"/> varies the shape.</summary>
    public static Sprite Hills(string name, int width, int height, float baseHeight, float amplitude, float seed, Color32 fill, Color32 rim, bool tufts)
    {
      var c = new PixelCanvas(width, height);
      for (var x = 0; x < width; x++)
      {
        var h = baseHeight
          + amplitude * 0.55f * Mathf.Sin(x * 0.031f + seed)
          + amplitude * 0.3f * Mathf.Sin(x * 0.083f + seed * 2.1f)
          + amplitude * 0.15f * Mathf.Sin(x * 0.19f + seed * 3.7f);
        var top = Mathf.Clamp(Mathf.RoundToInt(h), 1, height - 3);
        for (var y = 0; y <= top; y++) c.Set(x, y, y >= top - 1 ? rim : fill);
        if (tufts && (x * 7 + (int)(seed * 13)) % 11 == 0)
        {
          c.Set(x, top + 1, rim);
          c.Set(x, top + 2, rim);
        }
      }
      return c.ToSprite(name, 16f, new Vector2(0.5f, 0f), tight: true);
    }

    public static Sprite VerticalGradient(string name, Color top, Color bottom)
    {
      const int h = 64;
      var c = new PixelCanvas(1, h);
      for (var y = 0; y < h; y++) c.Set(0, y, Color.Lerp(bottom, top, y / (h - 1f)));
      return c.ToSprite(name, h, null, FilterMode.Bilinear);
    }

    /// <summary>White rounded rectangle for 9-sliced UI panels and buttons.</summary>
    public static Sprite RoundedRect
    {
      get
      {
        if (_roundedRect != null) return _roundedRect;
        const int size = 48, radius = 14;
        var c = new PixelCanvas(size, size);
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
          var dx = Mathf.Max(0f, Mathf.Max(radius - (x + 0.5f), (x + 0.5f) - (size - radius)));
          var dy = Mathf.Max(0f, Mathf.Max(radius - (y + 0.5f), (y + 0.5f) - (size - radius)));
          var alpha = Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
          c.Set(x, y, new Color(1f, 1f, 1f, alpha));
        }
        return _roundedRect = c.ToSprite("rounded", 100f, null, FilterMode.Bilinear, new Vector4(radius + 2, radius + 2, radius + 2, radius + 2));
      }
    }

    public static Sprite Circle => _circle != null ? _circle : _circle = SmoothRing("circle", 0f, 31f);
    public static Sprite RingSprite => _ring != null ? _ring : _ring = SmoothRing("ring", 25f, 31f);

    private static Sprite SmoothRing(string name, float inner, float outer)
    {
      const int size = 64;
      var c = new PixelCanvas(size, size);
      for (var y = 0; y < size; y++)
      for (var x = 0; x < size; x++)
      {
        var d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(32f, 32f));
        var alpha = Mathf.Clamp01(outer - d + 0.5f) * (inner <= 0f ? 1f : Mathf.Clamp01(d - inner + 0.5f));
        c.Set(x, y, new Color(1f, 1f, 1f, alpha));
      }
      return c.ToSprite(name, 100f, null, FilterMode.Bilinear);
    }

    private static Vector2 V(float x, float y) => new Vector2(x, y);
  }
}
