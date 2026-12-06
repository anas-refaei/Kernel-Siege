using UnityEngine;
namespace KernelSiege
{
    // Where the mission select screen's pieces go on the virtual canvas (height 1080, width follows the aspect):
    //   top left: "DEFENSE CAMPAIGN" and the screen title
    //   left: one glass card per mission (thumbnail, number, name, one line, best result or status)
    //   right: the details panel of the selected mission
    //   bottom: Back, the key hint on its glass strip, PLAY MISSION
    // The middle stays open: that is where the key-art scene's towers fire at the Boss.
    // Pure rectangle math (numbers from campaign_ui.json "select"), so the self tests check it at 1920x1080 and 1280x720.
    public sealed class MissionSelectLayout
    {
        public float W, H;
        public Rect Campaign, Title, Details, DetailsName, DetailsBody, Back, Play, HintArea;
        public Rect[] Cards = new Rect[0];

        public static MissionSelectLayout Compute(float W, float H, int missions, CampaignUiSizes S, CampaignUiSelect L)
        {
            var o = new MissionSelectLayout { W = W, H = H };
            o.Campaign = new Rect(L.side, L.titleTop, L.cardWidth, S.label * 1.4f);
            o.Title = new Rect(L.side, o.Campaign.yMax, L.cardWidth, S.bigTitle * 1.5f);
            o.Cards = new Rect[missions];
            for (int i = 0; i < missions; i++) o.Cards[i] = new Rect(L.side, L.top + i * (L.cardHeight + L.cardGap), L.cardWidth, L.cardHeight);
            o.Details = new Rect(W - L.side - L.detailsWidth, L.top, L.detailsWidth, H - L.detailsBottom - L.top);
            o.DetailsName = new Rect(o.Details.x + 26, o.Details.y + S.headerHeight + 10, o.Details.width - 52, S.bigTitle * 1.35f);
            o.DetailsBody = new Rect(o.Details.x + 26, o.DetailsName.yMax + 8, o.Details.width - 52, o.Details.yMax - 18 - o.DetailsName.yMax - 8);
            o.Back = new Rect(L.side, H - L.bottom - L.backHeight, L.backWidth, L.backHeight);
            o.Play = new Rect(W - L.side - L.playWidth, H - L.bottom - L.playHeight, L.playWidth, L.playHeight);
            float hx = o.Back.xMax + 24;
            o.HintArea = new Rect(hx, o.Back.center.y - L.hintHeight / 2, o.Play.x - 24 - hx, L.hintHeight);
            return o;
        }

        // Inside a mission card: the thumbnail (left), the number and its status tag, the name, one line, the best result.
        public struct CardParts { public Rect Thumb, Number, Tag, Name, Line, Best; }

        public static CardParts PartsOf(Rect r, CampaignUiSizes S, CampaignUiSelect L)
        {
            var p = new CardParts();
            p.Thumb = new Rect(r.x + 18, r.y + 18, L.thumbWidth, r.height - 36);
            float x = p.Thumb.xMax + 24, w = r.xMax - 24 - x;
            p.Tag = new Rect(r.xMax - 24 - 172, r.y + 14, 172, S.label * 1.3f);
            p.Number = new Rect(x, r.y + 14, p.Tag.x - 10 - x, S.label * 1.3f);
            p.Name = new Rect(x, p.Number.yMax + 2, w, S.title * 1.5f);
            p.Line = new Rect(x, p.Name.yMax + 4, w, S.body * 1.35f);
            p.Best = new Rect(x, r.yMax - 16 - S.label * 1.4f, w, S.label * 1.4f);
            return p;
        }
    }
}
