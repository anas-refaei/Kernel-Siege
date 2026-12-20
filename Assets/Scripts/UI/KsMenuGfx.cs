using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege
{
    // Menu graphics: slanted card shapes with a thin border and an outer glow, drawn once into textures at the
    // screen's pixel size (crisp at 1080p and 720p) and tinted when drawn; text in a given font; scanlines.
    public static class KsMenuGfx
    {
        public sealed class Shape
        {
            public Texture2D Fill, Line, Glow;
            public float Margin;              // glow margin around the shape, in virtual pixels
        }

        static readonly Dictionary<string, Shape> shapes = new Dictionary<string, Shape>();
        static readonly Dictionary<string, GUIStyle> styles = new Dictionary<string, GUIStyle>();
        static Texture2D scanlines;

        // Corners of a card: the right edge slants inward going down (x, y in virtual pixels, y down).
        public static Vector2[] SlantCorners(float w, float h, float slant)
        {
            return new[] { new Vector2(0, 0), new Vector2(w, 0), new Vector2(w - slant, h), new Vector2(0, h) };
        }

        // Signed distance to a convex polygon (negative inside), in the polygon's units.
        public static float SignedDistance(Vector2[] poly, Vector2 p)
        {
            float d = float.MaxValue;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                Vector2 a = poly[j], b = poly[i], ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                d = Mathf.Min(d, (p - (a + ab * t)).magnitude);
            }
            return KsGui.Inside(poly, p) ? -d : d;
        }

        public static Shape Slant(float w, float h, float slant, float border, float glow, float scale)
        {
            scale = Mathf.Max(0.25f, scale);
            string key = w + "|" + h + "|" + slant + "|" + border + "|" + glow + "|" + scale.ToString("F3");
            Shape s;
            if (shapes.TryGetValue(key, out s) && s.Fill != null) return s;
            float m = glow + 2;
            int tw = Mathf.CeilToInt((w + 2 * m) * scale), th = Mathf.CeilToInt((h + 2 * m) * scale);
            var poly = SlantCorners(w * scale, h * scale, slant * scale);
            for (int i = 0; i < poly.Length; i++) poly[i] += new Vector2(m * scale, m * scale);
            var fill = new Color[tw * th]; var line = new Color[tw * th]; var gl = new Color[tw * th];
            float bw = Mathf.Max(1, border * scale), gr = Mathf.Max(1, glow * scale);
            for (int y = 0; y < th; y++)
                for (int x = 0; x < tw; x++)
                {
                    var p = new Vector2(x + 0.5f, th - y - 0.5f);   // texture rows go bottom-up; shape space is y down
                    float d = SignedDistance(poly, p);
                    int i = y * tw + x;
                    fill[i] = new Color(1, 1, 1, Mathf.Clamp01(0.5f - d));
                    line[i] = new Color(1, 1, 1, Mathf.Clamp01(bw / 2 + 0.5f - Mathf.Abs(d + bw / 2)));
                    float g = d > 0 ? Mathf.Exp(-d / (gr / 2.6f)) : Mathf.Exp(d / (gr / 5f)) * 0.35f;
                    gl[i] = new Color(1, 1, 1, Mathf.Clamp01(g));
                }
            s = new Shape { Fill = Make(tw, th, fill), Line = Make(tw, th, line), Glow = Make(tw, th, gl), Margin = m };
            shapes[key] = s;
            return s;
        }

        static Texture2D Make(int w, int h, Color[] px)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.SetPixels(px); t.Apply();
            return t;
        }

        // Draws a slanted shape: panel fill, outer glow (glowAlpha 0 = none) and border line.
        public static void DrawSlant(Rect r, float slant, float border, float glow, Color fill, Color line, Color glowColor, float glowAlpha)
        {
            if (Event.current.type != EventType.Repaint) return;
            var s = Slant(r.width, r.height, slant, border, glow, KsGui.Scale);
            var outer = new Rect(r.x - s.Margin, r.y - s.Margin, r.width + 2 * s.Margin, r.height + 2 * s.Margin);
            var old = GUI.color;
            GUI.color = fill; GUI.DrawTexture(outer, s.Fill);
            if (glowAlpha > 0.01f) { GUI.color = new Color(glowColor.r, glowColor.g, glowColor.b, glowColor.a * glowAlpha); GUI.DrawTexture(outer, s.Glow); }
            GUI.color = line; GUI.DrawTexture(outer, s.Line);
            GUI.color = old;
        }

        // Text in a given font (null = the default GUI font).
        public static GUIStyle Style(Font font, int size, Color color, TextAnchor anchor = TextAnchor.UpperLeft, bool wrap = false, bool bold = false)
        {
            string key = (font != null ? font.name : "-") + "|" + size + "|" + color + "|" + anchor + "|" + wrap + "|" + bold;
            GUIStyle st;
            if (styles.TryGetValue(key, out st)) return st;
            st = new GUIStyle(GUI.skin.label) { font = font, fontSize = size, alignment = anchor, wordWrap = wrap, richText = false, clipping = TextClipping.Overflow };
            st.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            st.normal.textColor = color; st.padding = new RectOffset(0, 0, 0, 0); st.margin = new RectOffset(0, 0, 0, 0);
            styles[key] = st;
            return st;
        }

        public static void Text(Rect r, string text, Font font, int size, Color color, TextAnchor anchor = TextAnchor.UpperLeft, bool wrap = false, bool bold = false)
        {
            GUI.Label(r, text, Style(font, size, color, anchor, wrap, bold));
        }

        // Text with a soft glow: the text repeated around itself in the glow colour, then on top.
        public static void GlowText(Rect r, string text, Font font, int size, Color color, Color glow, float radius, TextAnchor anchor = TextAnchor.UpperLeft)
        {
            if (Event.current.type == EventType.Repaint)
                for (int ring = 1; ring <= 2; ring++)
                {
                    float rr = radius * ring / 2f;
                    var gc = new Color(glow.r, glow.g, glow.b, glow.a * (ring == 1 ? 0.16f : 0.07f));
                    for (int k = 0; k < 12; k++)
                    {
                        float a = k * Mathf.PI / 6;
                        Text(new Rect(r.x + Mathf.Cos(a) * rr, r.y + Mathf.Sin(a) * rr, r.width, r.height), text, font, size, gc, anchor);
                    }
                }
            Text(r, text, font, size, color, anchor);
        }

        // Width of a one-line text in a font (for layout checks); falls back to an estimate without a font.
        public static float TextWidth(Font font, string text, int size, FontStyle style = FontStyle.Normal)
        {
            if (font == null || string.IsNullOrEmpty(text)) return (text ?? "").Length * size * 0.55f;
            font.RequestCharactersInTexture(text, size, style);
            float w = 0;
            foreach (char c in text) { CharacterInfo ci; if (font.GetCharacterInfo(c, out ci, size, style)) w += ci.advance; }
            return w;
        }

        // Faint scanlines over the whole screen.
        public static void Scanlines(float w, float h, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (scanlines == null)
            {
                scanlines = new Texture2D(1, 4, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
                scanlines.SetPixels(new[] { Color.white, new Color(1, 1, 1, 0), new Color(1, 1, 1, 0), new Color(1, 1, 1, 0.4f) }); scanlines.Apply();
            }
            var old = GUI.color; GUI.color = c;
            float px = 1 / Mathf.Max(0.3f, KsGui.Scale);   // one texture row = one screen pixel
            GUI.DrawTextureWithTexCoords(new Rect(0, 0, w, h), scanlines, new Rect(0, 0, 1, h / (4 * px)));
            GUI.color = old;
        }
    }
}
