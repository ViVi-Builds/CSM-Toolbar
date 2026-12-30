using UnityEngine;

namespace UnifiedModBarMod
{
    // One yellow for the whole mod: the one on the checkboxes (#D99A45).
    public static class Theme
    {
        public static readonly Color Accent = new Color32(217, 154, 69, 255);

        public static Color Fade(float alpha) => new Color(Accent.r, Accent.g, Accent.b, alpha);
    }
}
