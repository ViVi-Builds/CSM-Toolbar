using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UnifiedModBarMod
{
    // Redraws another button's graphics (background, masks, icon, badges, text) without copying its scripts,
    // so any way a mod builds its icon looks the same on the bar.
    public static class Mirror
    {
        public static void Draw(GameObject source, RectTransform slot, float size)
        {
            var from = (RectTransform)source.transform;
            Vector2 original = from.rect.size;
            if (original.x <= 0 || original.y <= 0) original = new Vector2(100, 100);
            RectTransform root = Bar.NewRect("Mirror", slot);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = original;
            root.localScale = Vector3.one * (size / Mathf.Max(original.x, original.y));
            CopyGraphics(from, root);
            CopyChildren(from, root);
        }

        static void CopyChildren(Transform from, RectTransform to)
        {
            foreach (Transform child in from)
            {
                if (!child.gameObject.activeSelf || !(child is RectTransform source)) continue;
                RectTransform copy = Bar.NewRect(source.name, to);
                copy.anchorMin = source.anchorMin;
                copy.anchorMax = source.anchorMax;
                copy.pivot = source.pivot;
                copy.sizeDelta = source.sizeDelta;
                copy.anchoredPosition = source.anchoredPosition;
                copy.localScale = source.localScale;
                copy.localRotation = source.localRotation;
                CopyGraphics(source, copy);
                CopyChildren(source, copy);
            }
        }

        static void CopyGraphics(Transform source, RectTransform copy)
        {
            if (source.TryGetComponent(out Graphic graphic) && graphic.enabled)
            {
                Graphic made = null;
                if (graphic is Image image)
                {
                    var i = copy.gameObject.AddComponent<Image>();
                    i.sprite = image.sprite;
                    i.type = image.type;
                    i.preserveAspect = image.preserveAspect;
                    i.fillMethod = image.fillMethod;
                    i.fillAmount = image.fillAmount;
                    made = i;
                }
                else if (graphic is RawImage raw)
                {
                    var r = copy.gameObject.AddComponent<RawImage>();
                    r.texture = raw.texture;
                    r.uvRect = raw.uvRect;
                    made = r;
                }
                else if (graphic is TMP_Text text)
                {
                    var t = copy.gameObject.AddComponent<TextMeshProUGUI>();
                    t.font = text.font;
                    t.fontSize = text.fontSize;
                    t.fontStyle = text.fontStyle;
                    t.alignment = text.alignment;
                    t.text = text.text;
                    made = t;
                }
                if (made != null)
                {
                    made.color = graphic.color;
                    made.raycastTarget = false;
                }
            }
            if (source.TryGetComponent(out Mask mask) && mask.enabled && copy.TryGetComponent(out Graphic _))
                copy.gameObject.AddComponent<Mask>().showMaskGraphic = mask.showMaskGraphic;
            if (source.TryGetComponent(out RectMask2D _)) copy.gameObject.AddComponent<RectMask2D>();
        }

        // Changes when the original's look changes, so the bar knows to redraw.
        public static int Fingerprint(GameObject source)
        {
            int hash = 17;
            foreach (Graphic g in source.GetComponentsInChildren<Graphic>(true))
            {
                Texture texture = g.mainTexture;
                Sprite sprite = g is Image image ? image.sprite : null;
                hash = hash * 31 + (sprite != null ? sprite.GetInstanceID() : texture != null ? texture.GetInstanceID() : 0);
                hash = hash * 31 + g.color.GetHashCode();
                hash = hash * 31 + (g.enabled && g.gameObject.activeSelf ? 1 : 0);
            }
            return hash;
        }
    }
}
