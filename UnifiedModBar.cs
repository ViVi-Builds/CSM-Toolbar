using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UnifiedModBarMod
{
    public class UnifiedModBar : SGCodeMod
    {
        public static UnifiedModBar Instance;
        public Settings settings;
        public readonly List<Entry> entries = new List<Entry>();
        Bar bar;
        OptionsUI options;

        public override void OnLoad()
        {
            Instance = this;
            settings = SGModSettings.Load<Settings>(this);
            Log("Loaded bar position: " + settings.x + ", " + settings.y);
            // Installed before any scene, so every mod button made later passes through here.
            Patch("AddToolButton", nameof(ToolButtonPostfix));
            Patch("AddMenuButton", nameof(MenuButtonPostfix));
        }

        void Patch(string method, string postfix)
        {
            MethodInfo target = AccessTools.Method(typeof(SGModAPI), method);
            if (target == null) { LogWarning(method + " not found in this game version"); return; }
            Harmony.Patch(target, postfix: new HarmonyMethod(typeof(UnifiedModBar), postfix));
        }

        // (icon, tooltip, action)
        static void ToolButtonPostfix(Button __result, Sprite __0, string __1, Delegate __2) => Capture(__result, __0, __1, __2);
        // (menu, icon, tooltip, action)
        static void MenuButtonPostfix(Button __result, Sprite __1, string __2, Delegate __3) => Capture(__result, __1, __2, __3);

        static void Capture(Button button, Sprite sprite, string label, Delegate action)
        {
            try
            {
                Assembly assembly = action?.Method.DeclaringType?.Assembly;
                if (button == null || assembly == null || assembly == typeof(UnifiedModBar).Assembly) return;
                Instance.Add(button.gameObject, sprite, label, assembly.GetName().Name);
            }
            catch (Exception e) { Instance.LogError(e.ToString()); }
        }

        public Entry Add(GameObject target, Sprite sprite, string label, string mod, string fixedKey = null)
        {
            Entry old = entries.FirstOrDefault(e => e.target == target);
            if (old != null) return old;
            string key = fixedKey ?? mod + "|" + label;
            int n = 2;
            while (fixedKey == null && entries.Any(e => e.target != null && e.key == key)) key = mod + "|" + label + " " + n++;
            entries.RemoveAll(e => e.key == key);
            var entry = new Entry { key = key, mod = mod, label = label, target = target, button = target.GetComponent<Button>(), sprite = sprite };
            entries.Add(entry);
            if (bar != null) bar.RequestRebuild(); // notify bar without triggering a disk save
            return entry;
        }

        // ---- Mods that need their own hookup ----
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        public void Hook(List<Assembly> mods)
        {
            foreach (Assembly a in mods)
            {
                HookSurfacePainter(a);
                HookRoadCut(a);
            }
        }

        readonly HashSet<MethodBase> watched = new HashSet<MethodBase>();

        // Refresh the highlights when another mod's method runs, instead of asking over and over.
        void Watch(Type type, string method)
        {
            MethodInfo target = type == null ? null : AccessTools.Method(type, method);
            if (target == null) { LogWarning("No highlight updates: " + method + " not found"); return; }
            if (watched.Add(target)) Harmony.Patch(target, postfix: new HarmonyMethod(typeof(UnifiedModBar), nameof(StateChanged)));
        }

        static void StateChanged() { if (Instance.bar != null) Instance.bar.UpdateLights(); }

        // Surface Painter draws its icon with OnGUI, so there is no button to copy: call the mod itself.
        void HookSurfacePainter(Assembly a)
        {
            Type launcherType = a.GetType("DAVICC.SurfacePainter.SurfaceLauncher");
            Type modType = a.GetType("DAVICC.SurfacePainter.SurfaceMod");
            if (launcherType == null || modType == null) return;
            string modName = a.GetName().Name;
            if (entries.Any(e => e.mod == modName && e.press != null && e.target != null)) return;
            var launcher = Resources.FindObjectsOfTypeAll(launcherType).OfType<MonoBehaviour>().FirstOrDefault(c => c.gameObject.scene.IsValid());
            if (launcher == null) return;
            FieldInfo icon = launcherType.GetField("Icon", Any), current = launcherType.GetField("current", Any);
            FieldInfo instance = modType.GetField("Instance", Any);
            MethodInfo toggle = modType.GetMethod("ToggleLauncher", Any);
            PropertyInfo running = modType.GetProperty("LauncherActive", Any);
            if (instance == null || toggle == null) { LogWarning("Surface Painter changed: can't connect to it"); return; }
            Entry entry = Add(launcher.gameObject, icon?.GetValue(launcher) as Sprite, "Surface Painter", modName);
            entry.press = () => toggle.Invoke(instance.GetValue(null), null);
            if (running != null) entry.active = () => (bool)running.GetValue(instance.GetValue(null));
            Type painter = a.GetType("DAVICC.SurfacePainter.PainterTool");
            Watch(painter, "OnEnable");
            Watch(painter, "OnDisable");
            entry.hide = hidden =>
            {
                launcher.enabled = !hidden;
                current?.SetValue(null, hidden ? null : launcher); // or its hidden spot would still block clicks
            };
        }

        // Road Cut Toggle: lit while Cut Terrain mode is on.
        void HookRoadCut(Assembly a)
        {
            Type type = a.GetType("RoadCutToggle.RoadCutToggleMod");
            PropertyInfo instance = type?.GetProperty("Instance", Any), cut = type?.GetProperty("IsCutTerrainEnabled", Any);
            if (instance == null || cut == null) return;
            Watch(type, "SetCutTerrain");
            string modName = a.GetName().Name;
            foreach (Entry e in entries.Where(e => e.active == null && e.mod == modName))
                e.active = () => (bool)cut.GetValue(instance.GetValue(null));
        }

        // ---- Icons grabbed by hand ----
        public const string Picked = "picked";

        // Names are not unique ("IconButton"). Repeated siblings are told apart by their mod, which stays
        // the same between sessions, and only by position when no mod can be identified.
        static string PathOf(Transform t)
        {
            Transform parent = t.parent;
            if (parent == null) return t.name;
            string name = t.name;
            for (int i = 0; i < parent.childCount; i++)
                if (i != t.GetSiblingIndex() && parent.GetChild(i).name == t.name)
                {
                    name += "#" + (OwnerOf(t.gameObject) ?? t.GetSiblingIndex().ToString());
                    break;
                }
            return PathOf(parent) + "/" + name;
        }

        // The mod behind an on-screen object: its click handler, or any script it put on it.
        static string OwnerOf(GameObject go)
        {
            foreach (MonoBehaviour script in go.GetComponents<MonoBehaviour>())
                if (script != null && IsModAssembly(script.GetType().Assembly)) return script.GetType().Assembly.GetName().Name;
            return go.TryGetComponent(out Button button) ? ModScanner.OwnerOf(button, out _) : null;
        }

        static string NameOfPath(string path)
        {
            string last = path.Substring(path.LastIndexOf('/') + 1);
            int mark = last.LastIndexOf('#');
            return mark > 0 ? last.Substring(0, mark) : last;
        }

        static bool IsMeaningfulLabel(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            string t = s.Trim();
            return t.Length > 1 && !int.TryParse(t, out _);
        }

        static bool LooksLikeTipMember(string name) =>
            name.IndexOf("text", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("tip", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("title", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("label", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("desc", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("name", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("msg", StringComparison.OrdinalIgnoreCase) >= 0;

        static readonly Dictionary<Type, FieldInfo[]> tipFields = new Dictionary<Type, FieldInfo[]>();

        static string ReadTooltipComponent(MonoBehaviour component)
        {
            if (component == null) return null;
            Type type = component.GetType();
            if (!tipFields.TryGetValue(type, out FieldInfo[] fields)) // looked up once per script type
                tipFields[type] = fields = type.Name.IndexOf("Tooltip", StringComparison.OrdinalIgnoreCase) < 0 ? Array.Empty<FieldInfo>() : type.GetFields(Any);
            string fallback = null;
            foreach (FieldInfo field in fields)
            {
                string value = null;
                try
                {
                    object raw = field.GetValue(component);
                    value = raw as string ?? (raw as Func<string>)?.Invoke(); // ToolTipTrigger.detail is a Func
                }
                catch { } // another mod's tooltip code must not break the bar
                if (!IsMeaningfulLabel(value)) continue;
                string line = value.Trim().Split('\n')[0].Trim();
                if (field.FieldType != typeof(string) || LooksLikeTipMember(field.Name)) return line;
                if (fallback == null) fallback = line;
            }
            return fallback;
        }

        static bool IsGenericName(string name) => name == "IconButton" || name == "Button" || name == "Image" || name == "Icon";

        // Tooltip, then caption, then a meaningful object name, then the mod's name.
        static string ReadLabel(GameObject go)
        {
            foreach (MonoBehaviour component in go.GetComponentsInChildren<MonoBehaviour>(true)) // the object itself comes first
            {
                string tip = ReadTooltipComponent(component);
                if (tip != null) return tip;
            }
            foreach (TMP_Text caption in go.GetComponentsInChildren<TMP_Text>(true))
            {
                string text = caption.text?.Trim();
                if (IsMeaningfulLabel(text)) return text.Split('\n')[0].Trim();
            }
            if (!IsGenericName(go.name) && IsMeaningfulLabel(go.name)) return go.name;
            return OwnerOf(go) ?? go.name;
        }

        public void Read(Entry e)
        {
            e.discovered = true;
            e.label = ReadLabel(e.target);
        }

        // Re-reads every icon and name that can change after it was first seen.
        public void Reread()
        {
            foreach (Entry e in entries)
                if (e.discovered && e.target != null) Read(e);
        }

        Entry AddPicked(GameObject go, string path)
        {
            Entry e = Add(go, null, go.name, Picked, Picked + "|" + path);
            Read(e);
            return e;
        }

        public void Grab(GameObject go)
        {
            string path = PathOf(go.transform);
            Entry entry = AddPicked(go, path);
            if (entry.mod == Picked && !settings.picked.Contains(path)) settings.picked.Add(path);
            if (!settings.shownIcons.Contains(entry.key)) settings.shownIcons.Add(entry.key);
            Changed();
            SGModAPI.Notify("Added to toolbar: " + entry.label);
        }

        // After a restart, or when a mod rebuilds its panel, find the grabbed icons again.
        public void FindPicked()
        {
            if (settings.picked.Count == 0) return;
            var missing = settings.picked.Where(p => !entries.Any(e => e.target != null && e.key == Picked + "|" + p)).ToList();
            if (missing.Count == 0) return;
            var names = new HashSet<string>(missing.Select(NameOfPath));
            foreach (RectTransform r in Resources.FindObjectsOfTypeAll<RectTransform>())
            {
                if (!r.gameObject.scene.IsValid() || !names.Contains(r.name)) continue;
                string path = PathOf(r);
                if (missing.Remove(path))
                {
                    AddPicked(r.gameObject, path);
                    if (missing.Count == 0) break;
                }
            }
        }

        public void StartGrab()
        {
            new GameObject("Unified Mod Bar picker").AddComponent<Picker>();
            SGModAPI.Notify("Left-click the icon to grab (right-click cancels)");
        }

        public void Press(Entry e)
        {
            if (e.target == null) return;
            if (e.press != null) { e.press(); return; }
            if (e.button != null) { if (e.button.interactable) e.button.onClick.Invoke(); return; }
            if (!e.target.activeInHierarchy) { SGModAPI.Notify("Open the panel holding this icon first"); return; }
            var data = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(e.target, data, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(e.target, data, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(e.target, data, ExecuteEvents.pointerClickHandler);
        }

        public override void OnCityReady(bool loadedFromSave)
        {
            entries.RemoveAll(e => e.target == null);
            if (bar != null) UnityEngine.Object.Destroy(bar.gameObject);
            bar = new GameObject("Unified Mod Bar").AddComponent<Bar>();
            options = new OptionsUI();
        }

        public override void OnSettingsUI(SGModSettingsUI ui)
        {
            if (bar != null) bar.StartCoroutine(ReplaceSettingsWindow());
            ui.AddHeader("Unified Mod Bar");
            ui.AddButton("Open toolbar options", OpenOptions);
            ui.AddButton("Reset bar position", () => { settings.x = settings.y = 200; settings.locked = false; Changed(); });
        }

        // The game always opens its own options window first: close it and open ours instead.
        IEnumerator ReplaceSettingsWindow()
        {
            yield return null; // let the game finish building it
            TMP_Text title = UnityEngine.Object.FindObjectsOfType<TMP_Text>().FirstOrDefault(t => t.text != null && (t.text.StartsWith("Unified Mod Bar - ") || t.text.StartsWith("Mod Toolbar - ")));
            if (title == null) yield break;
            for (Transform p = title.transform.parent; p != null; p = p.parent)
            {
                Button close = p.GetComponentsInChildren<Button>().FirstOrDefault(b => ((RectTransform)b.transform).rect.width < 150);
                if (close == null) continue;
                close.onClick.Invoke();
                break;
            }
            OpenOptions();
        }

        public void OpenOptions()
        {
            if (bar != null) bar.Discover(); // picks up buttons created after the first minute
            options?.Open();
        }
        public void Save() => SGModSettings.Save(this, settings);
        public void Changed() { if (bar != null) bar.MarkDirty(); else Save(); }
        public void ChangedLayout() { if (bar != null) bar.MarkLayoutDirty(); else Save(); }
        public void ChangedOpacity() { if (bar != null) bar.UpdateOpacity(); else Save(); }
        public void HideChanged() { if (bar != null) bar.MarkHideDirty(); else Save(); }

        public List<Entry> Ordered()
        {
            entries.RemoveAll(e => e.target == null);
            return entries.OrderBy(e => { int i = settings.order.IndexOf(e.key); return i < 0 ? int.MaxValue : i; }).ToList();
        }

        // Chosen in the Icons or Mods column: listed in the Toolbar column
        public bool Selected(Entry e) =>
            (e.mod == Picked || e.target.activeSelf) && (settings.shownIcons.Contains(e.key) || settings.shownMods.Contains(e.mod));

        public bool Visible(Entry e) => Selected(e) && !settings.hideOnBar.Contains(e.key);

        static List<Assembly> modAssemblies;
        static HashSet<Assembly> modAssemblySet;

        public static bool IsModAssembly(Assembly a)
        {
            if (modAssemblySet == null) ModAssemblies();
            return a != null && modAssemblySet.Contains(a);
        }

        static bool IsFrameworkAssembly(string name) =>
            name.StartsWith("System", StringComparison.Ordinal) ||
            name.StartsWith("Unity", StringComparison.Ordinal) ||
            name.StartsWith("Mono.", StringComparison.Ordinal) ||
            name.StartsWith("Microsoft.", StringComparison.Ordinal) ||
            name == "mscorlib" ||
            name == "netstandard" ||
            name == "0Harmony" ||
            name == "Harmony";

        // Every loaded code mod (an assembly holding an SGCodeMod class), except this one.
        public static List<Assembly> ModAssemblies()
        {
            if (modAssemblies != null) return modAssemblies;
            modAssemblies = new List<Assembly>();
            modAssemblySet = new HashSet<Assembly>();
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.IsDynamic || a == typeof(SGCodeMod).Assembly || a == typeof(UnifiedModBar).Assembly) continue;
                string name = a.GetName().Name;
                if (IsFrameworkAssembly(name)) continue;
                Type[] types;
                try { types = a.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                catch { continue; }
                if (types.Any(t => t != null && t != typeof(SGCodeMod) && typeof(SGCodeMod).IsAssignableFrom(t)))
                {
                    modAssemblies.Add(a);
                    modAssemblySet.Add(a);
                }
            }
            return modAssemblies;
        }
    }
}