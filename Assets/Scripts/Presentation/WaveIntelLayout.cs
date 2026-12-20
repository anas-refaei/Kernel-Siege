using System;
using UnityEngine;
namespace KernelSiege
{
    // Where the WAVE INTEL panel's parts go on the virtual canvas (height 1080). The panel takes the left part of the
    // screen (header, one row per road, totals, enemy cards); the right part shows the map with the gates, then
    // "what changed", the key hint and the PLAN CHANGES button. Pure layout: the drawing and the layout tests share it.
    public sealed class WaveIntelLayout
    {
        public const float TopBar = 94;

        public struct RoadRow
        {
            public Rect Row, Name, Length, Spawns, Timeline, Axis, Info, Counts, Risk, Arrival;
        }

        public Rect Panel, Title, Workload, Hint, Roads, Totals, Legend, ChangedBox, ChangedTitle, Changed, MapArea, MapFocus, KeyHint, Plan;
        public RoadRow[] Rows = new RoadRow[0];
        public Rect[] Cards = new Rect[0];
        public bool Fits;      // false: even the smallest rows do not fit (the tests catch it)

        public static WaveIntelLayout Compute(float W, float H, int roads, int types, CampaignUiSizes S, CampaignUiIntel I)
        {
            var L = new WaveIntelLayout();
            float pad = S.pad, gap = 12;
            float panelW = Mathf.Min(I.panelWidth, W - 60 - 20 - I.mapMinWidth);
            L.Panel = new Rect(30, TopBar + 16, panelW, H - TopBar - 16 - 20);
            L.MapArea = Rect.MinMaxRect(L.Panel.xMax + 20, L.Panel.y, W - 30, L.Panel.yMax);
            float x = L.Panel.x + pad, w = L.Panel.width - 2 * pad, y = L.Panel.y + pad;

            // header: wave name, workload (one line, shrunk to fit), hint
            L.Title = new Rect(x, y, w, S.title * 1.4f); y = L.Title.yMax + 4;
            L.Workload = new Rect(x, y, w, S.body * 1.25f); y = L.Workload.yMax + 3;
            L.Hint = new Rect(x, y, w, S.label * 1.3f); y = L.Hint.yMax + gap;

            // bottom up: enemy cards, totals
            float bottom = L.Panel.yMax - pad;
            int cols = Mathf.Max(1, I.cardColumns), cardRows = (types + cols - 1) / cols;
            float legendH = cardRows * I.cardHeight + Mathf.Max(0, cardRows - 1) * I.cardGap;
            L.Legend = new Rect(x, bottom - legendH, w, legendH);
            L.Cards = new Rect[types];
            float cw = (w - (cols - 1) * I.cardGap) / cols;
            for (int i = 0; i < types; i++)
                L.Cards[i] = new Rect(x + (i % cols) * (cw + I.cardGap), L.Legend.y + (i / cols) * (I.cardHeight + I.cardGap), cw, I.cardHeight);
            L.Totals = new Rect(x, L.Legend.y - gap - S.label * 1.3f, w, S.label * 1.3f);

            // the road rows share what is left
            L.Roads = Rect.MinMaxRect(x, y, x + w, L.Totals.y - gap);
            int n = Mathf.Max(1, roads);
            float rowGap = 8, rowH = Mathf.Min(I.rowMax, (L.Roads.height - (n - 1) * rowGap) / n);
            L.Fits = rowH >= I.rowMin;
            L.Rows = new RoadRow[roads];
            float axisH = S.minText * 1.25f;
            for (int i = 0; i < roads; i++)
            {
                var R = new RoadRow { Row = new Rect(x, y + i * (rowH + rowGap), w, rowH) };
                float rx = R.Row.x + 14, ry = R.Row.y + 6, rh = R.Row.height - 12;
                R.Name = new Rect(rx, ry, I.labelWidth - 14, S.bigTitle * 1.1f);
                R.Length = new Rect(rx, R.Name.yMax + 1, I.labelWidth - 14, S.small * 1.25f);
                R.Spawns = new Rect(rx, R.Length.yMax + 1, I.labelWidth - 14, S.small * 1.25f);
                R.Info = new Rect(R.Row.xMax - 12 - I.infoWidth, ry, I.infoWidth, rh);
                float tx = R.Row.x + I.labelWidth + 10, tw = R.Info.x - 16 - tx;
                R.Timeline = new Rect(tx, ry, tw, rh - axisH - 2);
                R.Axis = new Rect(tx, R.Timeline.yMax + 2, tw, axisH);
                float line = Mathf.Min(S.label * 1.3f, (rh - 2) / 3);
                R.Counts = new Rect(R.Info.x, ry, I.infoWidth, line);
                R.Risk = new Rect(R.Info.x, R.Counts.yMax + 1, I.infoWidth, line);
                R.Arrival = new Rect(R.Info.x, R.Risk.yMax + 1, I.infoWidth, line);
                L.Rows[i] = R;
            }

            // right: the map, then what changed (a small panel), the key hint and the button at the bottom
            float bw = L.MapArea.width;
            L.Plan = new Rect(L.MapArea.x, L.MapArea.yMax - I.buttonHeight, bw, I.buttonHeight);
            L.KeyHint = new Rect(L.MapArea.x, L.Plan.y - 8 - S.small * 1.3f, bw, S.small * 1.3f);
            float changedH = S.label * 1.3f + 2 * S.label * 1.2f + 2 * 14;
            L.ChangedBox = new Rect(L.MapArea.x, L.KeyHint.y - 10 - changedH, bw, changedH);
            L.ChangedTitle = new Rect(L.ChangedBox.x + 18, L.ChangedBox.y + 14, bw - 36, S.label * 1.3f);
            L.Changed = new Rect(L.ChangedBox.x + 18, L.ChangedTitle.yMax, bw - 36, 2 * S.label * 1.2f);
            L.MapFocus = Rect.MinMaxRect(L.MapArea.x, L.MapArea.y + I.gateBadgeHeight + 8, L.MapArea.xMax, L.ChangedBox.y - 8);
            return L;
        }

        // The size a text gets in a box: the largest from max down to min whose word-wrapped lines fit.
        public static int Fit(Font font, string text, Rect box, int max, int min) { return KsTheme.FitWrapped(font, text, box.width, box.height, max, min); }
    }
}
