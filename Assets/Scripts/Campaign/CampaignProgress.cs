using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace KernelSiege
{
    // The player's best result per campaign mission, saved as JSON (Application.persistentDataPath/<saveFile>).
    // Display only: it never changes how a mission plays. A missing or broken file reads as "no results yet".
    [Serializable]
    public class CampaignProgressFile
    {
        public int format = 1;
        public List<CampaignMissionBest> missions = new List<CampaignMissionBest>();
    }

    [Serializable]
    public class CampaignMissionBest
    {
        public string id;
        public int bestStars;          // 0..3 (0 = played, never won)
        public int fewestStolen = -1;  // crystals stolen in the best won run (-1 = never won)
        public int victories, plays;
    }

    public sealed class CampaignProgress
    {
        public string Path { get; private set; }
        public CampaignProgressFile Data { get; private set; }
        public string LoadProblem { get; private set; }     // why the file was ignored (null = read fine or not there)

        public static CampaignProgress Load(string path)
        {
            var p = new CampaignProgress { Path = path, Data = new CampaignProgressFile() };
            try
            {
                if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path))
                {
                    var f = JsonUtility.FromJson<CampaignProgressFile>(System.IO.File.ReadAllText(path));
                    if (f == null || f.format != 1 || f.missions == null) p.LoadProblem = "not a campaign progress file";
                    else
                    {
                        foreach (var m in f.missions.Where(m => m != null && !string.IsNullOrEmpty(m.id)))
                        {
                            m.bestStars = Mathf.Clamp(m.bestStars, 0, 3);
                            m.victories = Mathf.Max(0, m.victories); m.plays = Mathf.Max(m.victories, m.plays);
                            if (m.victories == 0) m.fewestStolen = -1;
                            if (p.Find(m.id) == null) p.Data.missions.Add(m);
                        }
                    }
                }
            }
            catch (Exception e) { p.LoadProblem = e.Message; p.Data = new CampaignProgressFile(); }
            if (p.LoadProblem != null) Debug.LogWarning("Campaign progress ignored (" + p.LoadProblem + "): " + path);
            return p;
        }

        public CampaignMissionBest Find(string id) { return Data.missions.FirstOrDefault(m => m.id == id); }

        public bool Won(string id) { var m = Find(id); return m != null && m.victories > 0; }
        public int BestStars(string id) { var m = Find(id); return m != null ? m.bestStars : 0; }

        // Adds one finished run. Returns true when it is a new best (more stars, or as many with fewer crystals stolen).
        public bool Record(string id, bool won, int stars, int stolen)
        {
            var m = Find(id);
            if (m == null) { m = new CampaignMissionBest { id = id }; Data.missions.Add(m); }
            m.plays++;
            if (!won) return false;
            stars = Mathf.Clamp(stars, 0, 3); stolen = Mathf.Max(0, stolen);
            bool better = m.victories == 0 || stars > m.bestStars || (stars == m.bestStars && stolen < m.fewestStolen);
            m.victories++;
            if (better) { m.bestStars = stars; m.fewestStolen = stolen; }
            return better;
        }

        // Writes through a temporary file, so a crash never leaves half a file. Returns false (and logs) on failure.
        public bool Save()
        {
            if (string.IsNullOrEmpty(Path)) return false;
            try
            {
                var dir = System.IO.Path.GetDirectoryName(Path);
                if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
                string tmp = Path + ".tmp";
                System.IO.File.WriteAllText(tmp, JsonUtility.ToJson(Data, true));
                if (System.IO.File.Exists(Path)) System.IO.File.Delete(Path);
                System.IO.File.Move(tmp, Path);
                return true;
            }
            catch (Exception e) { Debug.LogWarning("Campaign progress not saved: " + e.Message); return false; }
        }
    }
}
