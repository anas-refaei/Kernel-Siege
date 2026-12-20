using System.Collections.Generic;
using UnityEngine;

namespace KernelSiege
{
    // "NEW WEAPON UNLOCKED": the first time a tower type with an introduction (campaign_ui.json keys
    // intro.<Algorithm>.what / .when / .wisely) unlocks in a mission, a card presents it before the changes panel:
    // what it does, when to use it and its catch. Used for the Warden (Preemptive Priority, new in Mission 3) and the
    // Carousel (Round Robin, first time in the campaign). Shown once per mission per session.
    public partial class KernelSiegeGame
    {
        readonly List<SchedulingAlgorithm> weaponIntros = new List<SchedulingAlgorithm>();
        readonly HashSet<string> weaponIntrosSeen = new HashSet<string>();
        float weaponIntroStart;

        public static bool HasWeaponIntro(CampaignTheme th, SchedulingAlgorithm a) { return th.Has("intro." + a + ".what"); }

        // Called when the changes panel opens.
        void QueueWeaponIntros()
        {
            weaponIntros.Clear();
            foreach (var t in NewlyUnlocked())
                if (HasWeaponIntro(campaignTheme, t.Algorithm) && weaponIntrosSeen.Add(campaignMission.Id + "/" + t.Algorithm)) weaponIntros.Add(t.Algorithm);
            if (weaponIntros.Count > 0) StartWeaponIntro();
        }

        bool WeaponIntroOpen { get { return campaignPhase == CampaignPhase.Change && weaponIntros.Count > 0; } }

        void StartWeaponIntro() { weaponIntroStart = Time.unscaledTime; KsAudio.Sfx("unlock"); }

        void NextWeaponIntro()
        {
            if (weaponIntros.Count > 0) weaponIntros.RemoveAt(0);
            if (weaponIntros.Count > 0) StartWeaponIntro(); else KsAudio.Sfx("ui.click");
        }

        // ------------------------------------------------------------------ layout (pure, tested)
        public struct WeaponIntroLayout { public Rect Panel, Glow, Icon, Name, Tag, Kicker, Subtitle, Ok, Hint; public Rect[] Labels, Texts; }

        public static WeaponIntroLayout WeaponIntroAt(float W, float H, CampaignUiSizes S)
        {
            var L = new WeaponIntroLayout();
            float pw = Mathf.Min(1180, W - 120), ph = Mathf.Min(660, H - 160);
            L.Panel = new Rect(W / 2 - pw / 2, H / 2 - ph / 2, pw, ph);
            float left = 400, icon = Mathf.Min(300, ph - 250);
            L.Glow = new Rect(L.Panel.x + left / 2 - icon / 2 - 14, L.Panel.y + 50, icon + 28, icon + 28);
            L.Icon = new Rect(L.Glow.x + 14, L.Glow.y + 14, icon, icon);
            L.Name = new Rect(L.Panel.x + 30, L.Glow.yMax + 18, left - 60, S.bigTitle * 1.3f);
            L.Tag = new Rect(L.Panel.x + left / 2 - 60, L.Name.yMax + 8, 120, S.title * 1.2f);
            float x = L.Panel.x + left, w = L.Panel.xMax - 40 - x;
            L.Kicker = new Rect(x, L.Panel.y + 34, w, S.screenTitle * 1.4f);
            L.Subtitle = new Rect(x, L.Kicker.yMax + 2, w, S.label * 1.4f);
            L.Ok = new Rect(L.Panel.xMax - 40 - 280, L.Panel.yMax - 30 - 64, 280, 64);
            L.Hint = new Rect(x, L.Ok.y, L.Ok.x - 20 - x, L.Ok.height);
            float top = L.Subtitle.yMax + 20, bottom = L.Ok.y - 20, block = (bottom - top) / 3;
            L.Labels = new Rect[3]; L.Texts = new Rect[3];
            for (int i = 0; i < 3; i++)
            {
                float y = top + i * block;
                L.Labels[i] = new Rect(x, y, w, S.label * 1.3f);
                L.Texts[i] = new Rect(x, L.Labels[i].yMax + 2, w, block - S.label * 1.3f - 12);
            }
            return L;
        }

