using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege
{
    // Where every stage HUD panel goes on the virtual canvas (height 1080, width follows the screen aspect).
    // Pure rectangle math, so the self tests can check that nothing overlaps at 1920x1080 and 1280x720.
    //   top bar (title, enemies left, crystals, clock, playback controls) | toasts top centre
    //   ready queue (left, when a tower is selected) | enemy bar (right)
    //   tower cards (bottom) above the collapsible Gantt chart (bottom edge)
    public sealed class CampaignHudLayout
    {
        public const float TopBar = 94, Margin = 12, Gap = 10;
        public const float SideWidth = 262, QueueWidth = 420, CardHeight = 122, CardMaxWidth = 380;
        public const float GanttHeader = 34, GanttRow = 24, GanttAxis = 20, GanttLabel = 176, CellWidth = 26;
        public const float ToastHeight = 46, ToastGap = 6, ToastMaxWidth = 680;
        public const int MaxToasts = 3;

        public float W, H;
        public bool Hidden, GanttOpen, QueueOpen;
        // top bar items
        public Rect Bar, Title, EnemiesLeft, Crystals, Clock, Play, Step, Anim, Menu;
        public Rect[] Speeds = new Rect[3];
        // panels (zero-size when not shown)
        public Rect EnemyBar, Queue, CardRow, Gantt, Toasts, Hint;
        public Rect[] Cards = new Rect[0];
        public Rect GanttCells;            // the block area of the Gantt (rows only)
        public int GanttVisibleTurns;

        public static CampaignHudLayout Compute(float W, float H, int towers, bool ganttOpen, bool hidden, bool queueOpen)
        {
            var L = new CampaignHudLayout { W = W, H = H, Hidden = hidden, GanttOpen = ganttOpen, QueueOpen = queueOpen && !hidden };
            L.Bar = new Rect(0, 0, W, TopBar);
            // top bar, right to left: menu, animation, speeds, step, play | clock, crystals, enemies left | title
            float y = 24, bh = 46, x = W - 24 - 110;
            L.Menu = new Rect(x, y, 110, bh);
            x -= 12 + 214; L.Anim = new Rect(x, y, 214, bh);
            x -= 12 + 3 * 58 + 2 * 6;
            for (int i = 0; i < 3; i++) L.Speeds[i] = new Rect(x + i * 64, y, 58, bh);
            x -= 10 + 96; L.Step = new Rect(x, y, 96, bh);
            x -= 8 + 112; L.Play = new Rect(x, y, 112, bh);
            x -= 26 + 132; L.Clock = new Rect(x, 10, 132, 74);
            x -= 20 + 276; L.Crystals = new Rect(x, 10, 276, 74);
            x -= 20 + 150; L.EnemiesLeft = new Rect(x, 10, 150, 74);
            L.Title = new Rect(24, 10, Mathf.Max(120, x - 20 - 24), 74);

            float top = TopBar + Gap;
            if (hidden)
            {
                L.Hint = new Rect(Margin, H - 36, 420, 26);
                L.Toasts = ToastRect(L, top, Margin, Margin);
                return L;
            }
            // bottom: Gantt at the edge, cards above it
            int n = Mathf.Max(1, towers);
            float gh = GanttHeader + (ganttOpen ? n * GanttRow + GanttAxis + 6 : 0);
            L.Gantt = new Rect(Margin, H - Margin - gh, W - 2 * Margin, gh);
            if (ganttOpen)
            {
                L.GanttCells = new Rect(L.Gantt.x + GanttLabel, L.Gantt.y + GanttHeader, L.Gantt.width - GanttLabel - 10, n * GanttRow);
                L.GanttVisibleTurns = Mathf.Max(1, Mathf.FloorToInt(L.GanttCells.width / CellWidth));
            }
            float cy = L.Gantt.y - Gap - CardHeight;
            float cw = Mathf.Min(CardMaxWidth, (W - 2 * Margin - (towers - 1) * Gap) / Mathf.Max(1, towers));
            L.Cards = new Rect[Mathf.Max(0, towers)];
            for (int i = 0; i < towers; i++) L.Cards[i] = new Rect(Margin + i * (cw + Gap), cy, cw, CardHeight);
            L.CardRow = towers > 0 ? new Rect(Margin, cy, towers * cw + (towers - 1) * Gap, CardHeight) : new Rect(Margin, cy, 0, 0);
            // sides: enemy bar right, ready queue left (between the top bar and the cards)
            float sideBottom = cy - Gap;
            L.EnemyBar = new Rect(W - Margin - SideWidth, top, SideWidth, Mathf.Min(520, sideBottom - top));
            if (L.QueueOpen) L.Queue = new Rect(Margin, top, QueueWidth, sideBottom - top);
            L.Toasts = ToastRect(L, top, L.QueueOpen ? L.Queue.xMax + Gap : Margin, SideWidth + Margin + Gap);
            return L;
        }

        static Rect ToastRect(CampaignHudLayout L, float top, float left, float right)
        {
            // centred; never under the side panels
            float room = Mathf.Min(L.W - 2 * Mathf.Max(left, right), ToastMaxWidth);
            float w = Mathf.Max(200, room);
            return new Rect((L.W - w) / 2, top, w, MaxToasts * (ToastHeight + ToastGap) - ToastGap);
        }

        // How far the bottom HUD reaches up from the bottom edge (the map is framed above it).
        public float BottomHeight { get { return Hidden ? 8 : H - CardRow.y; } }
        public float RightWidth { get { return Hidden ? 0 : W - EnemyBar.x; } }

        // The panels drawn this frame (the top bar included).
        public IEnumerable<Rect> Panels()
        {
            yield return Bar;
            if (Hidden) { yield return Hint; yield break; }
            yield return EnemyBar;
            foreach (var c in Cards) yield return c;
            yield return Gantt;
            if (QueueOpen) yield return Queue;
        }

        // True when the point (virtual canvas) is over a HUD panel: the map ignores clicks, drags and the wheel there.
        public bool Blocks(Vector2 p)
        {
            foreach (var r in Panels()) if (r.Contains(p)) return true;
            return false;
        }

        // The stage-complete panel, centred on the map area.
        public static Rect StagePanel(float W, float H) { return new Rect(W / 2 - 360, H / 2 - 190, 720, 360); }
    }
}
