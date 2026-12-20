using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
namespace KernelSiege
{
    // The campaign screens' look (Assets/GameData/UI/campaign_ui.json): colours, sizes, timings and every text.
    // Parsed with JsonUtility, then checked: a bad file lists every problem, one per line.
    [Serializable]
    public class CampaignUiFile
    {
        public int format;
        public CampaignUiColors colors;
        public CampaignUiSizes sizes;
        public CampaignUiTimings timings;
        public CampaignUiSelect select;
        public CampaignUiIntel intel;
        public CampaignUiText[] texts;
    }

    // The mission select screen's layout (virtual canvas units, height 1080).
    [Serializable]
    public class CampaignUiSelect
    {
        public float side, titleTop, top, cardWidth, cardHeight, cardGap, thumbWidth, detailsWidth, detailsBottom, rowGap;
        public float backWidth, backHeight, playWidth, playHeight, bottom, hintHeight, starSize, selectedBorder;
    }

    [Serializable]
    public class CampaignUiColors
    {
        public string accent, warning, danger, success, text, muted, dim, glass, glassLight, row, border, header, backdropDim, crystal, locked, cardGlass, hintGlass, silhouette, comingSoon;
    }

    [Serializable]
    public class CampaignUiSizes
    {
        public int minText, body, small, label, title, screenTitle, bigTitle, headerText;
        public float textScale, corner, smallCorner, border, glow, headerHeight, pad, gap, buttonSlant, cardIcon, blurDivisor;
        public int iconPixels;
    }

    // The WAVE INTEL panel between waves (virtual canvas units, height 1080; busyTurns in turns).
    [Serializable]
    public class CampaignUiIntel
    {
        public float panelWidth, mapMinWidth, labelWidth, infoWidth, rowMin, rowMax, iconMax, iconMin, iconGap, gemSize;
        public float cardHeight, cardGap, buttonHeight, gateBadgeHeight;
        public int cardColumns, busyTurns;
    }

    [Serializable]
    public class CampaignUiTimings
    {
        public float panelFade, iconSpinDegreesPerSecond, cloudClearFraction, pausedPulse;
    }

    [Serializable]
    public class CampaignUiText { public string key, text; }

    public sealed class CampaignTheme
    {
        public const string AssetsPath = "Assets/GameData/UI/campaign_ui.json";
        // the smallest text the projector rule allows: 14 screen pixels at 1280x720 (the menu card tag rule)
        public const float ProjectorMinPixelsAt720 = 14f, ProjectorBodyPixelsAt720 = 17.5f;

        public CampaignUiFile File { get; private set; }
        public CampaignUiSizes Sizes { get { return File.sizes; } }
        public CampaignUiTimings Timings { get { return File.timings; } }
        public CampaignUiIntel Intel { get { return File.intel; } }
        public Color Accent, Warning, Danger, Success, Text, Muted, Dim, Glass, GlassLight, Row, Border, Header, BackdropDim, Crystal, Locked, CardGlass, HintGlass, Silhouette, ComingSoon;
        public CampaignUiSelect Select { get { return File.select; } }
        public Font TitleFont, BodyFont, BoldFont;          // Orbitron, Rajdhani SemiBold, Rajdhani Bold (null in pure tests)
        readonly Dictionary<string, string> texts = new Dictionary<string, string>();

        public static CampaignTheme FromAssetsFile() { return FromJson(System.IO.File.ReadAllText(AssetsPath), "campaign_ui.json"); }

