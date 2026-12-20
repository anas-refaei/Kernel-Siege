using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // The Defense Campaign's mission list (Assets/GameData/Missions/campaign_missions.json): what the mission select
    // screen shows for each mission. Only a playable mission has a mission file; the others are display only.
    // Parsed with JsonUtility, then checked: a bad file lists every problem, one per line.
    [Serializable]
    public class CampaignCatalogFile
    {
        public int format;
        public string saveFile;
        public CampaignMissionEntry[] missions;
    }

    [Serializable]
    public class CampaignMissionEntry
    {
        public string id, name, tagline, thumbnail, story, topic, unlockAfter;
        public int number;
        public bool playable, silhouette;
    }

    public sealed class CampaignCatalog
    {
        public const string AssetsPath = "Assets/GameData/Missions/campaign_missions.json";
        public const string LiveThumbnail = "live";      // the mission's own map, rendered when the screen opens

        public CampaignCatalogFile File { get; private set; }
        public IReadOnlyList<CampaignMissionEntry> Missions { get { return File.missions; } }
        public string SaveFile { get { return File.saveFile; } }

        public static CampaignCatalog FromAssetsFile() { return FromJson(System.IO.File.ReadAllText(AssetsPath), "campaign_missions.json"); }

        public static CampaignCatalog FromJson(string json, string source = "campaign_missions.json")
        {
            CampaignCatalogFile f;
            try { f = JsonUtility.FromJson<CampaignCatalogFile>(json); }
            catch (Exception e) { throw new ArgumentException(source + ": not valid JSON (" + e.Message + ")"); }
            if (f == null) throw new ArgumentException(source + ": empty file");
            var errors = new List<string>();
            if (f.format != 1) errors.Add("format must be 1 (found " + f.format + ")");
            if (string.IsNullOrWhiteSpace(f.saveFile) || f.saveFile.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || !f.saveFile.EndsWith(".json"))
                errors.Add("saveFile must be a plain .json file name (found '" + f.saveFile + "')");
            if (f.missions == null || f.missions.Length == 0) errors.Add("missions: none");
            else
            {
                var ids = new HashSet<string>();
                for (int i = 0; i < f.missions.Length; i++)
                {
                    var m = f.missions[i]; string at = "missions[" + i + "]";
                    if (m == null) { errors.Add(at + " is empty"); continue; }
                    if (string.IsNullOrWhiteSpace(m.id)) errors.Add(at + ".id is missing");
                    else if (!ids.Add(m.id)) errors.Add(at + ".id '" + m.id + "' is listed twice");
                    if (m.number != i + 1) errors.Add(at + ".number must be " + (i + 1) + " (found " + m.number + ")");
                    foreach (var kv in new[] { new KeyValuePair<string, string>("name", m.name), new KeyValuePair<string, string>("tagline", m.tagline), new KeyValuePair<string, string>("story", m.story),
                                               new KeyValuePair<string, string>("topic", m.topic), new KeyValuePair<string, string>("thumbnail", m.thumbnail) })
                        if (string.IsNullOrWhiteSpace(kv.Value)) errors.Add(at + "." + kv.Key + " is missing");
                }
                for (int i = 0; i < f.missions.Length; i++)
                {
                    var m = f.missions[i];
                    if (m == null || string.IsNullOrEmpty(m.unlockAfter)) continue;
                    int j = Array.FindIndex(f.missions, x => x != null && x.id == m.unlockAfter);
                    if (j < 0) errors.Add("missions[" + i + "].unlockAfter '" + m.unlockAfter + "' is not a mission in this file");
                    else if (j >= i) errors.Add("missions[" + i + "].unlockAfter must name an earlier mission");
                }
                if (!f.missions.Any(m => m != null && m.playable)) errors.Add("missions: at least one must be playable");
                if (f.missions[0] != null && !string.IsNullOrEmpty(f.missions[0].unlockAfter)) errors.Add("missions[0] must be open from the start (no unlockAfter)");
            }
            if (errors.Count > 0) throw new ArgumentException(source + " has problems:\n" + string.Join("\n", errors));
            return new CampaignCatalog { File = f };
        }

        public CampaignMissionEntry Get(string id) { return Missions.FirstOrDefault(m => m.id == id); }

        // Demo mode (Ctrl+U on the mission select screen, this session only): every mission is open, so a presentation
        // can jump straight to Mission 2 or 3. Saved progress is not changed.
        public static bool DemoUnlockAll;

        // Open = its unlockAfter mission was won (or it has none), or demo mode. Open is not playable: a display-only mission stays "coming soon".
        public bool IsOpen(CampaignMissionEntry m, CampaignProgress progress)
        {
            return DemoUnlockAll || string.IsNullOrEmpty(m.unlockAfter) || (progress != null && progress.Won(m.unlockAfter));
        }

        public bool CanPlay(CampaignMissionEntry m, CampaignProgress progress) { return m.playable && IsOpen(m, progress); }
    }
}
