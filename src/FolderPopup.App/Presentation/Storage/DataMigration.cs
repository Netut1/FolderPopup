using System;
using System.IO;
using System.Linq;
using FolderPopup.Domain;

namespace FolderPopup.Presentation;

/// <summary>
/// После обновления программы один раз приводит все данные попапов к текущему формату:
/// перезаписывает popup.json (новая схема и подпись), создаёт недостающие папки хранения,
/// пересоздаёт иконки и ярлыки на рабочем столе. Существующие файлы и содержимое хранилища не перемещаются.
/// Отметка о завершении ставится только если всё прошло без сбоев, иначе при следующем запуске попытка повторяется.
/// </summary>
public static class DataMigration
{
    /// <summary>Метка сборки: при её смене данные пересобираются заново.</summary>
    public const string BuildTag = "1.4.5-icons2";

    static string Marker => Path.Combine(Config.Dir, "data.build");

    public static bool Needed()
    {
        try { return !File.Exists(Marker) || File.ReadAllText(Marker).Trim() != BuildTag; }
        catch (IOException) { return true; }
    }

    /// <summary>Запускается в фоне после старта; onDone вызывается в том же потоке, когда данные обновлены.</summary>
    public static void RunInBackground(AppServices s, Action? onDone = null)
    {
        if (!Needed()) return;
        Sta.Run(() =>
        {
            bool clean = true;
            try
            {
                foreach (var p0 in s.Popups.LoadAll().Popups)
                {
                    try
                    {
                        // 0. Создание отсутствующей папки оригиналов для попапов, созданных в старых версиях.
                        // Существующие файлы не перемещаются и не изменяются.
                        try { Directory.CreateDirectory(s.Vault.FolderFor(p0.Name)); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                            or ArgumentException or NotSupportedException or System.Security.SecurityException)
                        { clean = false; }

                        // 1. Перезапись данных в текущем формате (Save обновляет схему, ревизию и подпись)
                        var p = s.Repo.Load(p0.Id) ?? p0;
                        s.Repo.Save(p);

                        // 2. Иконки пересоздаются заново; если источника уже нет — остаётся прежняя иконка
                        p = s.Repo.Load(p.Id) ?? p;
                        // Не нашлась — это не сбой: попап повторит попытку, когда его откроют
                        foreach (var it in p.Items.ToList())
                            if (!s.Icons.Regenerate(p, it) && !s.Icons.Has(p, it)) s.Icons.Ensure(p, it);

                        // 3. Ярлык на рабочем столе с новой иконкой
                        s.RefreshShortcut(p);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FolderPopup.Application.OperationException)
                    { clean = false; }
                }
                if (clean) File.WriteAllText(Marker, BuildTag);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            try { onDone?.Invoke(); } catch { }
        });
    }
}
