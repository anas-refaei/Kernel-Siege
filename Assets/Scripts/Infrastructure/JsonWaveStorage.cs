using System;
using System.IO;
using UnityEngine;
namespace KernelSiege
{
    public sealed class JsonWaveStorage : IWaveStorage
    {
        [Serializable] class Document { public int Version=1;public ProcessData[] Processes; }
        readonly string directory;
        public JsonWaveStorage(string folder){directory=folder;}
        string PathFor(string name)
        {
            if(string.IsNullOrWhiteSpace(name)||name.Length>64)throw new ArgumentException("Save name must contain 1 to 64 characters.");
            foreach(char c in name)if(!char.IsLetterOrDigit(c)&&c!='-'&&c!='_')throw new ArgumentException("Save name: use letters, numbers, - or _.");
            return Path.Combine(directory,name+".json");
        }
        public void Save(string name,ProcessData[] processes)
        {
            var copy=WaveValidator.CopyAndValidate(processes).ToArray();string path=PathFor(name);Directory.CreateDirectory(directory);
            string temp=path+".tmp";File.WriteAllText(temp,JsonUtility.ToJson(new Document{Processes=copy},true));
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }
        public ProcessData[] Load(string name)
        {
            string path=PathFor(name);if(new FileInfo(path).Length>1024*1024)throw new ArgumentException("Wave file is too large.");
            var doc=JsonUtility.FromJson<Document>(File.ReadAllText(path));
            if(doc==null || doc.Version!=1)throw new ArgumentException("Unsupported wave file version.");
            return WaveValidator.CopyAndValidate(doc.Processes).ToArray();
        }
        public string[] ListNames()
        {
            if(!Directory.Exists(directory))return new string[0];
            var paths=Directory.GetFiles(directory,"*.json");for(int i=0;i<paths.Length;i++)paths[i]=Path.GetFileNameWithoutExtension(paths[i]);Array.Sort(paths);return paths;
        }
    }
}
