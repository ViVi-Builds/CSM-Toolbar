using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UnifiedModBarMod
{
    public class Bar : MonoBehaviour
    {
        const float Pad = 10, Grip = 48, ScanDuration = 60f;
        Canvas canvas;
        RectTransform panel;
        Image backImage, viewHitImage;
        readonly ModScanner scanner = new ModScanner();
        int signature;
        float scanUntil, saveAt;
        bool rebuildQueued;
        Coroutine saving;
        readonly List<(Entry entry, GameObject frame)> lights = new List<(Entry, GameObject)>();

        void Awake()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 5;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(3840, 2160);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();
        }

        void Start() => StartScanning();

        // Nothing here runs every frame: each job is a short coroutine that ends when done.
        void StartScanning()
        {
            scanUntil = Time.unscaledTime + ScanDuration;
            StartCoroutine(ScanLoop());
        }

        IEnumerator ScanLoop()
        {
            float until = scanUntil;
            for (int scans = 0; until == scanUntil && Time.unscaledTime < until; scans++)
            {
                Discover();
                yield return new WaitForSecondsRealtime(scans < 5 ? 2 : 8);
            }
        }

        IEnumerator RebuildSoon(float delay)
        {
            if (delay > 0) yield return new WaitForSecondsRealtime(delay);
            else yield return null;
            if (rebuildQueued) Rebuild();
        }

        void QueueRebuild(float delay)
        {
            if (rebuildQueued) return;
            rebuildQueued = true;
            StartCoroutine(RebuildSoon(delay));
        }

        void QueueSave()
        {
            saveAt = Time.unscaledTime + 1f; // one write after changes settle
            if (saving == null) saving = StartCoroutine(SaveSoon());
        }

        IEnumerator SaveSoon()
        {
            while (Time.unscaledTime < saveAt) yield return new WaitForSecondsRealtime(saveAt - Time.unscaledTime);
            saving = null;
            saveAt = 0;
            UnifiedModBar.Instance.Save();
        }

        public void RequestRebuild() => QueueRebuild(0);

        public void MarkDirty()
        {
            QueueRebuild(0);
            QueueSave();
        }

        // Throttled so dragging a slider stays smooth
        public void MarkLayoutDirty()
        {
            QueueRebuild(0.05f);
            QueueSave();
        }

        public void MarkHideDirty()
        {
            ApplyHideOriginals();
            QueueSave();
        }

        public void UpdateOpacity()
        {
            QueueSave();
            if (panel == null || backImage == null || viewHitImage == null)
            {
                QueueRebuild(0);
                return;
            }
            float alpha = UnifiedModBar.Instance.settings.opacity / 100f;
            bool solid = alpha > 0f;
            backImage.color = new Color(0.08f, 0.09f, 0.11f, alpha);
            backImage.raycastTarget = solid;
            viewHitImage.raycastTarget = solid;
        }

        void OnDestroy()
        {
            if (saveAt > 0) UnifiedModBar.Instance.Save();
        }

        public void Discover()
        {
            var m = UnifiedModBar.Instance;
            try
            {
                scanner.Scan(transform);
                m.FindPicked();
                m.Hook(UnifiedModBar.ModAssemblies());
                m.Reread();
                int now = 17;
                foreach (Entry e in m.Ordered())
                {
                    now = now * 31 + e.key.GetHashCode();
                    now = now * 31 + (e.label?.GetHashCode() ?? 0);
                    if (e.discovered) now = now * 31 + Mirror.Fingerprint(e.target);
                    now = now * 31 + (m.Visible(e) ? 1 : 0);
                }
                if (now != signature || panel == null) { signature = now; Rebuild(); }
            }
            catch (Exception e) { m.LogError(e.ToString()); }
        }

        public void UpdateLights()
        {
            foreach (var light in lights)
            {
                bool on = false;
                try { on = light.entry.active != null && light.entry.active(); }
                catch { } // a mod being unloaded must not stop the bar
                if (light.frame != null) light.frame.SetActive(on);
            }
        }

        public void ApplyHideOriginals()
        {
            var m = UnifiedModBar.Instance;
            foreach (Entry e in m.entries)
            {
                if (e.target == null) continue;
                bool hide = m.settings.hideOriginal.Contains(e.key) && m.Selected(e);
                if (e.hide != null) { e.hide(hide); continue; }
                var group = e.target.GetComponent<CanvasGroup>();
                if (group == null) { if (!hide) continue; group = e.target.AddComponent<CanvasGroup>(); }
                group.alpha = hide ? 0 : 1;
                group.blocksRaycasts = !hide;
            }
        }

        public void Rebuild()
        {
            rebuildQueued = false;

            var m = UnifiedModBar.Instance;
            Settings s = m.settings;
            if (panel != null) { panel.gameObject.SetActive(false); Destroy(panel.gameObject); }

            lights.Clear();
            panel = NewRect("Panel", transform);
            bool solid = s.opacity > 0f;
            backImage = panel.gameObject.AddComponent<Image>();
            backImage.color = new Color(0.08f, 0.09f, 0.11f, s.opacity / 100f);
            backImage.raycastTarget = solid;

            var list = m.Ordered().Where(m.Visible).ToList();
            int count = list.Count;
            float cell = s.iconSize, step = cell + s.spacing;
            float gripSpace = Grip + (count > 0 ? s.spacing : 0);
            float width = s.width, height = s.height;
            if (s.autoSize)
            {
                if (count == 0)
                {
                    float length = 2 * Pad + Grip;
                    float thickness = cell + 2 * Pad;
                    width = s.vertical ? thickness : length;
                    height = s.vertical ? length : thickness;
                }
                else
                {
                    // Fit the icons exactly; wrap to another line only when the screen is too short
                    float scale = canvas.scaleFactor > 0 ? canvas.scaleFactor : 1f;
                    float screen = (s.vertical ? Screen.height : Screen.width) / scale;
                    int fit = Mathf.Max(1, Mathf.FloorToInt((screen - 2 * Pad - gripSpace + s.spacing) / step));
                    int along = Mathf.Min(count, fit), across = Mathf.CeilToInt(count / (float)along);
                    float length = along * step - s.spacing + 2 * Pad + gripSpace;
                    float thickness = across * step - s.spacing + 2 * Pad;
                    width = s.vertical ? thickness : length;
                    height = s.vertical ? length : thickness;
                }
            }

            float f = canvas.scaleFactor > 0 ? canvas.scaleFactor : 1f;
            Place(panel, s.x, s.y, width, height);
            KeepOnScreen();

            // Yellow grip is always visible (even when locked), split into drag dots + options cog
            float gripW = s.vertical ? Mathf.Max(Grip, width - 2 * Pad) : Grip;
            float gripH = s.vertical ? Grip : Mathf.Max(Grip, height - 2 * Pad);
            RectTransform grip = NewRect("Grip", panel);
            var gripImage = grip.gameObject.AddComponent<Image>();
            gripImage.color = Theme.Accent;
            gripImage.raycastTarget = false;
            Place(grip, Pad, Pad, gripW, gripH);

            float halfW = s.vertical ? gripW * 0.5f : gripW;
            float halfH = s.vertical ? gripH : gripH * 0.5f;
            float icon = Mathf.Max(12, Mathf.Min(halfW, halfH) * 0.75f);

            // Horizontal: Top = 6 black dots (drag). Vertical: Left = 6 black dots (drag).
            RectTransform dragHalf = NewRect("DragHalf", grip);
            Place(dragHalf, 0, 0, halfW, halfH);
            dragHalf.gameObject.AddComponent<Image>().color = Color.clear;
            dragHalf.gameObject.AddComponent<BarDrag>().bar = this;
            RectTransform dots = NewRect("Dots", dragHalf);
            var dotsImg = dots.gameObject.AddComponent<Image>();
            dotsImg.sprite = Dots6();
            dotsImg.raycastTarget = false;
            Place(dots, (halfW - icon) * 0.5f, (halfH - icon) * 0.5f, icon, icon);

            // Horizontal: Bottom = black cog (options). Vertical: Right = black cog (options).
            RectTransform cogHalf = NewRect("CogHalf", grip);
            Place(cogHalf, s.vertical ? halfW : 0, s.vertical ? 0 : halfH, halfW, halfH);
            var cogHit = cogHalf.gameObject.AddComponent<Image>();
            cogHit.color = Color.clear;
            var cogBtn = cogHalf.gameObject.AddComponent<Button>();
            cogBtn.targetGraphic = cogHit;
            cogBtn.onClick.AddListener(m.OpenOptions);
            SGModUIResources.SetTooltip(cogBtn, "Toolbar options");
            RectTransform cog = NewRect("Cog", cogHalf);
            var cogImg = cog.gameObject.AddComponent<Image>();
            cogImg.sprite = Cog();
            cogImg.raycastTarget = false;
            Place(cog, (halfW - icon) * 0.5f, (halfH - icon) * 0.5f, icon, icon);

            float start = Pad + Grip + s.spacing;
            float viewW = s.vertical ? width - 2 * Pad : width - start - Pad;
            float viewH = s.vertical ? height - start - Pad : height - 2 * Pad;

            RectTransform view = NewRect("View", panel);
            Place(view, s.vertical ? Pad : start, s.vertical ? start : Pad, Mathf.Max(viewW, cell), Mathf.Max(viewH, cell));
            view.gameObject.AddComponent<RectMask2D>();
            viewHitImage = view.gameObject.AddComponent<Image>();
            viewHitImage.color = Color.clear;
            viewHitImage.raycastTarget = solid; // at 0% opacity, gaps must not block the city

            RectTransform content = NewRect("Content", view);
            int perLine = Mathf.Max(1, Mathf.FloorToInt(((s.vertical ? viewW : viewH) + s.spacing + 0.5f) / step));
            int lines = count > 0 ? Mathf.CeilToInt(count / (float)perLine) : 0;
            for (int i = 0; i < count; i++)
            {
                int along = i % perLine, across = i / perLine;
                float x = (s.vertical ? along : across) * step, y = (s.vertical ? across : along) * step;
                Entry e = list[i];
                RectTransform made = MakeButton(content, e.sprite, e.label, x, y, cell, () => m.Press(e));
                if (e.discovered)
                {
                    made.GetComponent<Image>().color = Color.clear; // still takes the click
                    Mirror.Draw(e.target, made, cell);
                }
                lights.Add((e, Frame(made, cell)));
            }
            float across2 = lines > 0 ? lines * step - s.spacing : 0;
            Place(content, 0, 0, s.vertical ? viewW : Mathf.Max(across2, viewW), s.vertical ? Mathf.Max(across2, viewH) : viewH);
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = view;
            scroll.horizontal = !s.vertical;
            scroll.vertical = s.vertical;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40;

            UpdateLights();
            ApplyHideOriginals();
        }

        static Sprite dots6Sprite, cogSprite;

        // 6 black dots (2 x 3) indicating drag handle
        static Sprite Dots6()
        {
            if (dots6Sprite != null) return dots6Sprite;
            var texture = new Texture2D(96, 96, TextureFormat.RGBA32, true);
            var ink = new Color(0.06f, 0.06f, 0.08f, 1f);
            float[] xs = { 32f, 63f };
            float[] ys = { 21f, 47.5f, 74f };
            for (int x = 0; x < 96; x++)
                for (int y = 0; y < 96; y++)
                {
                    float minD = 999f;
                    for (int ix = 0; ix < 2; ix++)
                        for (int iy = 0; iy < 3; iy++)
                        {
                            float d = Vector2.Distance(new Vector2(x, y), new Vector2(xs[ix], ys[iy]));
                            if (d < minD) minD = d;
                        }
                    Color c = ink;
                    c.a = Mathf.Clamp01(9.5f - minD);
                    texture.SetPixel(x, y, c);
                }
            texture.Apply();
            return dots6Sprite = Sprite.Create(texture, new Rect(0, 0, 96, 96), new Vector2(0.5f, 0.5f));
        }

        // Black 8-tooth cog for options button
        static Sprite Cog()
        {
            if (cogSprite != null) return cogSprite;
            var texture = new Texture2D(96, 96, TextureFormat.RGBA32, true);
            var ink = new Color(0.06f, 0.06f, 0.08f, 1f);
            for (int x = 0; x < 96; x++)
                for (int y = 0; y < 96; y++)
                {
                    float dx = x - 47.5f, dy = y - 47.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float tooth = Mathf.Clamp01(Mathf.Cos(Mathf.Atan2(dy, dx) * 8f) * 2.2f + 0.3f);
                    float outer = Mathf.Lerp(30f, 40f, tooth);
                    Color c = ink;
                    c.a = Mathf.Clamp01(outer - r + 0.5f) * Mathf.Clamp01(r - 13f + 0.5f);
                    texture.SetPixel(x, y, c);
                }
            texture.Apply();
            return cogSprite = Sprite.Create(texture, new Rect(0, 0, 96, 96), new Vector2(0.5f, 0.5f));
        }

        // Soft gold wash and border, shown while the mod is active
        static GameObject Frame(RectTransform button, float size)
        {
            RectTransform frame = NewRect("Active", button);
            Place(frame, 0, 0, size, size);
            var wash = frame.gameObject.AddComponent<Image>();
            wash.color = Theme.Fade(0.12f);
            wash.raycastTarget = false;
            float line = Mathf.Max(3, size * 0.045f);
            foreach (Rect r in new[] { new Rect(0, 0, size, line), new Rect(0, size - line, size, line), new Rect(0, 0, line, size), new Rect(size - line, 0, line, size) })
            {
                RectTransform edge = NewRect("Edge", frame);
                var image = edge.gameObject.AddComponent<Image>();
                image.color = Theme.Fade(0.7f);
                image.raycastTarget = false;
                Place(edge, r.x, r.y, r.width, r.height);
            }
            frame.gameObject.SetActive(false);
            return frame.gameObject;
        }

        static RectTransform MakeButton(Transform parent, Sprite sprite, string tooltip, float x, float y, float size, UnityAction click)
        {
            RectTransform rect = NewRect(tooltip, parent);
            Place(rect, x, y, size, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(click);
            SGModUIResources.SetTooltip(button, tooltip);
            return rect;
        }

        public static RectTransform NewRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        // Top-left anchored, y going down
        public static void Place(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
        }

        // Fits the bar to the current screen without touching the saved position,
        // so a temporarily smaller screen (loading, window resize) can't overwrite it.
        void KeepOnScreen()
        {
            if (panel == null) return;
            Settings s = UnifiedModBar.Instance.settings;
            float f = canvas.scaleFactor > 0 ? canvas.scaleFactor : 1f;
            float x = Mathf.Clamp(s.x, 0, Mathf.Max(0, Screen.width / f - panel.sizeDelta.x));
            float y = Mathf.Clamp(s.y, 0, Mathf.Max(0, Screen.height / f - panel.sizeDelta.y));
            panel.anchoredPosition = new Vector2(x, -y);
        }

        // Unity calls this when the resolution or UI scale changes
        void OnRectTransformDimensionsChange() => KeepOnScreen();

        public void Move(Vector2 delta)
        {
            Settings s = UnifiedModBar.Instance.settings;
            float f = canvas.scaleFactor > 0 ? canvas.scaleFactor : 1f;
            Vector2 from = panel.anchoredPosition; // start from where the bar is shown
            s.x = Mathf.Clamp(from.x + delta.x / f, 0, Mathf.Max(0, Screen.width / f - panel.sizeDelta.x));
            s.y = Mathf.Clamp(-from.y - delta.y / f, 0, Mathf.Max(0, Screen.height / f - panel.sizeDelta.y));
            panel.anchoredPosition = new Vector2(s.x, -s.y);
            QueueSave(); // saved even if a rebuild interrupts the drag
        }
    }

    public class BarDrag : MonoBehaviour, IDragHandler, IEndDragHandler
    {
        public Bar bar;
        public void OnDrag(PointerEventData e) { if (!UnifiedModBar.Instance.settings.locked) bar.Move(e.delta); }
        public void OnEndDrag(PointerEventData e) { if (!UnifiedModBar.Instance.settings.locked) UnifiedModBar.Instance.Save(); }
    }
}