using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using FolderPopup.Application;
using FolderPopup.Domain;

namespace FolderPopup.Infrastructure
{
    /// <summary>
    /// popup.json на диске: %AppData%\FolderPopup\Popups\&lt;id&gt;\popup.json.
    /// Запись: блокировка между процессами → проверка Revision → временный файл с уникальным именем →
    /// File.Replace с резервной копией .bak. Битый файл не пропадает молча: копия уходит в .corrupt-*, данные берутся из .bak.
    /// </summary>
    public sealed class JsonPopupRepository : IPopupRepository
    {
        static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // кириллица читаема в файле
            PropertyNameCaseInsensitive = true
        };

        readonly string _root;
        readonly IContentSigner? _signer;

        public JsonPopupRepository(string root, IContentSigner? signer = null)
        {
            _root = root;
            _signer = signer;
        }

        public string Root => _root;
        public static bool IsValidId(string? id) =>
            !string.IsNullOrEmpty(id) && id!.Length <= 32 && id.All(c => char.IsAsciiLetterOrDigit(c));

        string Dir(string id) => Path.Combine(_root, id);
        string File_(string id) => Path.Combine(Dir(id), "popup.json");

        // ---------- чтение ----------

        public LoadReport LoadAll()
        {
            var list = new List<Popup>();
            var problems = new List<string>();
            if (Directory.Exists(_root))
                foreach (var d in Directory.EnumerateDirectories(_root))
                {
                    var id = Path.GetFileName(d);
                    if (!IsValidId(id) || !File.Exists(File_(id))) continue;
                    var p = TryLoad(id, problems);
                    if (p != null) list.Add(p);
                }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return new LoadReport(list, problems);
        }

        public Popup? Load(string id) => IsValidId(id) ? TryLoad(id, new List<string>()) : null;

        Popup? TryLoad(string id, List<string> problems)
        {
            var main = File_(id);
            var p = Parse(main, id);
            if (p != null) return p;

            if (File.Exists(main))
            {
                var q = Quarantine(main);
                problems.Add($"popup.json попапа «{id}» повреждён; копия сохранена: {q}");
            }
            var bak = main + ".bak";
            p = Parse(bak, id);
            if (p != null)
            {
                problems.Add($"Попап «{p.Name}» восстановлен из резервной копии (последние правки могли потеряться).");
                try { Save(p, force: true); } catch { /* восстановим при следующем сохранении */ }
            }
            return p;
        }

        Popup? Parse(string file, string id)
        {
            try
            {
                if (!File.Exists(file)) return null;
                var dto = JsonSerializer.Deserialize<PopupDto>(File.ReadAllBytes(file), Json);
                return dto?.ToDomain(id);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return null;
            }
        }

        static string Quarantine(string file)
        {
            var dest = file + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss");
            try { File.Copy(file, dest, true); } catch { }
            return dest;
        }

        // ---------- запись ----------

        public void Save(Popup popup) => Save(popup, force: false);

        void Save(Popup popup, bool force)
        {
            if (!IsValidId(popup.Id)) throw new OperationException(ErrorCode.Io, "Недопустимый Id попапа");
            Directory.CreateDirectory(Dir(popup.Id));

            using var lk = AcquireLock(popup.Id);
            var target = File_(popup.Id);

            if (!force && File.Exists(target))
            {
                int disk = ReadRevision(target);
                if (disk != popup.Revision)
                    throw new OperationException(ErrorCode.Concurrency, "popup.json изменён другим процессом");
            }

            popup.Revision++;
            popup.Schema = Popup.CurrentSchema;
            var bytes = new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(PopupDto.FromDomain(popup), Json));

            var tmp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);                      // данные на диске до подмены файла
                }
                if (File.Exists(target)) File.Replace(tmp, target, target + ".bak");
                else File.Move(tmp, target);
            }
            catch
            {
                popup.Revision--;
                try { File.Delete(tmp); } catch { }
                throw;
            }

            WriteSignature(popup.Id, bytes);
        }

        int ReadRevision(string file)
        {
            try { return JsonSerializer.Deserialize<PopupDto>(File.ReadAllBytes(file), Json)?.Revision ?? 0; }
            catch (Exception ex) when (ex is JsonException or IOException) { return -1; }   // битый файл: считаем конфликтом
        }

        FileStream AcquireLock(string id)
        {
            var path = Path.Combine(Dir(id), ".lock");
            for (int i = 0; ; i++)
            {
                try { return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException) when (i < 60) { Thread.Sleep(100); }
                catch (IOException ex) { throw new OperationException(ErrorCode.Io, "Данные попапа заняты другим процессом", ex); }
            }
        }

        // ---------- удаление ----------

        public void Delete(string id)
        {
            if (!IsValidId(id)) return;
            var d = Dir(id);
            if (!Directory.Exists(d)) return;
            // не ходим по ссылкам: если папка — junction/symlink, убираем саму ссылку и ничего внутри не трогаем
            if (new DirectoryInfo(d).Attributes.HasFlag(FileAttributes.ReparsePoint)) Directory.Delete(d, false);
            else Directory.Delete(d, true);
        }

        // ---------- целостность ----------

        string SigFile(string id) => File_(id) + ".sig";

        void WriteSignature(string id, byte[] content)
        {
            if (_signer == null) return;
            var tmp = SigFile(id) + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tmp, _signer.Sign(content));
            File.Move(tmp, SigFile(id), true);
        }

        public IntegrityState GetIntegrity(string popupId)
        {
            if (_signer == null || !IsValidId(popupId)) return IntegrityState.Unknown;
            try
            {
                if (!File.Exists(File_(popupId)) || !File.Exists(SigFile(popupId))) return IntegrityState.Unknown;
                return _signer.Verify(File.ReadAllBytes(File_(popupId)), File.ReadAllText(SigFile(popupId)))
                    ? IntegrityState.Valid : IntegrityState.Tampered;
            }
            catch (IOException) { return IntegrityState.Unknown; }
        }

        public void Reseal(string popupId)
        {
            if (_signer == null || !IsValidId(popupId) || !File.Exists(File_(popupId))) return;
            using var lk = AcquireLock(popupId);
            WriteSignature(popupId, File.ReadAllBytes(File_(popupId)));
        }
    }
}
