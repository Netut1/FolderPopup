using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.Json;
namespace FolderPopup;

public record StartApp(string Name, string AppId);

// Приложения из меню «Пуск» (Store и обычные): запускаются через shell:AppsFolder, как из «Пуска»
public static class StartApps
{
    static List<StartApp>? _cache;

    public static string Parsing(string appId) => "shell:AppsFolder\\" + appId;

    // Список приложений: название и идентификатор (берётся через Get-StartApps, 1-3 секунды)
    public static List<StartApp> List(bool refresh = false)
    {
        if (_cache != null && !refresh) return _cache;
        var res = new List<StartApp>();
        try
        {
            var psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -Command \"[Console]::OutputEncoding=[System.Text.Encoding]::UTF8; Get-StartApps | Select-Object Name,AppID | ConvertTo-Json -Compress\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            using var pr = Process.Start(psi)!;
            var json = pr.StandardOutput.ReadToEnd();
            pr.WaitForExit(15000);
            if (json.Trim().Length > 0)
            {
                using var doc = JsonDocument.Parse(json);
                var items = doc.RootElement.ValueKind == JsonValueKind.Array
                    ? doc.RootElement.EnumerateArray().ToList()
                    : new List<JsonElement> { doc.RootElement };
                foreach (var e in items)
                {
                    var name = e.TryGetProperty("Name", out var n) ? n.GetString() ?? "" : "";
                    var id = e.TryGetProperty("AppID", out var a) ? a.GetString() ?? "" : "";
                    if (name.Length > 0 && id.Length > 0) res.Add(new StartApp(name, id));
                }
            }
        }
        catch { }

        var sorted = res.GroupBy(a => a.AppId).Select(g => g.First())
                        .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (sorted.Count > 0) _cache = sorted;   // пустой результат не кэшируем, чтобы попробовать ещё раз
        return sorted;
    }

    public static StartApp? FindByName(string name) =>
        List().FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.CurrentCultureIgnoreCase));

    // Добавляет приложение в попап; иконку берём у Windows один раз и сохраняем у себя
    public static PopupItem? Add(PopupDef p, StartApp app)
    {
        var same = p.Items.FirstOrDefault(i => i.Kind == "startapp" && i.Target == app.AppId);
        if (same != null) return same;

        var it = new PopupItem
        {
            Owner = p, Kind = "startapp", Name = app.Name, Target = app.AppId, Source = Parsing(app.AppId)
        };
        p.Items.Add(it);
        Store.SaveIcon(p, it);   // если не получилось, повторим позже
        Store.Save(p);
        return it;
    }

    public static bool Exists(string appId) => IconBuilder.ShellItemExists(Parsing(appId));

    public static void Launch(string appId) =>
        Process.Start(new ProcessStartInfo(Parsing(appId)) { UseShellExecute = true });
}
