#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Linq;
using KernelSiege;
using UnityEngine;

// Phase 4: the stage HUD layout fits 1920x1080 and 1280x720 without overlapping panels (every tower count,
// Gantt open or folded, ready queue open or closed, HUD hidden), and the drawn icons (stars, crystals).
// Called from KernelSiegeMissionTests.Run.
public static class KernelSiegeCampaignHudTests
{
    static int assertions;
    static void Check(bool value, string label) { assertions++; if (!value) throw new Exception("FAILED: hud layout " + label); }

    public static int Run(MissionDefinition real)
    {
        assertions = 0;
        Layouts(real);
        Icons();
        return assertions;
    }

    static bool Overlap(Rect a, Rect b) { return a.width > 0 && b.width > 0 && a.height > 0 && b.height > 0 && a.Overlaps(b); }
    static bool InsideOf(Rect outer, Rect r) { return r.xMin >= outer.xMin - 0.01f && r.yMin >= outer.yMin - 0.01f && r.xMax <= outer.xMax + 0.01f && r.yMax <= outer.yMax + 0.01f; }

    static void Layouts(MissionDefinition real)
    {
        foreach (var screen in new[] { new Vector2(1920, 1080), new Vector2(1280, 720) })
        {
            var v = KsGui.VirtualSize(screen.x, screen.y);
            string at = screen.x + "x" + screen.y;
            Check(Mathf.Abs(v.x - 1920) < 0.01f && Mathf.Abs(v.y - 1080) < 0.01f, at + ": virtual canvas 1920x1080");
            var canvas = new Rect(0, 0, v.x, v.y);
            for (int towers = 1; towers <= real.TowerBudget; towers++)
                foreach (bool gantt in new[] { true, false })
                    foreach (bool queue in new[] { true, false })
                        foreach (bool hidden in new[] { false, true })
                        {
                            var L = CampaignHudLayout.Compute(v.x, v.y, towers, gantt, hidden, queue);
                            string label = at + " towers " + towers + (gantt ? " gantt" : "") + (queue ? " queue" : "") + (hidden ? " hidden" : "");
                            var panels = L.Panels().ToList();
                            panels.Add(L.Toasts);
                            foreach (var p in panels) Check(InsideOf(canvas, p), label + ": panel inside the screen " + p);
                            for (int i = 0; i < panels.Count; i++)
                                for (int j = i + 1; j < panels.Count; j++)
                                    Check(!Overlap(panels[i], panels[j]), label + ": " + panels[i] + " overlaps " + panels[j]);
                            // the top bar: every item inside it, none overlapping
                            var items = new List<Rect> { L.Title, L.EnemiesLeft, L.Crystals, L.Clock, L.Play, L.Step, L.Anim, L.Menu };
                            items.AddRange(L.Speeds);
                            foreach (var r in items) Check(InsideOf(L.Bar, r), label + ": top bar item inside the bar " + r);
                            for (int i = 0; i < items.Count; i++)
                                for (int j = i + 1; j < items.Count; j++)
                                    Check(!Overlap(items[i], items[j]), label + ": top bar items overlap " + items[i] + " " + items[j]);
                            Check(L.Title.width >= 300 && L.Crystals.width >= 10 * 22 + 9 * 6, label + ": title and 10 crystal icons fit");
                            Check(L.Toasts.width >= 500 && L.Toasts.y >= CampaignHudLayout.TopBar, label + ": toasts top centre, wide enough");
                            if (hidden) { Check(L.Cards.Length == 0 && L.BottomHeight < 20, label + ": H hides the panels"); continue; }
                            // the stage-complete panel sits clear of every HUD panel
                            var stage = CampaignHudLayout.StagePanel(v.x, v.y);
                            foreach (var p in panels.Skip(1)) Check(!Overlap(stage, p), label + ": stage panel overlaps " + p);
                            Check(L.Cards.Length == towers && L.Cards.All(c => c.width >= 300 && InsideOf(L.CardRow, c)), label + ": one card per tower, wide enough");
                            Check(L.EnemyBar.height >= 400, label + ": enemy bar tall enough (" + L.EnemyBar.height + ")");
                            if (queue) Check(L.Queue.height >= 500 && L.Queue.width >= 400, label + ": ready queue panel room");
                            if (gantt) Check(L.GanttCells.height == towers * CampaignHudLayout.GanttRow && L.GanttVisibleTurns >= 64, label + ": one Gantt row per tower, 64+ turns visible");
                            else Check(L.Gantt.height == CampaignHudLayout.GanttHeader, label + ": folded Gantt keeps only its header");
                            Check(L.BottomHeight < v.y * 0.32f && L.RightWidth < v.x * 0.15f, label + ": the map keeps most of the screen");
                            Check(L.Blocks(L.Cards[0].center) && L.Blocks(L.Gantt.center) && !L.Blocks(new Vector2(v.x / 2, v.y / 2)), label + ": map input blocked only over panels");
                        }
        }
    }

    static void Icons()
    {
        var star = KsGui.StarPoints(5, 0.47f, 0.19f, new Vector2(0.5f, 0.53f));
        Check(star.Length == 10 && Mathf.Abs(star[0].x - 0.5f) < 1e-4f && star[0].y < 0.1f, "star: 5 points, the first straight up");
        Check(KsGui.Inside(star, new Vector2(0.5f, 0.53f)) && !KsGui.Inside(star, new Vector2(0.02f, 0.02f)) && !KsGui.Inside(star, new Vector2(0.5f, 0.97f)), "star: inside the centre, not in the corners");
        foreach (KsIcon icon in Enum.GetValues(typeof(KsIcon)))
        {
            var t = KsGui.IconTexture(icon);
            Check(t != null && t.width == KsGui.IconSize && t.height == KsGui.IconSize, icon + ": texture");
            var px = t.GetPixels();
            int n = KsGui.IconSize;
            float centre = px[n / 2 * n + n / 2].a, corner = px[0].a;
            Check(centre > 0.99f && corner < 0.01f, icon + ": solid centre, clear corners");
            Check(px.Any(c => c.a > 0.05f && c.a < 0.95f), icon + ": smooth (anti-aliased) edges");
        }
        var gem = KsGui.IconTexture(KsIcon.Gem).GetPixels();
        Check(gem.Where(c => c.a > 0.99f).Select(c => Mathf.Round(c.r * 100)).Distinct().Count() >= 2, "gem: a lighter top facet");
        Check(KsGui.IconTexture(KsIcon.Star) == KsGui.IconTexture(KsIcon.Star), "icons are made once");
        // every enemy type has its own icon, every process state its own badge colour
        var types = (EnemyPreset[])Enum.GetValues(typeof(EnemyPreset));
        Check(types.Select(KsColors.EnemyIcon).Distinct().Count() == types.Length, "enemy types: distinct icons");
        var states = new[] { ProcessState.New, ProcessState.Ready, ProcessState.Running, ProcessState.Terminated, ProcessState.Missed };
        Check(states.Select(s => KsColors.State(s).ToString()).Distinct().Count() == states.Length, "process states: distinct badge colours");
    }
}
#endif
