using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UnifiedModBarMod
{
    public class OptionsUI
    {
        const float RowHeight = 72;
        RectTransform window, content, body, toolbarColumn;
        ScrollRect toolbarScroll;

        public void Open()
        {
            if (window != null && window.gameObject.activeInHierarchy) return;
            if (window != null) UnityEngine.Object.Destroy(window.gameObject);
            window = SGModUIResources._.CreateWindow("Unified Mod Bar", 2640, 1300, out content);
            Build();
        }

        void Build()
        {
            if (body != null) { body.gameObject.SetActive(false); UnityEngine.Object.Destroy(body.gameObject); }
            body = Bar.NewRect("Body", content);
            Bar.Place(body, 0, 0, 2540, 1150);
            var kit = SGModUIResources._;
            var m = UnifiedModBar.Instance;
            Settings s = m.settings;

            kit.CreateLabel(body, "Bar orientation", 0, 0, 420, 64);
            kit.CreateDropdown(body, new[] { "Horizontal", "Vertical" }, s.vertical ? 1 : 0, 0, 64, 420, i =>
            {
                if (s.vertical == (i == 1)) return;
                s.vertical = i == 1;
                (s.width, s.height) = (s.height, s.width); // turn the bar's shape with it
                m.Changed();
                Build();
            });
            Slider("Bar width", 60, 2400, s.width, 140, v => s.width = v, m.ChangedLayout);
            Slider("Bar height", 60, 1800, s.height, 270, v => s.height = v, m.ChangedLayout);
            Slider("Icon size", 40, 200, s.iconSize, 400, v => s.iconSize = v, m.ChangedLayout);
            Slider("Icon spacing", 0, 60, s.spacing, 530, v => s.spacing = v, m.ChangedLayout);
            Slider("BG opacity %", 0, 100, s.opacity, 660, v => s.opacity = v, m.ChangedOpacity);
            kit.CreateToggle(body, "Dynamic bar size", s.autoSize, 0, 790, 420, on => { s.autoSize = on; m.Changed(); });
            kit.CreateToggle(body, "Lock bar position", s.locked, 0, 860, 420, on => { s.locked = on; m.Changed(); });
            kit.CreateButton(body, "Grab icon from screen", 0, 945, 420, 64, () =>
            {
                UnityEngine.Object.Destroy(window.gameObject); // so the icon can be clicked
                window = null;
                m.StartGrab();
            });

            List<Entry> all = m.Ordered();

            var heading = kit.CreateLabel(body, "Icons", 460, 0, 670, 64).GetComponentInChildren<TMP_Text>(true);
            if (heading != null) rowFont = heading.enableAutoSizing ? heading.fontSizeMax : heading.fontSize;
            kit.CreateScrollList(body, 460, 70, 670, 1050, out RectTransform icons);
            foreach (Entry entry in all.OrderBy(x => x.label, StringComparer.CurrentCultureIgnoreCase))
            {
                Entry e = entry;
                RectTransform row = SGModUIResources.AddRow(icons, RowHeight);

                RectTransform iconBox = Bar.NewRect("IconBox", row);
                Bar.Place(iconBox, 8, 4, 64, 64);
                Picture(iconBox, e);
                SetTip(iconBox.gameObject, e.label);

                kit.CreateToggle(row, e.label, s.shownIcons.Contains(e.key), 84, 4, 550, on => Show(s.shownIcons, e.key, on));
                TMP_Text label = FitOneLine(row);
                if (label != null) SetTip(label.gameObject, e.label);
            }

            kit.CreateLabel(body, "Mods", 1160, 0, 670, 64);
            kit.CreateScrollList(body, 1160, 70, 670, 1050, out RectTransform mods);
            foreach (string mod in UnifiedModBar.ModAssemblies().Select(a => a.GetName().Name).Union(all.Select(e => e.mod).Where(n => n != UnifiedModBar.Picked)).OrderBy(n => n))
            {
                string name = mod;
                int count = all.Count(e => e.mod == name);
                RectTransform row = SGModUIResources.AddRow(mods, RowHeight);
                if (count == 0) kit.CreateLabel(row, name + " (no button)", 8, 4, 620, 64);
                else kit.CreateToggle(row, name + " (" + count + ")", s.shownMods.Contains(name), 8, 4, 620, on => Show(s.shownMods, name, on));
                FitOneLine(row);
            }

            toolbarColumn = null; // destroyed with the old body
            toolbarScroll = null;
            FillToolbar();
        }

        // Third column: exactly what the bar shows, in the bar's order. Drag = to move.
        void FillToolbar()
        {
            float prevScroll = toolbarScroll != null ? toolbarScroll.verticalNormalizedPosition : 1f;
            if (toolbarColumn != null) { toolbarColumn.gameObject.SetActive(false); UnityEngine.Object.Destroy(toolbarColumn.gameObject); }
            toolbarColumn = Bar.NewRect("Toolbar column", body);
            Bar.Place(toolbarColumn, 1860, 0, 670, 1150);
            var kit = SGModUIResources._;
            var m = UnifiedModBar.Instance;
            Settings s = m.settings;
            List<Entry> list = m.Ordered().Where(m.Selected).ToList();
            kit.CreateLabel(toolbarColumn, "Toolbar (drag = to reorder)", 0, 0, 670, 64);
            kit.CreateScrollList(toolbarColumn, 0, 70, 670, 1050, out RectTransform rows);
            toolbarScroll = toolbarColumn.GetComponentInChildren<ScrollRect>(true);

            for (int i = 0; i < list.Count; i++)
            {
                Entry e = list[i];
                int from = i;
                RectTransform row = SGModUIResources.AddRow(rows, RowHeight);
                RectTransform handle = Bar.NewRect("Handle", row);
                Bar.Place(handle, 0, 4, 64, 64);
                handle.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.12f);
                kit.CreateLabel(handle, "=", 20, 0, 40, 64);
                var drag = handle.gameObject.AddComponent<RowDrag>();
                drag.row = row;
                drag.dropped = moved => Reorder(list, e, from + moved);

                // Tooltip covers icon + title only (excludes drag handle and Hide checkbox)
                RectTransform tipBox = Bar.NewRect("ItemInfo", row);
                Bar.Place(tipBox, 76, 4, 434, 64);
                Picture(tipBox, e);
                kit.CreateLabel(tipBox, e.label, 76, 0, 358, 64);
                FitOneLine(tipBox);
                SetTip(tipBox.gameObject, e.label);

                Box(row, 520, s.hideOriginal.Contains(e.key), "Hide the original button on screen", on => ShowHide(e.key, on));
                Box(row, 584, s.hideOnBar.Contains(e.key), "Hide from the toolbar", on => Show(s.hideOnBar, e.key, on));
            }

            if (toolbarScroll != null) toolbarScroll.verticalNormalizedPosition = Mathf.Clamp01(prevScroll);
        }

        static void Picture(RectTransform parent, Entry e)
        {
            RectTransform picture = Bar.NewRect("Icon", parent);
            Bar.Place(picture, 0, 0, 64, 64);
            if (e.discovered) { Mirror.Draw(e.target, picture, 64); return; }
            var image = picture.gameObject.AddComponent<Image>();
            image.sprite = e.sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        // Checkbox without a caption, explained by its tooltip
        static void Box(RectTransform row, float x, bool value, string tip, Action<bool> changed)
        {
            RectTransform box = Bar.NewRect("Box", row);
            Bar.Place(box, x, 4, 60, 64);
            SGModUIResources._.CreateToggle(box, "", value, 0, 0, 60, on => changed(on));
            var toggle = box.GetComponentInChildren<Toggle>(true);
            SetTip(toggle != null ? toggle.gameObject : box.gameObject, tip);
        }

        float rowFont = 40;

        // Gives a row's captions one fixed size on one line; long names are cut off and the tooltip shows them.
        // The game puts a checkbox's caption beside the box, not inside it, so the whole row is searched.
        TMP_Text FitOneLine(RectTransform row)
        {
            TMP_Text caption = null;
            foreach (TMP_Text text in row.GetComponentsInChildren<TMP_Text>(true))
            {
                if (InMirror(text.transform, row)) continue; // part of a copied icon
                text.enableAutoSizing = false;
                text.fontSize = rowFont;
                text.enableWordWrapping = false;
                text.overflowMode = TextOverflowModes.Ellipsis;
                if (caption == null) caption = text;
            }
            return caption;
        }

        static bool InMirror(Transform t, Transform row)
        {
            for (; t != null && t != row; t = t.parent)
                if (t.name == "Mirror") return true;
            return false;
        }

        static MethodInfo setTipMethod;
        static Type setTipParam;
        static bool setTipLookedUp;

        static void SetTip(GameObject target, string tip)
        {
            if (target == null || string.IsNullOrEmpty(tip)) return;
            if (!setTipLookedUp)
            {
                setTipLookedUp = true;
                foreach (MethodInfo mi in typeof(SGModUIResources).GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    if (mi.Name != "SetTooltip") continue;
                    ParameterInfo[] p = mi.GetParameters();
                    if (p.Length == 2 && p[1].ParameterType == typeof(string))
                    {
                        setTipMethod = mi;
                        setTipParam = p[0].ParameterType;
                        break;
                    }
                }
            }
            if (setTipMethod == null) return;

            var graphic = target.GetComponent<Graphic>();
            if (graphic == null)
            {
                var hit = target.AddComponent<Image>();
                hit.color = Color.clear;
                hit.raycastTarget = true;
            }
            else graphic.raycastTarget = true;

            object arg = null;
            if (setTipParam == typeof(GameObject)) arg = target;
            else if (typeof(Component).IsAssignableFrom(setTipParam))
            {
                Component c = target.GetComponent(setTipParam) ?? target.GetComponentInChildren(setTipParam, true);
                if (c == null && setTipParam == typeof(Selectable))
                {
                    var sel = target.AddComponent<Selectable>();
                    sel.transition = Selectable.Transition.None;
                    sel.navigation = new Navigation { mode = Navigation.Mode.None };
                    c = sel;
                }
                else if (c == null && setTipParam == typeof(Button))
                {
                    var btn = target.AddComponent<Button>();
                    btn.transition = Selectable.Transition.None;
                    btn.navigation = new Navigation { mode = Navigation.Mode.None };
                    var toggle = target.GetComponentInParent<Toggle>();
                    if (toggle != null) btn.onClick.AddListener(() => toggle.isOn = !toggle.isOn);
                    c = btn;
                }
                arg = c;
            }
            if (arg != null) setTipMethod.Invoke(null, new[] { arg, tip });
        }

        // Label, a box to type the value, and the slider under them
        void Slider(string name, float min, float max, float value, float y, Action<float> set, Action notify)
        {
            var kit = SGModUIResources._;
            kit.CreateLabel(body, name, 0, y, 290, 56);
            TMP_InputField field = kit.CreateInput(body, "", 300, y, 120, 52, TMP_InputField.ContentType.IntegerNumber, _ => { })
                .GetComponentInChildren<TMP_InputField>();
            var slider = kit.CreateSlider(body, min, max, value, 0, y + 56, 420, v =>
            {
                set(Mathf.Round(v));
                if (field != null) field.SetTextWithoutNotify(Mathf.RoundToInt(v).ToString());
                notify();
            }).GetComponentInChildren<UnityEngine.UI.Slider>();
            if (field == null) return;
            field.SetTextWithoutNotify(Mathf.RoundToInt(value).ToString());
            field.onEndEdit.AddListener(typed => // Enter or clicking elsewhere
            {
                if (int.TryParse(typed, out int number) && slider != null) slider.value = Mathf.Clamp(number, min, max);
                if (slider != null) field.SetTextWithoutNotify(Mathf.RoundToInt(slider.value).ToString());
            });
        }

        void Show(List<string> shown, string key, bool on)
        {
            shown.Remove(key);
            if (on) shown.Add(key);
            UnifiedModBar.Instance.Changed();
            FillToolbar(); // the other columns keep their scroll position
        }

        void ShowHide(string key, bool on)
        {
            var hideList = UnifiedModBar.Instance.settings.hideOriginal;
            hideList.Remove(key);
            if (on) hideList.Add(key);
            UnifiedModBar.Instance.HideChanged();
        }

        void Reorder(List<Entry> list, Entry entry, int to)
        {
            var keys = list.Select(e => e.key).ToList();
            keys.Remove(entry.key);
            keys.Insert(Mathf.Clamp(to, 0, keys.Count), entry.key);
            var s = UnifiedModBar.Instance.settings;
            keys.AddRange(s.order.Where(k => !keys.Contains(k))); // keep the place of mods that are off for now
            s.order = keys;
            UnifiedModBar.Instance.Changed();
            FillToolbar();
        }

        public class RowDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
        {
            public RectTransform row;
            public Action<int> dropped;
            float offset;
            public void OnBeginDrag(PointerEventData e) => offset = 0;
            public void OnDrag(PointerEventData e)
            {
                float dy = e.delta.y / row.GetComponentInParent<Canvas>().scaleFactor;
                offset += dy;
                row.anchoredPosition += new Vector2(0, dy);
            }
            // Rows moved up (negative) or down (positive)
            public void OnEndDrag(PointerEventData e) => dropped(Mathf.RoundToInt(-offset / RowHeight));
        }
    }
}