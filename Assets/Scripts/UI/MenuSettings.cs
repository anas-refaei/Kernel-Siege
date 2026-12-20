using System;
using UnityEngine;
namespace KernelSiege
{
    // Player settings from the menu's Settings screen, kept on this PC (PlayerPrefs).
    public static class MenuSettings
    {
        const string P = "ks.settings.";

        // Default animation of the campaign playback: -1 = the animation data file decides.
        public static int AnimationChoice { get { return PlayerPrefs.GetInt(P + "animation", -1); } set { PlayerPrefs.SetInt(P + "animation", value); PlayerPrefs.Save(); } }
        public static bool AnimationFull(bool dataFileDefault) { int c = AnimationChoice; return c < 0 ? dataFileDefault : c == 1; }

        // Menu background: true = the live orbiting island, false = a slow pan over a still render (slow PCs).
        public static bool LiveBackground { get { return PlayerPrefs.GetInt(P + "liveBackground", 1) == 1; } set { PlayerPrefs.SetInt(P + "liveBackground", value ? 1 : 0); PlayerPrefs.Save(); } }

        public static float Volume(string channel) { return Mathf.Clamp01(PlayerPrefs.GetFloat(P + "volume." + channel, 0.8f)); }
        public static void SetVolume(string channel, float v) { PlayerPrefs.SetFloat(P + "volume." + channel, Mathf.Clamp01(v)); PlayerPrefs.Save(); MenuSounds.VolumeChanged(channel, Mathf.Clamp01(v)); }

        public static int Quality { get { return QualitySettings.GetQualityLevel(); } set { QualitySettings.SetQualityLevel(Mathf.Clamp(value, 0, QualitySettings.names.Length - 1), true); } }

        public static void SetDisplay(Vector2Int size, bool fullscreen)
        {
            Screen.SetResolution(size.x, size.y, fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }
    }

    // Sound hooks: the menu calls these; no sound files yet. Subscribe to play real sounds later.
    public static class MenuSounds
    {
        public static event Action<string> Cue;                     // "hover", "click", "launch", "boot", "back"
        public static event Action<string, float> Volume;           // channel ("master", "music", "effects"), 0..1
        public static void Play(string cue) { if (Cue != null) Cue(cue); }
        public static void VolumeChanged(string channel, float v) { if (Volume != null) Volume(channel, v); }
    }
}
