using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace IndexedCharacters
{
    internal sealed class AppearanceLibrary
    {
        [Serializable]
        internal sealed class Entry
        {
            public string name, appearance;
        }

        [Serializable]
        internal sealed class Catalog
        {
            public List<Entry> entries = new List<Entry>();
            public string lastStandalone;
            public bool namedEntriesOnly;
            public string legacyAppearance;
            public Entry Find(string name) => entries.Find(e => string.Equals(e.name, name, StringComparison.OrdinalIgnoreCase));
        }

        readonly string folder, path, legacyPath;
        public AppearanceLibrary(string folder)
        {
            this.folder = folder;
            path = Path.Combine(folder, "index-character-appearances.json");
            legacyPath = Path.Combine(folder, "index-character-appearance.txt");
        }

        public Catalog Read()
        {
            if (!File.Exists(path)) return new Catalog { namedEntriesOnly = true };
            var catalog = JsonUtility.FromJson<Catalog>(File.ReadAllText(path));
            if (catalog?.entries == null || catalog.entries.Any(e => e == null || string.IsNullOrWhiteSpace(e.name) || string.IsNullOrWhiteSpace(e.appearance)))
                throw new InvalidDataException(IndexCharacterCreator.T("ListError"));
            // The old importer inserted its unnamed slot first and left the original file on disk.
            if (!catalog.namedEntriesOnly && catalog.entries.FirstOrDefault()?.name == "Previous appearance" && File.Exists(legacyPath))
            {
                var imported = catalog.entries[0];
                catalog.legacyAppearance = imported.appearance;
                if (catalog.lastStandalone == imported.name) catalog.lastStandalone = null;
                catalog.entries.RemoveAt(0);
            }
            catalog.namedEntriesOnly = true;
            return catalog;
        }

        public string LoadStandalone()
        {
            var catalog = Read();
            string saved = catalog.Find(catalog.lastStandalone)?.appearance;
            if (saved != null) return saved;
            if (!string.IsNullOrWhiteSpace(catalog.legacyAppearance)) return catalog.legacyAppearance;
            return File.Exists(legacyPath) ? File.ReadAllText(legacyPath).Trim() : null;
        }

        public void Save(string name, string appearance, bool overwrite, bool standalone)
        {
            name = name.Trim();
            if (name.Length == 0) throw new ArgumentException(IndexCharacterCreator.T("NameRequired"));
            Update(catalog =>
            {
                var entry = catalog.Find(name);
                if (overwrite && entry == null) throw new IOException(IndexCharacterCreator.T("MissingEntry"));
                if (!overwrite && entry != null) throw new ArgumentException(IndexCharacterCreator.T("NameTaken"));
                if (entry == null)
                {
                    entry = new Entry { name = name };
                    catalog.entries.Add(entry);
                }
                entry.appearance = appearance;
                if (standalone) catalog.lastStandalone = entry.name;
            });
        }

        public void Delete(Entry selected)
        {
            Update(catalog =>
            {
                var entry = catalog.Find(selected.name);
                if (entry == null) return;
                if (entry.appearance != selected.appearance)
                    throw new IOException(IndexCharacterCreator.T("ChangedEntry"));
                catalog.entries.Remove(entry);
                if (string.Equals(catalog.lastStandalone, entry.name, StringComparison.OrdinalIgnoreCase))
                    catalog.lastStandalone = null;
            });
        }

        void Update(Action<Catalog> change)
        {
            Directory.CreateDirectory(folder);
            using var writerLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            var catalog = Read();
            change(catalog);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(catalog));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }
}
