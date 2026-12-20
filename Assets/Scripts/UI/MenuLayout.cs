using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege
{
    // Where the main menu's pieces go on the virtual canvas (height 1080, width follows the screen aspect).
    // Pure rectangle math from the menu data file, so the self tests can check it at 1920x1080 and 1280x720.
    public sealed class MenuLayout
    {
        public float W, H;
        public Rect Logo, Subtitle, Algorithms, StatusBar, Preview, Caption, Screen;
        public Rect[] Cards;          // one per card in the data file (locked cards are the short ones)
        public Rect[] Buttons;        // Settings, About, Quit
        public Rect Column;           // the left column (cards side)

        public static MenuLayout Compute(float W, float H, MenuData data)
        {
            var L = data.Layout;
            var m = new MenuLayout { W = W, H = H };
            float x = L.left;
            m.Column = new Rect(0, 0, L.left + L.columnWidth, H);
            m.Logo = new Rect(x, L.logoY, L.columnWidth, L.logoSize * 1.3f);
            m.Subtitle = new Rect(x + 4, m.Logo.yMax + 2, L.columnWidth - 4, L.subtitleSize * 1.3f);
            m.Algorithms = new Rect(x + 4, m.Subtitle.yMax + 4, L.columnWidth - 4, L.algorithmsSize * 1.3f);
            float y = L.cardsY;
            var cards = new List<Rect>();
            foreach (var c in data.Cards)
            {
                float h = c.mode == "locked" ? L.lockedHeight : L.cardHeight;
                cards.Add(new Rect(x, y, L.cardWidth, h));
                y += h + L.cardGap;
            }
            m.Cards = cards.ToArray();
            y += 4;
            m.Buttons = new Rect[3];
            for (int i = 0; i < 3; i++) m.Buttons[i] = new Rect(x + i * (L.buttonWidth + L.buttonGap), y, L.buttonWidth, L.buttonHeight);
            m.StatusBar = new Rect(0, H - L.statusBarHeight, W, L.statusBarHeight);
            float px = W * L.previewLeft;
            m.Preview = new Rect(px, 30, W - px - 30, m.StatusBar.y - 60);
            m.Caption = new Rect(W - 900, m.StatusBar.y - 50, 870, 34);
            // Settings / About: the left column from the first card down to the buttons
            m.Screen = new Rect(x, L.cardsY, L.cardWidth, m.Buttons[0].yMax - L.cardsY);
            return m;
        }

        // The inside of a (non-locked) card: PID label, big number, title, description, tag row and thumbnail.
        public struct CardParts { public Rect Pid, Number, Title, Line, Thumb; public float TagY; }

        public static CardParts PartsOf(Rect r, MenuLayoutData D)
        {
            var p = new CardParts();
            p.Pid = new Rect(r.x + 26, r.y + 12, 120, 24);
            p.Number = new Rect(r.x + 22, r.y + 36, 90, D.numberSize * 1.3f);
            float tx = r.x + 112;
            p.Thumb = new Rect(r.xMax - D.cardSlant - 22 - D.thumbWidth, r.y + (r.height - D.thumbHeight) / 2, D.thumbWidth, D.thumbHeight);
            float tw = p.Thumb.x - 18 - tx;
            p.Title = new Rect(tx, r.y + 14, tw, D.titleSize * 1.45f);
            p.Line = new Rect(tx + 2, p.Title.yMax + 2, tw, D.lineSize * 2.5f);
            p.TagY = r.yMax - 50;
            return p;
        }

        // Card index under a point (virtual canvas), -1 = none.
        public int CardAt(Vector2 p, float[] slide)
        {
            for (int i = 0; i < Cards.Length; i++)
            {
                var r = Cards[i];
                if (slide != null && i < slide.Length) r.x += slide[i];
                if (r.Contains(p)) return i;
            }
            return -1;
        }

        // The map/board region on the right (viewport fractions, y up) for the 3D background.
        public Rect FocusFraction()
        {
            return Rect.MinMaxRect(Preview.x / W, (H - Preview.yMax) / H, Preview.xMax / W, (H - Preview.y) / H);
        }
    }
}
