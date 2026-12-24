using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media.Imaging;
namespace FolderPopup.Presentation;

// Картинки на фон: для приложения, для всех попапов сразу и для отдельного попапа. Копии лежат в папке данных программы.
public static class Backgrounds
{
    public const string KindApp = "app", KindAll = "all";

    static string Dir => Path.Combine(Config.Dir, "Backgrounds");

    public static BitmapImage Load(string path, int decodeWidth)
    {
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.UriSource = new Uri(path);
        bi.DecodePixelWidth = decodeWidth;      // больше экрану не нужно: экономим память
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    // Путь к картинке для попапа: своя, иначе общая для всех; пусто, если ничего не задано или файла уже нет
    public static string ForPopup(string popupId)
    {
        var s = AppSettings.Current;
        if (s.PopupImages.TryGetValue(popupId, out var own) && File.Exists(own)) return own;
        return !string.IsNullOrEmpty(s.PopupImageAll) && File.Exists(s.PopupImageAll) ? s.PopupImageAll : "";
    }

    public static string Get(string kind, string? popupId = null)
    {
        var s = AppSettings.Current;
        return kind switch
        {
            KindApp => s.AppImage,
            KindAll => s.PopupImageAll,
            _ => popupId != null && s.PopupImages.TryGetValue(popupId, out var p) ? p : ""
        };
    }

    // Копирует выбранный файл в папку программы и запоминает; прежнюю копию удаляет
    public static void Set(string kind, string? popupId, string source)
    {
        Directory.CreateDirectory(Dir);
        var s = AppSettings.Current;
        var old = Get(kind, popupId);
        var name = (kind == KindApp ? "app" : kind == KindAll ? "all" : "popup_" + Safe(popupId ?? "")) + "_" + DateTime.Now.Ticks + Path.GetExtension(source);
        var dest = Path.Combine(Dir, name);
        File.Copy(source, dest, true);
        Store(kind, popupId, dest);
        DeleteCopy(old);
        s.Save();
    }

    public static void Clear(string kind, string? popupId)
    {
        var old = Get(kind, popupId);
        Store(kind, popupId, "");
        DeleteCopy(old);
        AppSettings.Current.Save();
    }

    static void Store(string kind, string? popupId, string path)
    {
        var s = AppSettings.Current;
        if (kind == KindApp) s.AppImage = path;
        else if (kind == KindAll) s.PopupImageAll = path;
        else if (popupId != null)
        {
            if (path == "") s.PopupImages.Remove(popupId); else s.PopupImages[popupId] = path;
        }
    }

    static string Safe(string id)
    {
        var a = new System.Text.StringBuilder();
        foreach (var c in id) if (char.IsLetterOrDigit(c)) a.Append(c);
        return a.Length == 0 ? "x" : a.ToString();
    }

    // Удаляются только копии из папки программы, не исходные файлы пользователя
    static void DeleteCopy(string path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path) && path.StartsWith(Dir, StringComparison.OrdinalIgnoreCase) && File.Exists(path))
                File.Delete(path);
        }
        catch { }
    }

    public static IEnumerable<string> AllPaths()
    {
        var s = AppSettings.Current;
        if (!string.IsNullOrEmpty(s.AppImage)) yield return s.AppImage;
        if (!string.IsNullOrEmpty(s.PopupImageAll)) yield return s.PopupImageAll;
        foreach (var p in s.PopupImages.Values) yield return p;
    }
}
