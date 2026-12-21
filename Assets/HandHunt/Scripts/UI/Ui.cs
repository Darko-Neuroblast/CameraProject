using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HandHunt
{
  /// <summary>Small helpers for building uGUI from code (no prefabs, no TextMeshPro).</summary>
  public static class Ui
  {
    public static readonly Color Ink = new Color(0.1f, 0.12f, 0.18f);
    public static readonly Color PanelColor = new Color(0.1f, 0.12f, 0.18f, 0.82f);
    public static readonly Color Accent = new Color(0.98f, 0.73f, 0.25f);
    public static readonly Color Good = new Color(0.35f, 0.85f, 0.45f);
    public static readonly Color Bad = new Color(0.95f, 0.36f, 0.33f);
    public static readonly Color Muted = new Color(1f, 1f, 1f, 0.6f);

    private static Font _font;
    public static Font Font => _font != null ? _font : _font = Resources.GetBuiltinResource<Font>("Arial.ttf");

    public static void EnsureEventSystem()
    {
      if (UnityEngine.Object.FindObjectOfType<EventSystem>() != null) return;
      new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    public static Canvas CreateCanvas(string name, int sortingOrder, Transform parent = null)
    {
      var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
      if (parent != null) go.transform.SetParent(parent, false);
      var canvas = go.GetComponent<Canvas>();
      canvas.renderMode = RenderMode.ScreenSpaceOverlay;
      canvas.sortingOrder = sortingOrder;
      var scaler = go.GetComponent<CanvasScaler>();
      scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
      scaler.referenceResolution = new Vector2(1920, 1080);
      scaler.matchWidthOrHeight = 0.5f;
      return canvas;
    }

    /// <summary>Creates a child rect anchored at <paramref name="anchor"/> (0..1), positioned in reference pixels.</summary>
    public static RectTransform CreateRect(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Vector2? pivot = null)
    {
      var go = new GameObject(name, typeof(RectTransform));
      var rt = (RectTransform)go.transform;
      rt.SetParent(parent, false);
      rt.anchorMin = rt.anchorMax = anchor;
      rt.pivot = pivot ?? anchor;
      rt.anchoredPosition = position;
      rt.sizeDelta = size;
      return rt;
    }

    public static RectTransform CreateStretched(string name, Transform parent)
    {
      var go = new GameObject(name, typeof(RectTransform));
      var rt = (RectTransform)go.transform;
      rt.SetParent(parent, false);
      rt.anchorMin = Vector2.zero;
      rt.anchorMax = Vector2.one;
      rt.offsetMin = rt.offsetMax = Vector2.zero;
      return rt;
    }

    public static Image AddImage(RectTransform rt, Color color, Sprite sprite = null, bool raycast = false)
    {
      var image = rt.gameObject.AddComponent<Image>();
      image.sprite = sprite;
      image.color = color;
      image.raycastTarget = raycast;
      if (sprite != null && sprite.border != Vector4.zero) image.type = Image.Type.Sliced;
      return image;
    }

    public static Text AddText(RectTransform rt, string text, int size, TextAnchor align, Color color, FontStyle style = FontStyle.Normal)
    {
      var label = rt.gameObject.AddComponent<Text>();
      label.font = Font;
      label.text = text;
      label.fontSize = size;
      label.fontStyle = style;
      label.alignment = align;
      label.color = color;
      label.raycastTarget = false;
      label.horizontalOverflow = HorizontalWrapMode.Wrap;
      label.verticalOverflow = VerticalWrapMode.Overflow;
      return label;
    }

    public static Text CreateLabel(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, string text, int fontSize, TextAnchor align, Color color, FontStyle style = FontStyle.Normal)
      => AddText(CreateRect(name, parent, anchor, position, size), text, fontSize, align, color, style);

    public static Button CreateButton(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, string label, Action onClick, int fontSize = 34, Color? background = null)
    {
      var rt = CreateRect(name, parent, anchor, position, size);
      var image = AddImage(rt, background ?? new Color(1f, 1f, 1f, 0.95f), Art.RoundedRect, true);
      var button = rt.gameObject.AddComponent<Button>();
      button.targetGraphic = image;
      var colors = button.colors;
      colors.highlightedColor = new Color(0.92f, 0.92f, 0.92f);
      colors.pressedColor = new Color(0.78f, 0.78f, 0.78f);
      colors.selectedColor = Color.white;
      button.colors = colors;
      button.onClick.AddListener(() => onClick());
      var text = AddText(CreateStretched("Label", rt), label, fontSize, TextAnchor.MiddleCenter, Ink, FontStyle.Bold);
      text.horizontalOverflow = HorizontalWrapMode.Overflow;
      return button;
    }

    public static void SetLabel(Button button, string label) => button.GetComponentInChildren<Text>().text = label;
  }
}
