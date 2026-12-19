using UnityEngine;
namespace KernelSiege
{
    // Where the briefing's pieces go on the virtual canvas (height 1080, width follows the screen aspect):
    //   header bar: mission title, stage timeline, Menu
    //   three panels: incoming processes (one card per enemy type) | Crystal Tower | your CPUs (one card per tower)
    //   bottom: key hints, Deploy towers
    // Pure rectangle math, so the self tests can check it at 1920x1080 and 1280x720.
    public sealed class BriefingLayout
    {
        public const float TopBar = 94, Side = 40, Gap = 28, BottomBar = 120;
        public float W, H;
        public Rect Title, StageNow, StageArrow, StageNext, Menu;
        public Rect Enemies, Crystal, Towers, Deploy, Hint;
        public Rect[] EnemyCards = new Rect[0], TowerCards = new Rect[0];
        public Rect CrystalIcon, CrystalCount, CrystalLine, StarRows;

        public static BriefingLayout Compute(float W, float H, int enemyTypes, int towerTypes, CampaignUiSizes S)
        {
            var L = new BriefingLayout { W = W, H = H };
            L.Menu = new Rect(W - 24 - 150, 24, 150, 48);
            float nextW = 470, nowW = 330, arrow = 64;
            L.StageNext = new Rect(L.Menu.x - 30 - nextW, 22, nextW, 52);
            L.StageArrow = new Rect(L.StageNext.x - arrow, 22, arrow, 52);
            L.StageNow = new Rect(L.StageArrow.x - nowW, 22, nowW, 52);
            L.Title = new Rect(28, 8, L.StageNow.x - 28 - 24, 78);

            float top = TopBar + 26, bottom = H - BottomBar, avail = W - 2 * Side - 2 * Gap;
            float ew = Mathf.Round(avail * 0.45f), cw = Mathf.Round(avail * 0.26f), tw = avail - ew - cw;
            L.Enemies = new Rect(Side, top, ew, bottom - top);
            L.Crystal = new Rect(L.Enemies.xMax + Gap, top, cw, bottom - top);
            L.Towers = new Rect(L.Crystal.xMax + Gap, top, tw, bottom - top);
            L.Deploy = new Rect(W - Side - 400, H - 96, 400, 66);
            L.Hint = new Rect(Side, H - 96, L.Deploy.x - Side - 30, 66);

            float inTop = top + S.headerHeight + 16, inBottom = bottom - 18, gap = 12;
            int n = Mathf.Max(1, enemyTypes);
            float ch = Mathf.Min(176, (inBottom - inTop - (n - 1) * gap) / n);
            L.EnemyCards = new Rect[enemyTypes];
            for (int i = 0; i < enemyTypes; i++) L.EnemyCards[i] = new Rect(L.Enemies.x + 18, inTop + i * (ch + gap), L.Enemies.width - 36, ch);

            int m = Mathf.Max(1, towerTypes);
            float th = (inBottom - inTop - (m - 1) * gap) / m;
            L.TowerCards = new Rect[towerTypes];
            for (int i = 0; i < towerTypes; i++) L.TowerCards[i] = new Rect(L.Towers.x + 18, inTop + i * (th + gap), L.Towers.width - 36, th);

            float icon = Mathf.Min(L.Crystal.width - 80, (inBottom - inTop) * 0.36f);
            L.CrystalIcon = new Rect(L.Crystal.center.x - icon / 2, inTop, icon, icon);
            L.CrystalCount = new Rect(L.Crystal.x + 18, L.CrystalIcon.yMax + 6, L.Crystal.width - 36, S.title * 1.5f);
            L.CrystalLine = new Rect(L.Crystal.x + 26, L.CrystalCount.yMax + 4, L.Crystal.width - 52, S.body * 2.6f);
            L.StarRows = new Rect(L.Crystal.x + 26, L.CrystalLine.yMax + 10, L.Crystal.width - 52, inBottom - L.CrystalLine.yMax - 10);
            return L;
        }

