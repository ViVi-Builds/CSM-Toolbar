using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace UnifiedModBarMod
{
    // Finds buttons that mods put on screen by hand: their click handler lives in a mod's DLL.
    public class ModScanner
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly FieldInfo CallsField = typeof(UnityEventBase).GetField("m_Calls", Hidden);
        static FieldInfo runtimeCallsField, delegateField;
        readonly HashSet<Button> done = new HashSet<Button>();

        public static string OwnerOf(Button button, out bool hasListeners)
        {
            hasListeners = false;
            object calls = CallsField?.GetValue(button.onClick);
            if (calls == null) return null;
            if (runtimeCallsField == null) runtimeCallsField = calls.GetType().GetField("m_RuntimeCalls", Hidden);
            if (!(runtimeCallsField?.GetValue(calls) is IEnumerable runtime)) return null;
            foreach (object call in runtime)
            {
                if (call == null) continue;
                hasListeners = true;
                if (delegateField == null) delegateField = call.GetType().GetField("Delegate", Hidden);
                var handler = delegateField?.GetValue(call) as Delegate;
                Assembly a = handler?.Method.DeclaringType?.Assembly;
                if (a != null && UnifiedModBar.IsModAssembly(a)) return a.GetName().Name;
            }
            return null;
        }

        public void Scan(Transform ownBar)
        {
            done.RemoveWhere(b => b == null);
            foreach (Button b in Resources.FindObjectsOfTypeAll<Button>())
            {
                if (!b.gameObject.scene.IsValid() || done.Contains(b) || b.transform.IsChildOf(ownBar)) continue;
                // Icon buttons only: small, roughly square, no text, not part of a panel's list or row
                if (!(b.transform is RectTransform rt)) continue;
                Rect r = rt.rect;
                if (r.width < 32 || r.width > 220 || Mathf.Abs(r.width - r.height) > 24) continue;
                if (b.GetComponentInChildren<TMP_Text>(true) != null || b.GetComponentInParent<ScrollRect>() != null) continue;
                if (ButtonsBeside(b) >= 3) continue;
                string mod = OwnerOf(b, out bool hasListeners);
                if (hasListeners) done.Add(b); // judged once; buttons still without a handler are checked again
                if (mod == null || !HasPicture(b)) continue;
                var owner = UnifiedModBar.Instance;
                if (owner.entries.Any(e => e.target == b.gameObject)) continue;
                owner.Read(owner.Add(b.gameObject, null, b.name, mod));
            }
        }

        static bool HasPicture(Button b)
        {
            foreach (Image image in b.GetComponentsInChildren<Image>(true))
                if (image.sprite != null) return true;
            return false;
        }

        static int ButtonsBeside(Button b)
        {
            Transform parent = b.transform.parent;
            if (parent == null) return 0;
            int count = 0;
            for (int i = 0; i < parent.childCount; i++)
                if (parent.GetChild(i).TryGetComponent(out Button _)) count++;
            return count;
        }
    }
}