using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege
{
    // The campaign look, drawn with IMGUI: glass panels with cut corners (top-left and bottom-right), a thin border
    // with an outer glow and an optional glowing header strip; slanted buttons; Orbitron titles. The shapes are
    // small distance-field textures drawn 9-sliced, so any panel size costs nothing extra.
    // KsGui routes Panel / Button / Text to this while KsGui.Theme is set (only during the campaign's OnGUI).
    public static class KsTheme
    {
        sealed class Shape { public GUIStyle Fill, Line, Glow; public float Margin; }
        static readonly Dictionary<string, Shape> shapes = new Dictionary<string, Shape>();
        static readonly GUIContent none = GUIContent.none;

        static CampaignTheme Th { get { return KsGui.Theme; } }

        // Outline of a cut-corner box (y down): cuts at the top-left and/or the bottom-right corner.
        public static Vector2[] CutCorners(float w, float h, float cut, bool topLeft, bool bottomRight)
        {
            var p = new List<Vector2>();
            if (topLeft) { p.Add(new Vector2(0, cut)); p.Add(new Vector2(cut, 0)); } else p.Add(new Vector2(0, 0));
            p.Add(new Vector2(w, 0));
            if (bottomRight) { p.Add(new Vector2(w, h - cut)); p.Add(new Vector2(w - cut, h)); } else p.Add(new Vector2(w, h));
            p.Add(new Vector2(0, h));
            return p.ToArray();
        }

        // The 9-slice textures of a cut-corner shape (fill, border line, outer glow), made once per size set.
        static Shape Cut(float cut, float border, float glow, bool topLeft, bool bottomRight)
        {
            string key = cut + "|" + border + "|" + glow + "|" + topLeft + "|" + bottomRight;
            Shape s;
            if (shapes.TryGetValue(key, out s) && s.Fill.normal.background != null) return s;
            // the 9-slice border is the glow margin plus the cut: small enough that a header strip (48) keeps a middle
            int m = Mathf.CeilToInt(glow + 2), core = Mathf.CeilToInt(cut) + 2, n = 2 * (m + core) + 4;
            var poly = CutCorners(n - 2 * m, n - 2 * m, cut, topLeft, bottomRight);
            for (int i = 0; i < poly.Length; i++) poly[i] += new Vector2(m, m);
            var fill = new Color[n * n]; var line = new Color[n * n]; var gl = new Color[n * n];
            float bw = Mathf.Max(1, border), gr = Mathf.Max(1, glow);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var p = new Vector2(x + 0.5f, n - y - 0.5f);
                    float d = KsMenuGfx.SignedDistance(poly, p);
                    int i = y * n + x;
                    fill[i] = new Color(1, 1, 1, Mathf.Clamp01(0.5f - d));
                    line[i] = new Color(1, 1, 1, Mathf.Clamp01(bw / 2 + 0.5f - Mathf.Abs(d + bw / 2)));
                    gl[i] = new Color(1, 1, 1, d > 0 ? Mathf.Clamp01(Mathf.Exp(-d / (gr / 2.6f))) : 0);
                }
            int b = m + core;
            s = new Shape { Fill = Style(n, fill, b), Line = Style(n, line, b), Glow = Style(n, gl, b), Margin = m };
            shapes[key] = s;
            return s;
        }

        static GUIStyle Style(int n, Color[] px, int border)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.SetPixels(px); t.Apply();
            var st = new GUIStyle { border = new RectOffset(border, border, border, border) };
            st.normal.background = t;
            return st;
        }

        static void Draw(GUIStyle st, Rect r, Color c)
        {
            var old = GUI.color; GUI.color = c;
            st.Draw(r, none, false, false, false, false);
            GUI.color = old;
        }

        // A cut-corner glass panel. border = line colour, glow 0..1; header = the glowing strip's text (null = none).
        public static void Panel(Rect r, Color? border = null, float glow = 0.35f, string header = null, Color? fill = null, bool small = false)
        {
            var T = Th; if (T == null) return;
            var S = T.Sizes;
            float cut = small ? S.smallCorner : S.corner;
            Color line = border ?? T.Border;
            if (Event.current.type == EventType.Repaint)
            {
                var s = Cut(cut, S.border, S.glow, true, true);
                var outer = new Rect(r.x - s.Margin, r.y - s.Margin, r.width + 2 * s.Margin, r.height + 2 * s.Margin);
                Draw(s.Fill, outer, fill ?? T.Glass);
                if (glow > 0.01f) Draw(s.Glow, outer, new Color(line.r, line.g, line.b, glow));
                Draw(s.Line, outer, line);
            }
            // header text: the panel's own colour, or the accent on a plain panel (the border colour is too dim to read)
            if (header != null) Header(new Rect(r.x, r.y, r.width, S.headerHeight), header, border ?? T.Accent, cut);
        }

        // The glowing strip at the top of a panel, with its title in Orbitron.
        public static void Header(Rect r, string text, Color c, float cut)
        {
            var T = Th; var S = T.Sizes;
            if (Event.current.type == EventType.Repaint)
            {
                var s = Cut(cut, S.border, S.glow, true, false);
                var outer = new Rect(r.x - s.Margin, r.y - s.Margin, r.width + 2 * s.Margin, r.height + 2 * s.Margin);
                Draw(s.Fill, outer, new Color(c.r, c.g, c.b, T.Header.a));
                KsGui.Fill(new Rect(r.x, r.yMax - 2, r.width, 2), c);
                KsGui.Fill(new Rect(r.x, r.yMax - 5, r.width, 6), new Color(c.r, c.g, c.b, 0.18f));
            }
            Title(new Rect(r.x + cut + 12, r.y, r.width - cut - 24, r.height), text, S.headerText, c, TextAnchor.MiddleLeft, false);
        }

        // A slanted button. primary = filled with the accent (the main action on a screen).
        public static bool Button(Rect r, string text, Color? accent = null, bool primary = false, bool enabled = true, int size = 0)
        {
            var T = Th;
            Color a = accent ?? T.Accent;
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            if (Event.current.type == EventType.Repaint)
            {
                var s = Cut(T.Sizes.buttonSlant, T.Sizes.border, T.Sizes.glow * 0.8f, true, true);
                var outer = new Rect(r.x - s.Margin, r.y - s.Margin, r.width + 2 * s.Margin, r.height + 2 * s.Margin);
                Color fill = !enabled ? new Color(0.05f, 0.06f, 0.08f, 0.85f) : primary ? (hover ? Color.Lerp(a, Color.white, 0.2f) : a) : hover ? T.GlassLight : T.Glass;
                Draw(s.Fill, outer, fill);
                if (enabled && (primary || hover)) Draw(s.Glow, outer, new Color(a.r, a.g, a.b, hover ? 0.8f : 0.45f));
                Draw(s.Line, outer, !enabled ? new Color(0.2f, 0.22f, 0.26f) : primary || hover ? a : T.Border);
            }
            Color tc = !enabled ? T.Dim : primary ? new Color(0.02f, 0.05f, 0.09f) : hover ? Color.white : T.Text;
            int ts = size > 0 ? T.TextSize(size) : T.Sizes.label;
            KsMenuGfx.Text(r, text, T.BoldFont, ts, tc, TextAnchor.MiddleCenter);
            return enabled && GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        // Orbitron text. Orbitron has no middle dot: "A · B" is drawn as two runs with a small square between.
        public static void Title(Rect r, string text, int size, Color c, TextAnchor anchor = TextAnchor.MiddleLeft, bool glow = true)
        {
            var T = Th; var font = T.TitleFont;
            if (string.IsNullOrEmpty(text)) return;
            if (text.IndexOf('·') < 0)
            {
                if (glow) KsMenuGfx.GlowText(r, text, font, size, c, c, size * 0.22f, anchor);
                else KsMenuGfx.Text(r, text, font, size, c, anchor);
                return;
            }
            var parts = text.Split('·');
            float dotGap = size * 0.9f, total = 0;
            for (int i = 0; i < parts.Length; i++) { parts[i] = parts[i].Trim(); total += KsMenuGfx.TextWidth(font, parts[i], size) + (i > 0 ? dotGap : 0); }
            float x = anchor == TextAnchor.MiddleCenter || anchor == TextAnchor.UpperCenter ? r.center.x - total / 2 : anchor == TextAnchor.MiddleRight || anchor == TextAnchor.UpperRight ? r.xMax - total : r.x;
            var la = anchor == TextAnchor.UpperLeft || anchor == TextAnchor.UpperCenter || anchor == TextAnchor.UpperRight ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0)
                {
                    float d = Mathf.Max(4, size * 0.16f), cy = la == TextAnchor.MiddleLeft ? r.center.y : r.y + size * 0.62f;
                    if (Event.current.type == EventType.Repaint) KsGui.Fill(new Rect(x + dotGap / 2 - d / 2, cy - d / 2, d, d), c);
                    x += dotGap;
                }
                float w = KsMenuGfx.TextWidth(font, parts[i], size) + 4;
                var pr = new Rect(x, r.y, w + 8, r.height);
                if (glow) KsMenuGfx.GlowText(pr, parts[i], font, size, c, c, size * 0.22f, la);
                else KsMenuGfx.Text(pr, parts[i], font, size, c, la);
                x += w - 4;
            }
        }

        // Width of a title in Orbitron (dots counted as the gap they get).
        public static float TitleWidth(CampaignTheme T, string text, int size)
        {
            var parts = text.Split('·'); float total = 0;
            for (int i = 0; i < parts.Length; i++) total += KsMenuGfx.TextWidth(T.TitleFont, parts[i].Trim(), size) + (i > 0 ? size * 0.9f : 0);
            return total;
        }

        // Lines a text takes when word-wrapped to a width (the same word wrap as the layout tests).
        public static int WrappedLines(Font font, string text, int size, float width)
        {
            int lines = 1; float x = 0, space = KsMenuGfx.TextWidth(font, " ", size);
            if (space <= 0) space = size * 0.25f;
            foreach (var word in (text ?? "").Split(' '))
            {
                float w = KsMenuGfx.TextWidth(font, word, size);
                if (x > 0 && x + space + w > width) { lines++; x = w; }
                else x += (x > 0 ? space : 0) + w;
            }
            return lines;
        }

        // The largest size from max down to min whose word-wrapped text fits the box (min if none does).
        public static int FitWrapped(Font font, string text, float width, float height, int max, int min)
        {
            for (int size = max; size > min; size--) if (WrappedLines(font, text, size, width) * size * 1.2f <= height) return size;
            return min;
        }

        // Body text in Rajdhani (no size clamp below: callers pass theme sizes).
        public static void Text(Rect r, string text, int size, Color c, bool bold = false, TextAnchor anchor = TextAnchor.UpperLeft, bool wrap = false)
        {
            var T = Th;
            KsMenuGfx.Text(r, text, bold ? T.BoldFont : T.BodyFont, size, c, anchor, wrap);
        }

        // A thin stat bar (HP, speed): dark track, coloured fill.
        public static void Bar(Rect r, float fraction, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            KsGui.Fill(r, new Color(1, 1, 1, 0.1f));
            KsGui.Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(fraction), r.height), c);
        }

        // A small slanted tag (algorithm, state) with dark or light text by the fill's brightness.
        public static void Tag(Rect r, string text, Color fill, int size = 0)
        {
            var T = Th;
            if (Event.current.type == EventType.Repaint)
            {
                var s = Cut(T.Sizes.smallCorner * 0.6f, 1, 2, true, true);
                Draw(s.Fill, new Rect(r.x - s.Margin, r.y - s.Margin, r.width + 2 * s.Margin, r.height + 2 * s.Margin), fill);
            }
            KsMenuGfx.Text(r, text, T.BoldFont, size > 0 ? size : T.Sizes.small, KsGui.Luma(fill) > 0.55f ? new Color(0.03f, 0.05f, 0.08f) : Color.white, TextAnchor.MiddleCenter);
        }
    }
}