        // Inside an enemy card: model icon (square, left), name, one line, count (right), HP and speed bars.
        public struct EnemyParts { public Rect Icon, Name, Line, Count, HpLabel, HpBar, HpValue, SpeedLabel, SpeedBar, SpeedValue, Gems; }

        public static EnemyParts PartsOf(Rect r, CampaignUiSizes S)
        {
            var p = new EnemyParts();
            float pad = 12, icon = r.height - 2 * pad;
            p.Icon = new Rect(r.x + pad, r.y + pad, icon, icon);
            float x = p.Icon.xMax + 20, right = r.xMax - 22;
            p.Count = new Rect(right - 110, r.y + 10, 110, S.bigTitle * 1.2f);
            p.Name = new Rect(x, r.y + 10, p.Count.x - x - 10, S.title * 1.3f);
            p.Gems = new Rect(p.Count.x - 90, r.y + 18, 84, 24);
            p.Line = new Rect(x, p.Name.yMax, right - x, S.body * 1.3f);
            float by = r.yMax - 14 - S.label * 1.2f, bh = S.label * 1.2f, half = (right - x) / 2;
            p.HpLabel = new Rect(x, by, 46, bh);
            p.HpBar = new Rect(x + 50, by + bh / 2 - 5, half - 50 - 58, 10);
            p.HpValue = new Rect(p.HpBar.xMax + 8, by, 50, bh);
            p.SpeedLabel = new Rect(x + half + 6, by, 80, bh);
            p.SpeedBar = new Rect(p.SpeedLabel.xMax, by + bh / 2 - 5, half - 86 - 80, 10);
            p.SpeedValue = new Rect(p.SpeedBar.xMax + 8, by, 80, bh);
            return p;
        }

        // Inside a tower card: model icon (top), name and algorithm tag, the rule (wrapped), the lock line.
        // Cards too short for that (4 or 5 tower types) are Compact: model on the left, name, tag and rule beside it,
        // the lock text over the lower half of the model.
        public struct TowerParts { public Rect Icon, Name, Tag, Line, Lock; public bool Compact; }

        // the height a tall (model on top) tower card needs
        public static float TallTowerCard(CampaignUiSizes S) { return 24 + S.title * 1.4f + S.body * 4f + 16 + 80; }

        public static TowerParts TowerPartsOf(Rect r, CampaignUiSizes S)
        {
            var p = new TowerParts();
            if (r.height < TallTowerCard(S))
            {
                p.Compact = true;
                float s = Mathf.Min(r.height - 20, 116), right = r.xMax - 18;
                p.Icon = new Rect(r.x + 10, r.center.y - s / 2, s, s);
                float x = p.Icon.xMax + 14;
                p.Tag = new Rect(right - 96, r.y + 10, 96, S.title * 1.2f);
                p.Name = new Rect(x, r.y + 8, p.Tag.x - 8 - x, S.title * 1.3f);
                p.Line = new Rect(x, p.Name.yMax + 4, right - x, r.yMax - 8 - p.Name.yMax - 4);
                float lockH = Mathf.Max(p.Icon.height * 0.5f, S.label * 2.4f);   // two lines of the short lock text
                p.Lock = new Rect(p.Icon.x - 6, p.Icon.yMax - lockH, p.Icon.width + 12, lockH);
                return p;
            }
            float lineH = S.body * 4f, nameH = S.title * 1.4f;
            float icon = Mathf.Max(60, r.height - 24 - nameH - lineH - 16);
            p.Icon = new Rect(r.center.x - icon / 2, r.y + 12, icon, icon);
            p.Tag = new Rect(r.xMax - 22 - 96, p.Icon.yMax + 8, 96, S.title * 1.2f);
            p.Name = new Rect(r.x + 22, p.Icon.yMax + 4, p.Tag.x - r.x - 30, nameH);
            p.Line = new Rect(r.x + 22, p.Name.yMax + 2, r.width - 44, lineH);
            p.Lock = new Rect(r.x + 22, p.Icon.y + p.Icon.height * 0.62f, r.width - 44, S.label * 1.4f);
            return p;
        }
    }
}