        public static CampaignTheme FromJson(string json, string source = "campaign_ui.json")
        {
            CampaignUiFile f;
            try { f = JsonUtility.FromJson<CampaignUiFile>(json); }
            catch (Exception e) { throw new ArgumentException(source + ": not valid JSON (" + e.Message + ")"); }
            if (f == null) throw new ArgumentException(source + ": empty file");
            var errors = new List<string>();
            var t = new CampaignTheme { File = f };
            if (f.format != 1) errors.Add("format must be 1 (found " + f.format + ")");
            if (f.colors == null) errors.Add("colors block is missing");
            else
                foreach (var field in typeof(CampaignUiColors).GetFields())
                {
                    var hex = field.GetValue(f.colors) as string;
                    Color c;
                    if (string.IsNullOrEmpty(hex) || !ColorUtility.TryParseHtmlString(hex, out c)) { errors.Add("colors." + field.Name + " must be #RRGGBB or #RRGGBBAA (found '" + hex + "')"); continue; }
                    var target = typeof(CampaignTheme).GetField(char.ToUpperInvariant(field.Name[0]) + field.Name.Substring(1));
                    if (target != null) target.SetValue(t, c);
                }
            Action<string, float, float, float> range = (name, v, lo, hi) => { if (!(v >= lo && v <= hi)) errors.Add(name + " must be " + lo + " to " + hi + " (found " + v + ")"); };
            var S = f.sizes;
            if (S == null) errors.Add("sizes block is missing");
            else
            {
                foreach (var field in typeof(CampaignUiSizes).GetFields())
                {
                    float v = Convert.ToSingle(field.GetValue(S));
                    if (field.Name == "textScale") range("sizes.textScale", v, 1, 2);
                    else if (field.Name == "iconPixels") range("sizes.iconPixels", v, 64, 1024);
                    else if (field.Name == "blurDivisor") range("sizes.blurDivisor", v, 2, 32);
                    else range("sizes." + field.Name, v, 1, 200);
                }
                // projector rule: every text at least 14 px at 1280x720, body text at least 17.5 px
                if (S.minText * 720f / 1080f < ProjectorMinPixelsAt720) errors.Add("sizes.minText " + S.minText + " is below the projector rule (" + ProjectorMinPixelsAt720 + " px at 1280x720 = " + Mathf.CeilToInt(ProjectorMinPixelsAt720 * 1.5f) + ")");
                if (S.body * 720f / 1080f < ProjectorBodyPixelsAt720) errors.Add("sizes.body " + S.body + " is below the projector rule (" + ProjectorBodyPixelsAt720 + " px at 1280x720)");
                foreach (var n in new[] { "small", "label", "title", "screenTitle", "bigTitle", "headerText" })
                    if (Convert.ToSingle(typeof(CampaignUiSizes).GetField(n).GetValue(S)) < S.minText) errors.Add("sizes." + n + " is smaller than sizes.minText");
            }
            var T = f.timings;
            if (T == null) errors.Add("timings block is missing");
            else
            {
                range("timings.panelFade", T.panelFade, 0, 3); range("timings.iconSpinDegreesPerSecond", T.iconSpinDegreesPerSecond, 0, 360);
                range("timings.cloudClearFraction", T.cloudClearFraction, 0.5f, 1); range("timings.pausedPulse", T.pausedPulse, 0, 10);
            }
            if (f.select == null) errors.Add("select block is missing");
            else
                foreach (var field in typeof(CampaignUiSelect).GetFields())
                {
                    float v = Convert.ToSingle(field.GetValue(f.select));
                    if (field.Name == "selectedBorder") range("select.selectedBorder", v, 1, 8);
                    else range("select." + field.Name, v, 1, 1200);
                }
            if (f.intel == null) errors.Add("intel block is missing");
            else
            {
                var I = f.intel;
                foreach (var field in typeof(CampaignUiIntel).GetFields())
                {
                    float v = Convert.ToSingle(field.GetValue(I));
                    if (field.Name == "cardColumns") range("intel.cardColumns", v, 1, 3);
                    else if (field.Name == "busyTurns") range("intel.busyTurns", v, 1, 10);
                    else range("intel." + field.Name, v, 1, 1600);
                }
                if (!(I.iconMin <= I.iconMax)) errors.Add("intel.iconMin must not be above intel.iconMax");
                if (!(I.rowMin <= I.rowMax)) errors.Add("intel.rowMin must not be above intel.rowMax");
            }
            if (f.colors != null && t.CardGlass.a >= t.Glass.a) errors.Add("colors.cardGlass must be more see-through than colors.glass (the scene shows through the mission cards)");
            if (f.texts == null || f.texts.Length == 0) errors.Add("texts: none");
            else
                foreach (var x in f.texts)
                {
                    if (x == null || string.IsNullOrWhiteSpace(x.key)) { errors.Add("texts: an entry has no key"); continue; }
                    if (x.text == null) { errors.Add("texts." + x.key + " has no text"); continue; }
                    if (t.texts.ContainsKey(x.key)) errors.Add("texts." + x.key + " is listed twice");
                    else t.texts[x.key] = x.text;
                }
            if (errors.Count > 0) throw new ArgumentException(source + " has problems:\n" + string.Join("\n", errors));
            return t;
        }

        public bool Has(string key) { return texts.ContainsKey(key); }
        public IEnumerable<string> Keys { get { return texts.Keys; } }

        // A text by key; {0}, {1}... are filled from the arguments. A missing key shows itself, so it is easy to spot.
        public string T(string key, params object[] args)
        {
            string s;
            if (!texts.TryGetValue(key, out s)) return "#" + key;
            return args == null || args.Length == 0 ? s : string.Format(System.Globalization.CultureInfo.InvariantCulture, s, args);
        }

        // Size of a legacy KsGui text drawn under the theme: Rajdhani reads smaller than the default font, so small
        // sizes grow by textScale; nothing goes below the projector minimum.
        public int TextSize(int size)
        {
            float s = size < 24 ? size * Sizes.textScale : size;
            return Mathf.Max(Sizes.minText, Mathf.RoundToInt(s));
        }

        // Keys used in code as T("..."): the self tests check each one exists in the file.
        public static readonly Regex KeyUse = new Regex("\\bT\\(\\s*\"([A-Za-z0-9_.]+)\"");
    }
}
