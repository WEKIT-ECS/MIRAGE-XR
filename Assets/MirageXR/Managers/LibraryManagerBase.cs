using Newtonsoft.Json;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MirageXR
{
    public abstract class LibraryManagerBase : MonoBehaviour
    {
        public abstract string LibraryFileName { get; }
        public abstract string DefaultContentId { get; }

        private string LibraryPath { get => Path.Combine(Application.persistentDataPath, LibraryFileName); }

        private IdLibrary _library;

        private IdLibrary Library => _library ??= new IdLibrary(GetId);

        public List<string> LibraryContent => Library.Ids;

        protected virtual void Awake()
        {
            Load();
        }

        public virtual void Load()
        {
            List<string> stored = null;
            if (File.Exists(LibraryPath))
            {
                string json = File.ReadAllText(LibraryPath);
                stored = JsonConvert.DeserializeObject<List<string>>(json);
            }

            if (Library.Load(stored, DefaultContentId))
            {
                Save();
            }
        }

        public virtual void Save()
        {
            string json = JsonConvert.SerializeObject(LibraryContent);
            File.WriteAllText(LibraryPath, json);
        }

        protected abstract string GetId(string entry);

        public virtual void Add(string elementId)
        {
            if (Library.Add(elementId))
            {
                Save();
            }
        }

        public void Remove(string elementId)
        {
            if (Library.Remove(elementId))
            {
                Save();
            }
        }

        public bool Contains(string elementId)
        {
            return Library.Contains(elementId);
        }
    }
}
