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
                case SchedulingAlgorithm.RoundRobin: return new Color(0.96f, 0.9f, 0.74f);   // Carousel: ivory
                case SchedulingAlgorithm.PriorityPreemptive: return new Color(1f, 0.42f, 0.78f);   // Warden: magenta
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

        // Enemy type colours and icons for the stage HUD (the enemy bar, the queue and the hover info).
        public static Color EnemyType(EnemyPreset t)
        {
            switch (t)
            {
                case EnemyPreset.Scout: return new Color(0.45f, 0.86f, 1f);
                case EnemyPreset.Swarm: return new Color(0.72f, 0.95f, 0.4f);
                case EnemyPreset.Carrier: return new Color(1f, 0.76f, 0.32f);
                case EnemyPreset.Tank: return new Color(0.9f, 0.62f, 0.46f);
                default: return new Color(1f, 0.38f, 0.48f);
            }
        }
        public static KsIcon EnemyIcon(EnemyPreset t)
        {
            switch (t)
            {
                case EnemyPreset.Scout: return KsIcon.Triangle;
                case EnemyPreset.Swarm: return KsIcon.Circle;
                case EnemyPreset.Carrier: return KsIcon.Diamond;
                case EnemyPreset.Tank: return KsIcon.Hexagon;
                default: return KsIcon.Burst;
            }
        }

        // Process-state badge colours (New, Ready, Running, Terminated, Missed).
        public static Color State(ProcessState s)
        {
            switch (s)
            {
                case ProcessState.New: return new Color(0.42f, 0.62f, 0.95f);
                case ProcessState.Ready: return Warn;
                case ProcessState.Running: return Good;
                case ProcessState.Terminated: return new Color(0.55f, 0.6f, 0.68f);
                case ProcessState.Missed: return Bad;
                default: return new Color(0.24f, 0.27f, 0.32f);
            }
        }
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
                case SchedulingAlgorithm.RoundRobin: return "Carousel";
                case SchedulingAlgorithm.PriorityPreemptive: return "Warden";
                default: return "Guardian";
            }
        }
        public static bool Preemptive(SchedulingAlgorithm a) { return a == SchedulingAlgorithm.SRTF || a == SchedulingAlgorithm.RoundRobin || a == SchedulingAlgorithm.PriorityPreemptive; }
        // Short algorithm label for tags and tables ("PriorityPreemptive" is too long for a tag).
        public static string Tag(SchedulingAlgorithm a) { return a == SchedulingAlgorithm.PriorityPreemptive ? "P-Prio" : a == SchedulingAlgorithm.RoundRobin ? "RR" : a.ToString(); }
        public static string Kind(SchedulingAlgorithm a)
        {
            if (a == SchedulingAlgorithm.RoundRobin) return "Preemptive (quantum " + GameRules.RoundRobinQuantum + ")";
            return Preemptive(a) ? "Preemptive" : "Non-preemptive";
        }
        public static string Rule(SchedulingAlgorithm a)
        {
            switch (a)
            {
                case SchedulingAlgorithm.FCFS: return "Shoots the enemy that arrived first and stays locked until it is destroyed.";
                case SchedulingAlgorithm.SJF: return "Picks the enemy with the smallest total HP (burst), then stays locked until it is destroyed.";
                case SchedulingAlgorithm.SRTF: return "Every turn, shoots the enemy with the least HP left and switches at once when a weaker one arrives.";
                case SchedulingAlgorithm.PriorityPreemptive: return "Always shoots the enemy carrying the most crystals and switches at once when a more urgent one arrives.";
                case SchedulingAlgorithm.RoundRobin: return "Takes turns: shoots the front enemy for at most " + GameRules.RoundRobinQuantum + " turns, then sends it to the back of the queue.";
                default: return "Picks the enemy carrying the most crystals (3 = most urgent), then stays locked until it is destroyed.";
            }
        }
        public static string Label(SchedulingAlgorithm a) { return Name(a) + " (" + a + ")"; }
    }

    public enum KsIcon { Star, Gem, Circle, Triangle, Diamond, Square, Hexagon, Burst, Lock, Clock, Tower }

    // Small immediate-mode UI kit on a virtual canvas: height 1080, width follows the screen aspect.
    public static class KsGui
    {
        public static float Scale { get; private set; }
        // The campaign theme while the campaign draws (null elsewhere: Trials and the Lab keep the plain look).
        public static CampaignTheme Theme;
        public static float W { get; private set; }
        public static float H { get; private set; }
        static readonly Dictionary<int, Texture2D> textures = new Dictionary<int, Texture2D>();
        static readonly Dictionary<string, GUIStyle> styles = new Dictionary<string, GUIStyle>();

        // Virtual canvas size for a screen size (the layout tests use it for 1920x1080 and 1280x720).
        public static Vector2 VirtualSize(float screenW, float screenH)
        {
            float s = Mathf.Max(0.3f, Mathf.Min(screenW / 1920f, screenH / 1080f));
            return new Vector2(screenW / s, screenH / s);
        }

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
            if (Theme != null) { KsTheme.Panel(r, accent); return; }
            Fill(r, KsColors.Panel);
            Outline(r, KsColors.Border);
            if (accent.HasValue) Fill(new Rect(r.x, r.y, r.width, 3), accent.Value);
        }

        public static GUIStyle Style(int size, Color color, bool bold = false, TextAnchor anchor = TextAnchor.UpperLeft, bool wrap = false)
        {
            Font font = null;
            if (Theme != null) { size = Theme.TextSize(size); font = bold ? Theme.BoldFont : Theme.BodyFont; }
            string key = size + "|" + color + "|" + bold + "|" + anchor + "|" + wrap + "|" + (font != null ? font.name : "-");
            GUIStyle s;
            if (styles.TryGetValue(key, out s)) return s;
            s = new GUIStyle(GUI.skin.label) { fontSize = size, alignment = anchor, wordWrap = wrap, richText = true, clipping = TextClipping.Clip };
            if (font != null) { s.font = font; bold = false; }   // Rajdhani Bold is its own font file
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
            if (Theme != null) return KsTheme.Button(r, text, accent, selected, enabled, size);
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
            if (Theme != null) { KsTheme.Tag(r, text, c, Theme.TextSize(size)); return; }
            Fill(r, c);
            Text(r, text, size, Luma(c) > 0.55f ? new Color(0.05f, 0.06f, 0.08f) : Color.white, true, TextAnchor.MiddleCenter);
        }

        public static float Luma(Color c) { return 0.299f * c.r + 0.587f * c.g + 0.114f * c.b; }

        // Crystal icons: lit ones glow, stolen ones go dark.
        public static void Crystals(Rect r, int lit, int total, float cell = 10, float gap = 4)
        {
            for (int i = 0; i < total; i++)
            {
                var c = new Rect(r.x + i * (cell + gap), r.y + (r.height - cell) / 2, cell, cell);
                Icon(c, KsIcon.Gem, i < lit ? KsColors.Crystal : new Color(0.2f, 0.25f, 0.32f));
            }
        }

        // Drawn star icons (the mission rating): lit = gold, the rest dark.
        public static readonly Color StarLit = new Color(1f, 0.8f, 0.25f), StarDark = new Color(0.22f, 0.25f, 0.3f);
        public static void Stars(Rect r, int lit, int total, float size, float gap)
        {
            for (int i = 0; i < total; i++)
                Icon(new Rect(r.x + i * (size + gap), r.y + (r.height - size) / 2, size, size), KsIcon.Star, i < lit ? StarLit : StarDark);
        }

        // ------------------------------------------------------------------ icons (drawn once into small textures, tinted when drawn)
        static readonly Dictionary<KsIcon, Texture2D> icons = new Dictionary<KsIcon, Texture2D>();
        public const int IconSize = 64;

        public static void Icon(Rect r, KsIcon icon, Color c)
        {
            if (Event.current != null && Event.current.type != EventType.Repaint) return;
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(r, IconTexture(icon));
            GUI.color = old;
        }

        public static Texture2D IconTexture(KsIcon icon)
        {
            Texture2D t;
            if (icons.TryGetValue(icon, out t) && t != null) return t;
            int n = IconSize;
            t = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[n * n];
            var parts = IconParts(icon);
            var facet = icon == KsIcon.Gem ? new[] { new Vector2(0.24f, 0.12f), new Vector2(0.76f, 0.12f), new Vector2(0.9f, 0.34f), new Vector2(0.1f, 0.34f) } : null;
            const int ss = 4;   // 4x4 samples per pixel for smooth edges
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int inside = 0, top = 0;
                    for (int sy = 0; sy < ss; sy++)
                        for (int sx = 0; sx < ss; sx++)
                        {
                            // shape space: (0,0) top-left, (1,1) bottom-right; texture rows go bottom-up
                            var p = new Vector2((x + (sx + 0.5f) / ss) / n, 1 - (y + (sy + 0.5f) / ss) / n);
                            bool on = false;
                            foreach (var part in parts) if (Inside(part.Key, p)) on = part.Value;
                            if (on) { inside++; if (facet != null && Inside(facet, p)) top++; }
                        }
                    float a = inside / (float)(ss * ss);
                    float shade = facet == null ? 1 : Mathf.Lerp(0.78f, 1f, inside > 0 ? top / (float)inside : 0);
                    px[y * n + x] = new Color(shade, shade, shade, a);
                }
            t.SetPixels(px); t.Apply();
            icons[icon] = t;
            return t;
        }

        // An icon as parts in order: true = add the polygon, false = cut it out (the last part a point is in wins).
        public static List<KeyValuePair<Vector2[], bool>> IconParts(KsIcon icon)
        {
            var list = new List<KeyValuePair<Vector2[], bool>>();
            System.Action<Vector2[], bool> add = (p, on) => list.Add(new KeyValuePair<Vector2[], bool>(p, on));
            System.Func<float, float, float, float, Vector2[]> box = (x0, y0, x1, y1) => new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1) };
            switch (icon)
            {
                case KsIcon.Lock:
                    add(Regular(40, 0.27f, 0, new Vector2(0.5f, 0.38f)), true);       // shackle
                    add(Regular(40, 0.17f, 0, new Vector2(0.5f, 0.38f)), false);
                    add(box(0.15f, 0.44f, 0.85f, 0.93f), true);                         // body
                    add(box(0.46f, 0.58f, 0.54f, 0.78f), false);                        // keyhole
                    break;
                case KsIcon.Clock:
                    add(Regular(40, 0.46f, 0, new Vector2(0.5f, 0.5f)), true);
                    add(Regular(40, 0.36f, 0, new Vector2(0.5f, 0.5f)), false);
                    add(box(0.46f, 0.2f, 0.54f, 0.54f), true);                          // hands
                    add(box(0.46f, 0.46f, 0.74f, 0.54f), true);
                    break;
                case KsIcon.Tower:
                    add(new[] { new Vector2(0.14f, 0.92f), new Vector2(0.86f, 0.92f), new Vector2(0.74f, 0.7f), new Vector2(0.26f, 0.7f) }, true);   // base
                    add(box(0.3f, 0.38f, 0.7f, 0.72f), true);                           // body
                    add(box(0.5f, 0.44f, 0.94f, 0.54f), true);                          // barrel
                    add(Regular(30, 0.17f, 0, new Vector2(0.5f, 0.36f)), true);         // turret
                    break;
                default: add(IconShape(icon), true); break;
            }
            return list;
        }

        // Outline of an icon in shape space (0..1, y down).
        public static Vector2[] IconShape(KsIcon icon)
        {
            switch (icon)
            {
                case KsIcon.Star: return StarPoints(5, 0.47f, 0.19f, new Vector2(0.5f, 0.53f));
                case KsIcon.Burst: return StarPoints(8, 0.47f, 0.3f, new Vector2(0.5f, 0.5f));
                case KsIcon.Gem: return new[] { new Vector2(0.24f, 0.12f), new Vector2(0.76f, 0.12f), new Vector2(0.95f, 0.34f), new Vector2(0.5f, 0.94f), new Vector2(0.05f, 0.34f) };
                case KsIcon.Triangle: return new[] { new Vector2(0.5f, 0.08f), new Vector2(0.94f, 0.88f), new Vector2(0.06f, 0.88f) };
                case KsIcon.Diamond: return new[] { new Vector2(0.5f, 0.04f), new Vector2(0.92f, 0.5f), new Vector2(0.5f, 0.96f), new Vector2(0.08f, 0.5f) };
                case KsIcon.Square: return new[] { new Vector2(0.1f, 0.1f), new Vector2(0.9f, 0.1f), new Vector2(0.9f, 0.9f), new Vector2(0.1f, 0.9f) };
                case KsIcon.Hexagon: return Regular(6, 0.46f, 0);
                default: return Regular(40, 0.44f, 0);
            }
        }

        // A star with the given number of points; the first point straight up.
        public static Vector2[] StarPoints(int points, float outer, float inner, Vector2 c)
        {
            var p = new Vector2[points * 2];
            for (int i = 0; i < p.Length; i++)
            {
                float a = Mathf.PI * i / points - Mathf.PI / 2, r = i % 2 == 0 ? outer : inner;
                p[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            }
            return p;
        }

        static Vector2[] Regular(int sides, float r, float turn) { return Regular(sides, r, turn, new Vector2(0.5f, 0.5f)); }

        static Vector2[] Regular(int sides, float r, float turn, Vector2 c)
        {
            var p = new Vector2[sides];
            for (int i = 0; i < sides; i++) { float a = 2 * Mathf.PI * (i + turn) / sides; p[i] = new Vector2(c.x + Mathf.Cos(a) * r, c.y + Mathf.Sin(a) * r); }
            return p;
        }

        public static bool Inside(Vector2[] poly, Vector2 p)
        {
            bool c = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                if ((poly[i].y > p.y) != (poly[j].y > p.y) && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) c = !c;
            return c;
        }

        public static void Bar(Rect r, float fraction, Color c)
        {
            Fill(r, new Color(0, 0, 0, 0.55f));
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(fraction), r.height), c);
        }

        public static void Dim(float alpha)
        {
            var c = Theme != null ? Theme.BackdropDim : new Color(0.01f, 0.015f, 0.03f, 1);
            Fill(new Rect(0, 0, W, H), new Color(c.r, c.g, c.b, alpha * (Theme != null ? c.a / 0.6f : 1)));
        }
    }
}
