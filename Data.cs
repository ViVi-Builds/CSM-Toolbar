using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace UnifiedModBarMod
{
    [Serializable]
    public class Settings
    {
        public bool vertical = false, locked = false, autoSize = false;
        public float opacity = 88;
        public float width = 900, height = 140, iconSize = 96, spacing = 12, x = 200, y = 200;
        public List<string> order = new List<string>();
        public List<string> shownIcons = new List<string>();
        public List<string> shownMods = new List<string>();
        public List<string> hideOriginal = new List<string>(); // entry keys: original button hidden
        public List<string> hideOnBar = new List<string>();    // entry keys: kept in the list, not on the bar
        public List<string> picked = new List<string>();       // hierarchy paths of hand-grabbed icons
    }

    public class Entry
    {
        public string key, mod, label;
        public GameObject target;
        public Button button; // null for a grabbed icon that isn't a Button
        public Sprite sprite;
        public bool discovered;     // found on screen or grabbed: icon and name can be read again
        public Func<bool> active;  // lights the bar button while true
        public Action press;       // for icons that aren't UI objects
        public Action<bool> hide;  // same, for "Hide"
    }
}