        public static readonly string[] WeaponIntroParts = { "what", "when", "wisely" };

        // ------------------------------------------------------------------ drawing
        void DrawWeaponIntro()
        {
            var th = campaignTheme; var S = th.Sizes; var m = campaignMission;
            var a = weaponIntros[0]; var tt = m.TowerType(a);
            Color c = KsColors.Tower(a);
            float W = KsGui.W, H = KsGui.H;
            var L = WeaponIntroAt(W, H, S);
            float t = Time.unscaledTime - weaponIntroStart;

            KsGui.Dim(Mathf.Clamp01(t / 0.25f) * 0.7f);
            // pop in: overshoot scale (ease out back) and fade
            float k = Mathf.Clamp01(t / 0.45f), back = 1 + 2.2f * Mathf.Pow(k - 1, 3) + 1.2f * Mathf.Pow(k - 1, 2);
            float scale = Mathf.Lerp(0.82f, 1, back);
            var oldMatrix = GUI.matrix; var oldColor = GUI.color;
            var pivot = new Vector3(L.Panel.center.x, L.Panel.center.y, 0);
            GUI.matrix = oldMatrix * Matrix4x4.TRS(pivot, Quaternion.identity, new Vector3(scale, scale, 1)) * Matrix4x4.TRS(-pivot, Quaternion.identity, Vector3.one);
            GUI.color = new Color(1, 1, 1, Mathf.Clamp01(t / 0.3f));

            KsTheme.Panel(L.Panel, c, 0.6f + 0.25f * Mathf.Sin(t * 3), null, th.Glass, false);
            // the model on a pulsing glow plate
            float pulse = 0.5f + 0.5f * Mathf.Sin(t * 4);
            KsTheme.Panel(L.Glow, c, 0.5f + 0.5f * pulse, null, new Color(c.r * 0.18f, c.g * 0.18f, c.b * 0.18f, 0.9f), true);
            DrawIcon(L.Icon, TowerIconTex(a), Color.white);
            string name = tt.Name.ToUpperInvariant();
            int nsize = S.bigTitle;
            while (nsize > S.title && KsTheme.TitleWidth(th, name, nsize) > L.Name.width) nsize--;
            KsTheme.Title(L.Name, name, nsize, c, TextAnchor.MiddleCenter);
            KsTheme.Tag(L.Tag, TowerInfo.Tag(a), c, S.label);

            KsTheme.Title(L.Kicker, T("intro.kicker"), S.screenTitle, th.Warning, TextAnchor.MiddleLeft);
            KsTheme.Text(L.Subtitle, T("intro.subtitle", tt.Name, m.Stages[NextStageIndex].Name), S.label, th.Muted, true, TextAnchor.MiddleLeft);
            for (int i = 0; i < 3; i++)
            {
                string part = WeaponIntroParts[i];
                // the blocks appear one after the other
                GUI.color = new Color(1, 1, 1, Mathf.Clamp01((t - 0.25f - 0.15f * i) / 0.3f));
                KsTheme.Text(L.Labels[i], T("intro." + part), S.label, i == 2 ? th.Warning : c, true, TextAnchor.MiddleLeft);
                string text = T("intro." + a + "." + part);
                KsTheme.Text(L.Texts[i], text, IntroTextSize(th, th.BodyFont, text, L.Texts[i]), th.Text, false, TextAnchor.UpperLeft, true);
            }
            GUI.color = new Color(1, 1, 1, Mathf.Clamp01(t / 0.3f));
            KsTheme.Text(L.Hint, T("intro.keys"), S.small, th.Muted, false, TextAnchor.MiddleLeft);
            bool clicked = t > 0.3f && KsGui.Button(L.Ok, weaponIntros.Count > 1 ? T("intro.next") : T("intro.ok"), c, true);
            GUI.matrix = oldMatrix; GUI.color = oldColor;
            if (clicked) NextWeaponIntro();
        }

        public static int IntroTextSize(CampaignTheme th, Font font, string text, Rect r)
        {
            return KsTheme.FitWrapped(font, text, r.width, r.height, th.Sizes.body, th.Sizes.small);
        }
    }
}
