using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege
{
    public static class KsColors
    {
        public static readonly Color Panel = new Color(0.03f, 0.05f, 0.085f, 0.93f);
        public static readonly Color PanelLight = new Color(0.07f, 0.1f, 0.155f, 0.97f);
        public static readonly Color Border = new Color(0.17f, 0.33f, 0.46f, 1f);
        public static readonly Color Accent = new Color(0.3f, 0.88f, 1f);
        public static readonly Color Text = new Color(0.88f, 0.93f, 0.98f);
        public static readonly Color Muted = new Color(0.56f, 0.64f, 0.74f);
        public static readonly Color Good = new Color(0.35f, 0.95f, 0.55f);
        public static readonly Color Bad = new Color(1f, 0.42f, 0.36f);
        public static readonly Color Warn = new Color(1f, 0.8f, 0.3f);
        public static readonly Color Crystal = new Color(0.32f, 0.92f, 1f);
        public static readonly Color Idle = new Color(0.32f, 0.35f, 0.4f);

        public static Color Tower(SchedulingAlgorithm a)
        {
            switch (a)
            {
                case SchedulingAlgorithm.FCFS: return new Color(0.3f, 0.58f, 1f);
                case SchedulingAlgorithm.SJF: return new Color(0.35f, 0.92f, 0.45f);
                case SchedulingAlgorithm.SRTF: return new Color(1f, 0.4f, 0.3f);
                default: return new Color(1f, 0.78f, 0.25f);
            }
        }

        // E1..E4 use the proposal's Gantt colours, then a distinct palette.
        static readonly Color[] enemy =
        {
            Hex(0x4F81BD), Hex(0x9BBB59), Hex(0xC0504D), Hex(0xF79646), Hex(0x8064A2), Hex(0x4BACC6), Hex(0xE6C229), Hex(0xE377C2),
            Hex(0x17BECF), Hex(0xBCBD22), Hex(0xA0705A), Hex(0x2CA02C), Hex(0xFF7F0E), Hex(0x6B8EF0), Hex(0xD62728)
        };
        public static Color Enemy(int id) { return enemy[(Mathf.Max(1, id) - 1) % enemy.Length]; }
        static Color Hex(int rgb) { return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f); }
    }

    public static class TowerInfo
    {
        public static string Name(SchedulingAlgorithm a)
        {
            switch (a)
            {
                case SchedulingAlgorithm.FCFS: return "Sentinel";
                case SchedulingAlgorithm.SJF: return "Sniper";
                case SchedulingAlgorithm.SRTF: return "Finisher";
                default: return "Guardian";
            }
        }
        public static bool Preemptive(SchedulingAlgorithm a) { return a == SchedulingAlgorithm.SRTF; }
        public static string Kind(SchedulingAlgorithm a) { return Preemptive(a) ? "Preemptive" : "Non-preemptive"; }
        public static string Rule(SchedulingAlgorithm a)
        {
            switch (a)
            {
                case SchedulingAlgorithm.FCFS: return "Shoots the enemy that arrived first and stays locked until it is destroyed.";
                case SchedulingAlgorithm.SJF: return "Picks the enemy with the smallest total HP (burst), then stays locked until it is destroyed.";
                case SchedulingAlgorithm.SRTF: return "Every turn, shoots the enemy with the least HP left and switches at once when a weaker one arrives.";
                default: return "Picks the enemy carrying the most crystals (3 = most urgent), then stays locked until it is destroyed.";
            }
        }
        public static string Label(SchedulingAlgorithm a) { return Name(a) + " (" + a + ")"; }
    }

    // Small immediate-mode UI kit on a virtual canvas: height 1080, width follows the screen aspect.
    public static class KsGui
    {
        public static float Scale { get; private set; }
        public static float W { get; private set; }
        public static float H { get; private set; }
        static readonly Dictionary<int, Texture2D> textures = new Dictionary<int, Texture2D>();
        static readonly Dictionary<string, GUIStyle> styles = new Dictionary<string, GUIStyle>();

        public static void Begin()
        {
            Scale = Mathf.Max(0.3f, Mathf.Min(Screen.width / 1920f, Screen.height / 1080f));
            W = Screen.width / Scale; H = Screen.height / Scale;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(Scale, Scale, 1));
        }

        public static Vector2 FromScreen(Vector2 screenPixels) { return screenPixels / Scale; }

        public static Texture2D Tex(Color c)
        {
            int key = ((int)(c.r * 255) << 24) ^ ((int)(c.g * 255) << 16) ^ ((int)(c.b * 255) << 8) ^ (int)(c.a * 255);
            Texture2D t;
            if (textures.TryGetValue(key, out t) && t != null) return t;
            t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c); t.Apply();
            textures[key] = t;
            return t;
        }

        public static void Fill(Rect r, Color c) { GUI.DrawTexture(r, Tex(c)); }

        public static void Outline(Rect r, Color c, float t = 1)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c); Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y, t, r.height), c); Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        public static void Panel(Rect r, Color? accent = null)
        {
            Fill(r, KsColors.Panel);
            Outline(r, KsColors.Border);
            if (accent.HasValue) Fill(new Rect(r.x, r.y, r.width, 3), accent.Value);
        }

        public static GUIStyle Style(int size, Color color, bool bold = false, TextAnchor anchor = TextAnchor.UpperLeft, bool wrap = false)
        {
            string key = size + "|" + color + "|" + bold + "|" + anchor + "|" + wrap;
            GUIStyle s;
            if (styles.TryGetValue(key, out s)) return s;
            s = new GUIStyle(GUI.skin.label) { fontSize = size, alignment = anchor, wordWrap = wrap, richText = true, clipping = TextClipping.Clip };
            s.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            s.normal.textColor = color; s.padding = new RectOffset(0, 0, 0, 0); s.margin = new RectOffset(0, 0, 0, 0);
            styles[key] = s;
            return s;
        }

        public static void Text(Rect r, string text, int size = 20, Color? color = null, bool bold = false, TextAnchor anchor = TextAnchor.UpperLeft, bool wrap = false)
        {
            GUI.Label(r, text, Style(size, color ?? KsColors.Text, bold, anchor, wrap));
        }

        public static float TextHeight(string text, float width, int size, bool bold = false)
        {
            return Style(size, KsColors.Text, bold, TextAnchor.UpperLeft, true).CalcHeight(new GUIContent(text), width);
        }

        public static bool Button(Rect r, string text, Color? accent = null, bool selected = false, bool enabled = true, int size = 20)
        {
            Color a = accent ?? KsColors.Accent;
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            Color bg = selected ? new Color(a.r * 0.35f, a.g * 0.35f, a.b * 0.35f, 0.98f) : hover ? new Color(0.1f, 0.16f, 0.24f, 0.98f) : KsColors.PanelLight;
            if (!enabled) bg = new Color(0.06f, 0.07f, 0.09f, 0.9f);
            if (Event.current.type == EventType.Repaint)
            {
                Fill(r, bg);
                Outline(r, enabled ? (selected || hover ? a : KsColors.Border) : new Color(0.15f, 0.17f, 0.2f), selected ? 2 : 1);
            }
            Text(r, text, size, enabled ? (selected ? Color.white : KsColors.Text) : KsColors.Muted, true, TextAnchor.MiddleCenter);
            return enabled && GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        public static string Field(Rect r, string value, bool valid, int maxLength = 4)
        {
            if (!styles.ContainsKey("field"))
            {
                var f = new GUIStyle(GUI.skin.textField) { fontSize = 22, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                f.normal.background = Tex(new Color(0.02f, 0.03f, 0.05f, 1)); f.focused.background = Tex(new Color(0.05f, 0.09f, 0.14f, 1));
                f.hover.background = f.normal.background;
                f.normal.textColor = f.focused.textColor = f.hover.textColor = KsColors.Text;
                styles["field"] = f;
            }
            if (Event.current.type == EventType.Repaint && !valid) Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), KsColors.Bad);
            return GUI.TextField(r, value ?? "", maxLength, styles["field"]);
        }

        public static void Chip(Rect r, Color c, string text, int size = 16)
        {
            Fill(r, c);
            Text(r, text, size, Luma(c) > 0.55f ? new Color(0.05f, 0.06f, 0.08f) : Color.white, true, TextAnchor.MiddleCenter);
        }

        public static float Luma(Color c) { return 0.299f * c.r + 0.587f * c.g + 0.114f * c.b; }

        public static void Crystals(Rect r, int lit, int total, float cell = 10, float gap = 4)
        {
            for (int i = 0; i < total; i++)
            {
                var c = new Rect(r.x + i * (cell + gap), r.y + (r.height - cell) / 2, cell, cell);
                Fill(c, i < lit ? KsColors.Crystal : new Color(0.15f, 0.2f, 0.26f));
            }
        }

        public static void Bar(Rect r, float fraction, Color c)
        {
            Fill(r, new Color(0, 0, 0, 0.55f));
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(fraction), r.height), c);
        }

        public static void Dim(float alpha) { Fill(new Rect(0, 0, W, H), new Color(0.01f, 0.015f, 0.03f, alpha)); }
    }
}
