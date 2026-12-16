using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FolderPopup.Application;

namespace FolderPopup.Infrastructure
{
    /// <summary>Журнал операций над оригиналами: одна JSON-строка на запись. Из него работает «Отменить».</summary>
    public sealed class JsonlOperationJournal : IOperationJournal
    {
        readonly string _file;
        readonly object _gate = new object();
        public JsonlOperationJournal(string file) { _file = file; }

        public void Append(JournalEntry entry)
        {
            lock (_gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_file))!);
                File.AppendAllText(_file, JsonSerializer.Serialize(entry) + "\n");
            }
        }

        List<JournalEntry> ReadAll()
        {
            var list = new List<JournalEntry>();
            if (!File.Exists(_file)) return list;
            foreach (var line in File.ReadAllLines(_file))
            {
                if (line.Length == 0) continue;
                try { var e = JsonSerializer.Deserialize<JournalEntry>(line); if (e != null) list.Add(e); }
                catch (JsonException) { /* битую строку пропускаем, остальной журнал живой */ }
            }
            return list;
        }

        public IReadOnlyList<JournalEntry> Recent(int count)
        {
            lock (_gate) { var all = ReadAll(); return all.Skip(Math.Max(0, all.Count - count)).Reverse().ToList(); }
        }

        public JournalEntry? Find(string id)
        {
            lock (_gate) return ReadAll().FirstOrDefault(e => e.Id == id);
        }

        public void MarkUndone(string id)
        {
            lock (_gate)
            {
                var all = ReadAll();
                var e = all.FirstOrDefault(x => x.Id == id);
                if (e == null) return;
                e.Undone = true;
                var tmp = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllLines(tmp, all.Select(x => JsonSerializer.Serialize(x)));
                File.Move(tmp, _file, true);
            }
        }
    }
}
