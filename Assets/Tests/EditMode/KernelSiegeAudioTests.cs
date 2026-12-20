using System;
using System.Linq;
using KernelSiege;

// Synthesised sound: every cue the game plays exists, is short enough (music loops excepted), finite and never clips.
public static class KernelSiegeAudioTests
{
    static int assertions;
    static void Check(bool value, string label) { assertions++; if (!value) throw new Exception("FAILED: audio " + label); }

    public static int Run()
    {
        assertions = 0;
        foreach (var cue in KsSynth.Cues)
        {
            var d = KsSynth.Make(cue);
            Check(d != null && d.Length > 0, cue + " has samples");
            Check(d.All(x => !float.IsNaN(x) && !float.IsInfinity(x) && x >= -1 && x <= 1), cue + " stays in -1..1");
            Check(d.Any(x => Math.Abs(x) > 0.01f), cue + " is not silent");
            float seconds = d.Length / (float)KsAudio.Rate;
            if (cue.StartsWith("music.")) Check(seconds >= 6 && seconds <= 30, cue + " loop is 6-30 s, got " + seconds);
            else Check(seconds <= 2.5f, cue + " is at most 2.5 s, got " + seconds);
        }
        Check(KsSynth.Make("no.such.cue") == null, "unknown cue = nothing");
        foreach (var c in new[] { "hover", "click", "back", "launch", "boot" }) Check(KsSynth.Cues.Contains("ui." + c), "menu cue " + c + " has a sound");
        return assertions;
    }
}
