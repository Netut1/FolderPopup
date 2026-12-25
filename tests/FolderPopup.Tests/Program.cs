using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FolderPopup.Application;
using FolderPopup.Domain;
using FolderPopup.Infrastructure;

// Минимальный раннер без NuGet: каждая проверка печатает OK/FAIL, код возврата != 0 при провале.
static class T
{
    public static int Fail, Pass;
    public static void Ok(bool c, string name) { if (c) { Pass++; Console.WriteLine("  ok   " + name); } else { Fail++; Console.WriteLine("  FAIL " + name); } }
    public static void Throws(ErrorCode code, Action a, string name)
    {
        try { a(); Fail++; Console.WriteLine("  FAIL " + name + " (нет исключения)"); }
        catch (OperationException ex) { Ok(ex.Code == code, name + " [" + ex.Code + "]"); }
        catch (Exception ex) { Fail++; Console.WriteLine("  FAIL " + name + " (" + ex.GetType().Name + ")"); }
    }
    public static void Section(string s) => Console.WriteLine("\n" + s);
}

sealed class FakeLauncher : IProcessLauncher { public int Calls; public void Launch(PopupItem i, string run) => Calls++; }
sealed class DirectResolver : IItemResolver
{
    public ResolvedItem? Resolve(string path, out string reason)
    {
        reason = "";
        if (Directory.Exists(path)) return new ResolvedItem(new PopupItem(PopupItem.NewId(), PathKey.LeafName(path), ItemKind.Folder, path, source: path));
        if (path.EndsWith(".url") && File.Exists(path)) { var id = PopupItem.NewId(); return new ResolvedItem(new PopupItem(id, "web", ItemKind.Link, id + ".url", source: path), path); }
        if (File.Exists(path)) return new ResolvedItem(new PopupItem(PopupItem.NewId(), Path.GetFileNameWithoutExtension(path),
            path.EndsWith(".exe") ? ItemKind.App : ItemKind.File, path, source: path));
        reason = "не найден"; return null;
    }
}

static class Program
{
    static string NewTemp()
    {
        var d = Path.Combine(Path.GetTempPath(), "fp-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(d); return d;
    }

    static int Main()
    {
        Names(); Paths(); Domain(); Legacy(); Repo(); Integrity(); Files(); Launch(); ManagedOps(); HostCmd(); Vault(); AppList(); Pixels();
        Console.WriteLine($"\nИтого: {T.Pass} ok, {T.Fail} fail");
        return T.Fail == 0 ? 0 : 1;
    }

    static void AppList()
    {
        T.Section("Список приложений и значки");
        T.Ok(AppRules.TryPackagedId("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", out var fam, out var app) && app == "App" && fam.EndsWith("8bbwe"), "AUMID из Store");
        T.Ok(!AppRules.TryPackagedId("Chrome", out _, out _), "обычное приложение не из Store");
        T.Ok(AppRules.IsJunk("Uninstall X", "a", @"C:\x\unins000.exe", false), "удаление — мусор");
        T.Ok(AppRules.IsJunk("Сайт", "a", "https://example.com", false), "ссылка на сайт — мусор");
        T.Ok(AppRules.IsJunk("Игра", "a", @"C:\x\g.exe", true), "нет программы — мусор");
        T.Ok(!AppRules.IsJunk("Telegram", "a", @"C:\x\Telegram.exe", false), "программа не мусор");
        T.Ok(AppRules.IsInstallerExe(@"C:\x\OneDriveSetup.exe") && AppRules.IsInstallerExe("unins000.exe") && !AppRules.IsInstallerExe("steam.exe"), "установщики");
        T.Ok(AppRules.ParseIconLocation("\"C:\\a b\\x.exe\",2") == (@"C:\a b\x.exe", 2), "путь и номер значка");
        T.Ok(AppRules.SteamId("steam://rungameid/105600") == "105600", "номер игры Steam");
        T.Ok(AppRules.IsSameLaunch(@"C:\F\FolderPopup.exe", "", @"C:\f\folderpopup.exe"), "ярлык самой программы");
        T.Ok(!AppRules.IsSameLaunch(@"C:\F\FolderPopup.exe", "--open ab12", @"C:\F\FolderPopup.exe"), "ярлык попапа не даёт значок программе");

        var manifest = "<Package xmlns='u' xmlns:uap='v'><Applications><Application Id='App'><uap:VisualElements Square44x44Logo='Assets\\L.png'/></Application></Applications></Package>";
        T.Ok(StoreLogo.LogoPath(manifest, "App") == @"Assets\L.png", "логотип из манифеста");
        T.Ok(StoreLogo.LogoPath("<", "App") == null, "битый манифест");
        T.Ok(StoreLogo.PickBest(new[] { "L.scale-100.png", "L.targetsize-256.png", "L.targetsize-256_altform-unplated.png", @"contrast-black\L.targetsize-256.png", "Other.png" }, @"Assets\L.png")
             == "L.targetsize-256_altform-unplated.png", "лучший вариант логотипа");

        var start = new List<StartAppInfo> { new StartAppInfo("Blender", "b", @"C:\B\blender.exe"), new StartAppInfo("Terraria", "t", "steam://rungameid/105600") };
        var installed = new[]
        {
            new InstalledEntry("1", "Blender 4.2", "", @"C:\B"),
            new InstalledEntry("Steam App 105600", "Terraria", "", ""),
            new InstalledEntry("Steam App 7", "Game", @"C:\g.ico", ""),
            new InstalledEntry("2", "Steam", @"C:\S\uninstall.exe", @"C:\S"),
            new InstalledEntry("3", "Microsoft Visual C++ Redistributable", @"C:\v.exe", ""),
        };
        var extra = Inventory.NotInStart(installed, start, f => f == @"C:\S\Steam.exe");
        T.Ok(extra.Count == 2, "только то, чего нет в «Пуске»");
        T.Ok(extra.Any(x => x.Entry.Name == "Game" && x.ExePath == ""), "игра Steam без ярлыка");
        T.Ok(extra.Any(x => x.Entry.Name == "Steam" && x.ExePath == @"C:\S\Steam.exe"), "программа найдена рядом с деинсталлятором");
    }

    static void Pixels()
    {
        T.Section("Обработка пикселей");
        byte[] Canvas() => new byte[64 * 64 * 4];
        void Fill(byte[] px, int x0, int y0, int w, int h, byte v, byte a)
        {
            for (int y = y0; y < y0 + h; y++)
                for (int x = x0; x < x0 + w; x++) { int i = (y * 64 + x) * 4; px[i] = px[i + 1] = px[i + 2] = v; px[i + 3] = a; }
        }
        var empty = new PixelImage(64, 64, Canvas());
        T.Ok(!empty.TryBounds(out _, out _, out _, out _), "пустая картинка");

        var c = Canvas();
        Fill(c, 0, 0, 64, 2, 120, 80); Fill(c, 0, 62, 64, 2, 120, 80); Fill(c, 0, 0, 2, 64, 120, 80); Fill(c, 62, 0, 2, 64, 120, 80);
        Fill(c, 26, 26, 12, 12, 10, 255);
        var framed = new PixelImage(64, 64, c);
        T.Ok(framed.StripShellFrame() && framed.TryBounds(out var l, out _, out var w, out _) && l == 26 && w == 12, "рамка вокруг крошечного значка убрана");

        var full = Canvas(); Fill(full, 0, 0, 64, 64, 90, 255);
        T.Ok(!new PixelImage(64, 64, full).StripShellFrame(), "сплошная плитка не тронута");

        var white = Canvas(); Fill(white, 16, 16, 24, 24, 255, 255);
        T.Ok(new PixelImage(64, 64, white).IsWhiteGlyph() && !framed.IsWhiteGlyph(), "белый значок распознан");
    }

    static void Names()
    {
        T.Section("Имена попапов");
        T.Ok(PopupName.Check("Игры") == NameProblem.None, "обычное имя");
        T.Ok(PopupName.Check("") == NameProblem.Empty, "пустое");
        T.Ok(PopupName.Check("a/b") == NameProblem.InvalidChars, "слэш");
        T.Ok(PopupName.Check("a:b") == NameProblem.InvalidChars, "двоеточие");
        T.Ok(PopupName.Check("con") == NameProblem.Reserved, "CON");
        T.Ok(PopupName.Check("nul.txt") == NameProblem.Reserved, "NUL.txt (расширение не спасает)");
        T.Ok(PopupName.Check("abc.") == NameProblem.TrailingDotOrSpace, "точка в конце");
        T.Ok(PopupName.Check(new string('x', 101)) == NameProblem.TooLong, "слишком длинное");
    }

    static void Paths()
    {
        T.Section("PathKey");
        T.Ok(PathKey.IsInside(@"C:\A\B\c.txt", @"C:\a\b"), "вложенность без учёта регистра");
        T.Ok(!PathKey.IsInside(@"C:\A\Bb\c.txt", @"C:\A\B"), "префикс не равен вложенности");
        T.Ok(PathKey.Rebase(@"C:\old\x\y.txt", @"C:\old", @"D:\new") == @"D:\new\x\y.txt", "Rebase");
        T.Ok(PathKey.Parent(@"C:\x") == @"C:\", "родитель C:\\x = C:\\");
        T.Ok(PathKey.Parent(@"C:\") == null || PathKey.IsDriveRoot(@"C:"), "корень диска");
        T.Ok(PathKey.Combine("/tmp/a", "b") == "/tmp/a/b", "Combine с /");
        T.Ok(PathKey.Combine(@"C:\a", "b") == @"C:\a\b", "Combine с \\");
    }

    static void Domain()
    {
        T.Section("Popup");
        var p = new Popup("p1", "Тест");
        var a = p.Add(new PopupItem("i1", "A", ItemKind.File, @"C:\docs\a.txt"));
        var dup = p.Add(new PopupItem("i2", "A2", ItemKind.File, @"C:\DOCS\a.txt"));
        T.Ok(ReferenceEquals(a, dup) && p.Items.Count == 1, "дубликат ссылки не добавляется");
        p.Add(new PopupItem("i3", "F", ItemKind.Folder, @"C:\docs\work"));
        p.Hide(@"C:\docs\work\secret.txt"); p.SetAlias(@"C:\docs\work\x.txt", "Икс");
        int n = p.Rebase(@"C:\docs\work", @"C:\docs\job");
        T.Ok(p.Find("i3")!.Target == @"C:\docs\job", "Rebase элемента");
        T.Ok(p.IsHidden(@"C:\docs\job\secret.txt"), "Rebase скрытых");
        T.Ok(p.AliasOf(@"C:\docs\job\x.txt") == "Икс", "Rebase названий");
        T.Ok(n == 3, "число изменений = 3 (получено " + n + ")");
        p.Move("i3", 0);
        T.Ok(p.Items[0].Id == "i3", "перестановка");
    }

    const string LegacyJson = @"{
  ""Id"": ""abc12345"", ""Name"": ""Старый"", ""Version"": 2,
  ""Items"": [
    { ""Id"": ""aa11"", ""Name"": ""Блокнот"", ""Kind"": ""app"", ""Target"": ""C:\\Windows\\notepad.exe"", ""Args"": ""/x"", ""WorkDir"": """", ""Source"": """" },
    { ""Id"": ""bb22"", ""Name"": ""Магазин"", ""Kind"": ""startapp"", ""Target"": ""Microsoft.Store_8wekyb3d8bbwe!App"", ""Args"": """", ""WorkDir"": """", ""Source"": """" },
    { ""Id"": ""cc33"", ""Name"": ""Ссылка"", ""Kind"": ""link"", ""Target"": ""cc33.url"", ""Args"": """", ""WorkDir"": """", ""Source"": """" }
  ],
  ""Hidden"": [""c:\\x\\hidden.txt""], ""Aliases"": { ""c:\\x\\a.txt"": ""Алиас"" }
}";

    static void Legacy()
    {
        T.Section("Совместимость со старым popup.json");
        var root = NewTemp();
        Directory.CreateDirectory(Path.Combine(root, "abc12345"));
        File.WriteAllText(Path.Combine(root, "abc12345", "popup.json"), LegacyJson);
        var repo = new JsonPopupRepository(root);
        var rep = repo.LoadAll();
        T.Ok(rep.Popups.Count == 1 && rep.Problems.Count == 0, "старый файл читается без проблем");
        var p = rep.Popups[0];
        T.Ok(p.Name == "Старый" && p.Items.Count == 3, "имя и элементы");
        T.Ok(p.Items[0].Kind == ItemKind.App && p.Items[0].Args == "/x", "Kind=app + Args");
        T.Ok(p.Items[1].Kind == ItemKind.StartApp && p.Items[2].Kind == ItemKind.Link, "startapp и link");
        T.Ok(p.IsHidden(@"C:\X\hidden.txt") && p.AliasOf(@"C:\x\a.txt") == "Алиас", "Hidden/Aliases");
        repo.Save(p);
        var text = File.ReadAllText(Path.Combine(root, "abc12345", "popup.json"));
        T.Ok(text.Contains("\"Kind\": \"app\"") && text.Contains("\"Revision\": 1"), "запись в прежнем формате + Revision");
    }

    static void Repo()
    {
        T.Section("Хранилище");
        var root = NewTemp();
        var repo = new JsonPopupRepository(root);
        var svc = new PopupService(repo);

        var p = svc.Create("Работа");
        T.Ok(repo.Load(p.Id)?.Name == "Работа", "создание и загрузка");
        T.Throws(ErrorCode.NameTaken, () => svc.Create("работа"), "имя занято (без учёта регистра)");
        T.Throws(ErrorCode.InvalidName, () => svc.Create("a|b"), "плохое имя");

        var stale = repo.Load(p.Id)!;
        svc.Update(p.Id, x => x.Add(new PopupItem("z1", "Z", ItemKind.File, @"C:\z.txt")));
        stale.Add(new PopupItem("z2", "Y", ItemKind.File, @"C:\y.txt"));
        T.Throws(ErrorCode.Concurrency, () => repo.Save(stale), "устаревшая копия не затирает чужие правки");
        T.Ok(repo.Load(p.Id)!.Items.Count == 1, "чужая правка осталась");

        // два «процесса» подряд правят через Update — обе правки целы
        svc.Update(p.Id, x => x.Add(new PopupItem("z3", "3", ItemKind.File, @"C:\3.txt")));
        svc.Update(p.Id, x => x.Add(new PopupItem("z4", "4", ItemKind.File, @"C:\4.txt")));
        T.Ok(repo.Load(p.Id)!.Items.Count == 3, "последовательные Update не теряют данные");

        // битый основной файл -> восстановление из .bak
        var main = Path.Combine(root, p.Id, "popup.json");
        File.WriteAllText(main, "{ это не json");
        var rep = repo.LoadAll();
        T.Ok(rep.Popups.Count == 1 && rep.Popups[0].Items.Count >= 2, "восстановление из .bak");
        T.Ok(rep.Problems.Count >= 1, "о восстановлении сообщается");
        T.Ok(Directory.GetFiles(Path.Combine(root, p.Id), "popup.json.corrupt-*").Length == 1, "битый файл сохранён в .corrupt");
        T.Ok(repo.Load(p.Id) != null, "после восстановления файл снова читается");

        // следов временных файлов нет
        T.Ok(!Directory.GetFiles(Path.Combine(root, p.Id), "*.tmp").Any(), "временных файлов не осталось");

        svc.Rename(p.Id, "Работа 2");
        T.Ok(repo.Load(p.Id)!.Name == "Работа 2", "переименование");
        svc.Delete(p.Id);
        T.Ok(!Directory.Exists(Path.Combine(root, p.Id)), "удаление данных попапа");
        T.Ok(repo.Load("../x") == null, "Id с путём отвергается");
    }

    static void Integrity()
    {
        T.Section("Целостность popup.json");
        var root = NewTemp();
        var repo = new JsonPopupRepository(root, new HmacSigner(Path.Combine(root, ".key")));
        var svc = new PopupService(repo);
        var p = svc.Create("Подпись");
        T.Ok(repo.GetIntegrity(p.Id) == IntegrityState.Valid, "после сохранения подпись верна");
        var f = Path.Combine(root, p.Id, "popup.json");
        File.WriteAllText(f, File.ReadAllText(f).Replace("Подпись", "Подмена"));
        T.Ok(repo.GetIntegrity(p.Id) == IntegrityState.Tampered, "внешняя правка обнаружена");
        repo.Reseal(p.Id);
        T.Ok(repo.GetIntegrity(p.Id) == IntegrityState.Valid, "после подтверждения снова верна");
        var repo2 = new JsonPopupRepository(root, new HmacSigner(Path.Combine(root, ".key")));
        T.Ok(repo2.GetIntegrity(p.Id) == IntegrityState.Valid, "ключ переживает перезапуск");
    }

    sealed class World
    {
        public string Root = NewTemp();
        public JsonPopupRepository Repo = null!;
        public PopupService Popups = null!;
        public FileActionService Actions = null!;
        public JsonlOperationJournal Journal = null!;
        public string Data => Path.Combine(Root, "data");
        public string Files => Path.Combine(Root, "files");
        public World()
        {
            Directory.CreateDirectory(Files);
            Repo = new JsonPopupRepository(Path.Combine(Data, "Popups"));
            Popups = new PopupService(Repo);
            Journal = new JsonlOperationJournal(Path.Combine(Data, "journal.jsonl"));
            var policy = new PathSafetyPolicy(new[] { Path.Combine(Root, "Windows") }, new[] { Files + "/Desktop" }, Data);
            Actions = new FileActionService(new ManagedFileOperations(), new FileSystemProbe(), Journal, policy, Popups, Path.Combine(Data, "Trash"));
        }
    }

    static void Files()
    {
        T.Section("Действия над оригиналами");
        var w = new World();
        var doc = Path.Combine(w.Files, "отчёт.txt"); File.WriteAllText(doc, "данные");
        var dir = Path.Combine(w.Files, "Проект"); Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "a.txt"), "a");

        var p1 = w.Popups.Create("Один");
        var p2 = w.Popups.Create("Два");
        var items = new ItemService(w.Popups, new DirectResolver(), new FileLinkStore(Path.Combine(w.Data, "Popups")));
        var r = items.Add(p1.Id, new[] { doc, dir, Path.Combine(w.Files, "нет.txt") });
        T.Ok(r.Added.Count == 2 && r.Failed.Count == 1, "добавление ссылок: 2 ок, 1 ошибка");
        items.Add(p2.Id, new[] { doc });

        // копия ярлыка и её удаление вместе со ссылкой
        var url = Path.Combine(w.Files, "сайт.url"); File.WriteAllText(url, "[InternetShortcut]\nURL=https://example.com\n");
        var ru = items.Add(p1.Id, new[] { url });
        var lnkItem = ru.Added[0];
        var copy = Path.Combine(w.Data, "Popups", p1.Id, "links", lnkItem.Target);
        T.Ok(File.Exists(copy), "копия ярлыка лежит в данных попапа");
        items.Remove(p1.Id, lnkItem.Id);
        T.Ok(!File.Exists(copy) && File.Exists(url), "удаление ссылки убирает копию, оригинал цел");

        // переименование файла: ссылки во всех попапах следуют
        var e = w.Actions.RenameOriginal(doc, "итог.txt");
        var newDoc = Path.Combine(w.Files, "итог.txt");
        T.Ok(File.Exists(newDoc) && !File.Exists(doc), "файл переименован на диске");
        T.Ok(w.Repo.Load(p1.Id)!.Items.Any(i => i.Target == newDoc) && w.Repo.Load(p2.Id)!.Items.Any(i => i.Target == newDoc), "ссылки обновлены в обоих попапах");
        w.Actions.Undo(e.Id);
        T.Ok(File.Exists(doc) && w.Repo.Load(p2.Id)!.Items.Any(i => i.Target == doc), "отмена возвращает файл и ссылки");
        T.Throws(ErrorCode.NotFound, () => w.Actions.Undo(e.Id), "повторная отмена невозможна");

        T.Throws(ErrorCode.InvalidName, () => w.Actions.RenameOriginal(doc, "a/b.txt"), "переименование: плохое имя");
        File.WriteAllText(Path.Combine(w.Files, "занято.txt"), "x");
        T.Throws(ErrorCode.AlreadyExists, () => w.Actions.RenameOriginal(doc, "занято.txt"), "переименование: имя занято");

        // переименование папки: вложенные ссылки, скрытые и названия
        w.Popups.Update(p1.Id, x => { x.Hide(Path.Combine(dir, "a.txt")); x.SetAlias(Path.Combine(dir, "a.txt"), "Алиас"); });
        w.Actions.RenameOriginal(dir, "Проект2");
        var d2 = Path.Combine(w.Files, "Проект2");
        var pp = w.Repo.Load(p1.Id)!;
        T.Ok(Directory.Exists(d2) && pp.Items.Any(i => i.Target == d2), "папка переименована, ссылка обновлена");
        T.Ok(pp.IsHidden(Path.Combine(d2, "a.txt")) && pp.AliasOf(Path.Combine(d2, "a.txt")) == "Алиас", "скрытые/названия внутри папки обновлены");

        // перемещение
        var dest = Path.Combine(w.Files, "Архив"); Directory.CreateDirectory(dest);
        var m = w.Actions.MoveOriginal(d2, dest);
        T.Ok(Directory.Exists(Path.Combine(dest, "Проект2")), "папка перемещена");
        T.Throws(ErrorCode.InsideItself, () => w.Actions.MoveOriginal(dest, Path.Combine(dest, "Проект2")), "папку нельзя внутрь себя");
        w.Actions.Undo(m.Id);
        T.Ok(Directory.Exists(d2), "перемещение отменено");

        // конфликт имён при перемещении: уникальное имя
        File.WriteAllText(Path.Combine(dest, "итог.txt"), "уже тут");
        File.WriteAllText(doc, "новый");
        var m2 = w.Actions.MoveOriginal(doc, dest);
        T.Ok(m2.To.EndsWith("отчёт.txt") || File.Exists(Path.Combine(dest, "отчёт.txt")), "перемещение файла");
        File.WriteAllText(Path.Combine(w.Files, "отчёт.txt"), "второй");
        var m3 = w.Actions.MoveOriginal(Path.Combine(w.Files, "отчёт.txt"), dest);
        T.Ok(File.Exists(Path.Combine(dest, "отчёт (2).txt")), "при совпадении имени — «(2)», ничего не затирается");

        // корзина программы
        var victim = Path.Combine(w.Files, "удалить.txt"); File.WriteAllText(victim, "v");
        var t = w.Actions.TrashOriginal(victim);
        T.Ok(!File.Exists(victim) && File.Exists(t.To), "«удаление» = в корзину программы");
        w.Actions.Undo(t.Id);
        T.Ok(File.ReadAllText(victim) == "v", "восстановление из корзины");

        // защита
        T.Throws(ErrorCode.ProtectedPath, () => w.Actions.TrashOriginal(Path.Combine(w.Data, "journal.jsonl")), "данные программы не трогаем");
        Directory.CreateDirectory(Path.Combine(w.Root, "Windows"));
        File.WriteAllText(Path.Combine(w.Root, "Windows", "sys.dll"), "x");
        T.Throws(ErrorCode.ProtectedPath, () => w.Actions.RenameOriginal(Path.Combine(w.Root, "Windows", "sys.dll"), "q.dll"), "системная папка защищена");
        Directory.CreateDirectory(Path.Combine(w.Files, "Desktop"));
        T.Throws(ErrorCode.ProtectedPath, () => w.Actions.RenameOriginal(Path.Combine(w.Files, "Desktop"), "D2"), "сам «Рабочий стол» не переименовать");
        T.Throws(ErrorCode.NotFound, () => w.Actions.RenameOriginal(Path.Combine(w.Files, "призрак"), "x"), "несуществующий путь");

        // откат при сбое обновления ссылок: файл не остаётся «осиротевшим»
        T.Ok(w.Journal.Recent(50).Count >= 6, "журнал ведётся");
    }

    static void Launch()
    {
        T.Section("Параметры установщика");
        {
            var cfg = HostCommand.Parse(new[] { "--configure", "--autostart", "on", "--lang", "fr", "--data", "backup" });
            T.Ok(cfg.Action == HostAction.Configure && cfg.Autostart == true && cfg.Lang == "fr" && cfg.DataMode == "backup", "--configure разбирается");
            var bad = HostCommand.Parse(new[] { "--configure", "--lang", "xx", "--data", "rm -rf", "--autostart", "maybe" });
            T.Ok(bad.Lang == "" && bad.DataMode == "keep" && bad.Autostart == null, "неизвестные значения игнорируются");
            T.Ok(HostCommand.Parse(new[] { "--cleanup" }).Purge == false, "--cleanup по умолчанию данные сохраняет");
            T.Ok(HostCommand.Parse(new[] { "--cleanup", "--purge" }).Purge, "--cleanup --purge стирает данные");
            var leg = HostCommand.Parse(new[] { "--open", @"C:\Users\a\Desktop\Папка" });
            T.Ok(leg.Action == HostAction.OpenLegacy && leg.Paths.Count == 1, "ярлык версии 1.x с путём -> OpenLegacy");
            T.Ok(HostCommand.Parse(new[] { "--open", "abc123" }).Action == HostAction.OpenPopup, "ярлык с номером -> OpenPopup");
            T.Ok(HostCommand.Parse(new[] { "--open", "???" }).Action == HostAction.ShowMain, "мусор вместо номера -> главное окно");
            T.Ok(HostCommand.Deserialize(new HostCommand { Action = HostAction.Configure }.Serialize()) == null, "Configure по каналу не принимается");
            T.Ok(HostCommand.Deserialize(new HostCommand { Action = HostAction.OpenLegacy, Paths = { "нет пути" } }.Serialize()) == null, "OpenLegacy без пути отклоняется");
            T.Ok(HostCommand.Parse(new[] { "--configure" }).IsOneShot && HostCommand.Parse(new[] { "--cleanup" }).IsOneShot, "служебные запуски выполняются в своём процессе");
        }

        T.Section("Меню проводника «Создать → Попап»");
        {
            T.Ok(HostCommand.Parse(new[] { "--new" }).Action == HostAction.NewPopup, "--new -> NewPopup");
            T.Ok(HostCommand.Parse(new[] { "--new", @"C:\Users\a\Desktop\New.fpopup" }).Action == HostAction.NewPopup, "--new с путём, который подставляет проводник, тоже NewPopup");
            T.Ok(!HostCommand.Parse(new[] { "--new" }).IsOneShot, "NewPopup выполняется в резидентном процессе");
            var back = HostCommand.Deserialize(new HostCommand { Action = HostAction.NewPopup }.Serialize());
            T.Ok(back != null && back.Action == HostAction.NewPopup, "NewPopup передаётся по каналу");
            T.Ok((int)HostAction.NewPopup == 11 && (int)HostAction.Configure == 10, "новое действие добавлено в конец списка (числа в канале не сдвинулись)");
            T.Ok(HostCommand.Parse(new[] { "--configure", "--explorer", "on" }).ExplorerNew == true, "--configure --explorer on");
            T.Ok(HostCommand.Parse(new[] { "--configure", "--explorer", "off" }).ExplorerNew == false, "--configure --explorer off");
            T.Ok(HostCommand.Parse(new[] { "--configure", "--explorer", "yes" }).ExplorerNew == null, "неизвестное значение --explorer игнорируется");
            T.Ok(HostCommand.Parse(new[] { "--configure", "--lang", "zh" }).Lang == "zh" && HostCommand.Parse(new[] { "--configure", "--lang", "su" }).Lang == "su", "языки zh и su принимаются");
        }

        T.Section("Копия данных при установке");
        {
            var wb = new World();
            var dir = Path.Combine(wb.Data, "FolderPopup");
            Directory.CreateDirectory(Path.Combine(dir, "Popups", "p1"));
            File.WriteAllText(Path.Combine(dir, "settings.json"), "{}");
            File.WriteAllText(Path.Combine(dir, "Popups", "p1", "popup.json"), "data");
            File.WriteAllText(Path.Combine(dir, "Popups", "p1", ".lock"), "");
            var now = new DateTime(2026, 12, 20, 10, 0, 0);

            T.Ok(DataBackup.Run(dir, "keep", now) == null && Directory.Exists(dir), "keep: ничего не происходит");
            var b = DataBackup.Run(dir, "backup", now);
            T.Ok(b != null && File.ReadAllText(Path.Combine(b!, "Popups", "p1", "popup.json")) == "data", "backup: данные скопированы");
            T.Ok(!File.Exists(Path.Combine(b!, "Popups", "p1", ".lock")), "backup: служебный .lock не копируется");
            T.Ok(File.Exists(Path.Combine(dir, "settings.json")), "backup: исходные данные остались");
            var b2 = DataBackup.Run(dir, "backup", now);
            T.Ok(b2 != null && b2 != b && Directory.Exists(b!), "повторная копия получает другое имя, прежняя цела");
            var fr = DataBackup.Run(dir, "fresh", now);
            T.Ok(fr != null && !Directory.Exists(dir) && File.Exists(Path.Combine(fr!, "settings.json")), "fresh: старые данные перенесены в копию, ничего не удалено");
            T.Ok(DataBackup.Run(dir, "fresh", now) == null, "fresh без данных: ничего не делает");
        }

        T.Section("Предел числа элементов");
        {
            var wl = new World();
            var pl = wl.Popups.Create("Много");
            var il = new ItemService(wl.Popups, new DirectResolver(), new FileLinkStore(Path.Combine(wl.Data, "Popups")));
            var many = new List<string>();
            for (int k = 0; k < Popup.MaxItems + 3; k++)
            {
                var ff = Path.Combine(wl.Files, "f" + k + ".txt"); File.WriteAllText(ff, "x"); many.Add(ff);
            }
            var rl = il.Add(pl.Id, many);
            T.Ok(rl.Added.Count == Popup.MaxItems, "добавлено ровно предел: " + rl.Added.Count);
            T.Ok(rl.Failed.Count == 3, "сверх предела три отказа");
            T.Ok(wl.Popups.LoadAll().Popups.First(x => x.Id == pl.Id).Items.Count == Popup.MaxItems, "в файле тоже предел");
            // уже имеющийся элемент принимается и при полном попапе
            var again = il.Add(pl.Id, new[] { many[0] });
            T.Ok(again.Failed.Count == 0 && again.Added.Count == 1, "повтор существующей ссылки не считается превышением");
        }

        T.Section("Запуск и подпись");
        var root = NewTemp();
        var repo = new JsonPopupRepository(Path.Combine(root, "P"), new HmacSigner(Path.Combine(root, ".key")));
        var svc = new PopupService(repo);
        var exe = Path.Combine(root, "tool.exe"); File.WriteAllText(exe, "x");
        var p = svc.Create("Л");
        var items = new ItemService(svc, new DirectResolver(), new FileLinkStore(Path.Combine(root, "P")));
        items.Add(p.Id, new[] { exe });
        var fl = new FakeLauncher();
        var ls = new LaunchService(repo, new FileSystemProbe(), fl, (_, it) => it.Target);
        p = repo.Load(p.Id)!;
        T.Ok(ls.Launch(p, p.Items[0]) == LaunchOutcome.Launched && fl.Calls == 1, "обычный запуск");
        var f = Path.Combine(root, "P", p.Id, "popup.json");
        File.WriteAllText(f, File.ReadAllText(f).Replace("tool", "evil"));
        p = repo.Load(p.Id)!;
        T.Ok(ls.Launch(p, p.Items[0]) == LaunchOutcome.Missing, "после правки файла нет — «не найден»");
        File.WriteAllText(Path.Combine(root, "evil.exe"), "x");
        T.Ok(ls.Launch(p, p.Items[0]) == LaunchOutcome.NeedsConfirmation && fl.Calls == 1, "правка вне программы → нужно подтверждение, процесс не запущен");
        T.Ok(ls.Launch(p, p.Items[0], confirmed: true) == LaunchOutcome.Launched, "подтверждённый запуск");
        ls.Trust(p);
        T.Ok(ls.Launch(p, p.Items[0]) == LaunchOutcome.Launched && fl.Calls == 3, "после доверия подтверждение не нужно");
    }

    static void ManagedOps()
    {
        T.Section("ManagedFileOperations");
        var d = NewTemp();
        var ops = new ManagedFileOperations();
        var a = Path.Combine(d, "a"); Directory.CreateDirectory(a); File.WriteAllText(Path.Combine(a, "f"), "1");
        var b = Path.Combine(d, "b");
        ops.Move(a, b);
        T.Ok(File.Exists(Path.Combine(b, "f")) && !Directory.Exists(a), "перемещение папки");
        Directory.CreateDirectory(a);
        try { ops.Move(a, b); T.Ok(false, "назначение существует → ошибка"); }
        catch (IOException) { T.Ok(true, "назначение существует → ошибка, ничего не затёрто"); }
        T.Ok(File.Exists(Path.Combine(b, "f")), "содержимое назначения цело");
    }

    static void HostCmd()
    {
        T.Section("HostCommand");
        T.Ok(HostCommand.Parse(new string[0]).Action == HostAction.ShowMain, "без аргументов → показать главное окно");
        var o = HostCommand.Parse(new[] { "--open", "ab12cd34", @"C:\a.txt", @"C:\b.txt" });
        T.Ok(o.Action == HostAction.OpenPopup && o.PopupId == "ab12cd34" && o.Paths.Count == 2, "--open с файлами");
        T.Ok(HostCommand.Parse(new[] { "--open", @"C:\Old\Folder" }).Action == HostAction.OpenLegacy, "ярлык 1.x с путём → импорт папки");
        T.Ok(HostCommand.Parse(new[] { "--open", "../x" }).Action == HostAction.ShowMain, "неверный номер отвергнут");
        T.Ok(HostCommand.Parse(new[] { "--props" }).Action == HostAction.None, "--props без пути → ничего");
        T.Ok(HostCommand.Parse(new[] { "--pin-taskbar" }).Action == HostAction.None, "закрепление на панели задач больше не выполняется");
        T.Ok(HostCommand.Parse(new[] { "--cleanup" }).IsOneShot, "--cleanup выполняется в своём процессе");

        var rt = HostCommand.Deserialize(o.Serialize());
        T.Ok(rt != null && rt.PopupId == o.PopupId && rt.Paths.Count == 2, "обмен по каналу туда и обратно");
        T.Ok(HostCommand.Deserialize("мусор") == null, "мусор из канала отвергнут");
        T.Ok(HostCommand.Deserialize("{\"Action\":2,\"PopupId\":\"..\\\\x\"}") == null, "открытие с неверным номером отвергнуто");
        T.Ok(HostCommand.Deserialize("{\"Action\":7}") == null, "Cleanup по каналу не принимается");
        T.Ok(HostCommand.Deserialize("{\"Action\":99}") == null, "неизвестное действие отвергнуто");
        T.Ok(HostCommand.Deserialize("{\"Action\":3,\"Paths\":[]}") == null, "Свойства без пути отвергнуты");
    }

    static void Vault()
    {
        T.Section("Хранилище оригиналов");
        var w = new World();
        var vroot = Path.Combine(w.Root, "FolderPopupVault");
        var vault = new VaultService(() => vroot, w.Actions, new FileSystemProbe());
        var doc = Path.Combine(w.Files, "заметка.txt"); File.WriteAllText(doc, "x");
        var p = w.Popups.Create("Работа");
        var items = new ItemService(w.Popups, new DirectResolver(), new FileLinkStore(Path.Combine(w.Data, "Popups")));
        // в корне хранилища нет «Работа»: папка создаётся сама
        items.Add(p.Id, new[] { doc });
        var e = vault.Store(doc, "Работа");
        var inVault = Path.Combine(vroot, "Работа", "заметка.txt");
        T.Ok(File.Exists(inVault) && !File.Exists(doc), "файл ушёл в папку попапа");
        T.Ok(w.Repo.Load(p.Id)!.Items[0].Target == inVault, "ссылка в попапе обновилась");
        T.Ok(vault.IsInVault(inVault) && !vault.IsInVault(doc), "IsInVault различает места");

        vault.RenamePopupFolder("Работа", "Работа2");
        var moved = Path.Combine(vroot, "Работа2", "заметка.txt");
        T.Ok(File.Exists(moved) && w.Repo.Load(p.Id)!.Items[0].Target == moved, "переименование попапа: папка и ссылки следуют");
        T.Ok(vault.RenamePopupFolder("Нет такого", "Х") == null, "папки нет: переименовывать нечего");

        vault.Return(moved, w.Files);
        T.Ok(File.Exists(doc) && w.Repo.Load(p.Id)!.Items[0].Target == doc, "возврат на стол восстанавливает файл и ссылку");
        T.Ok(Directory.Exists(Path.Combine(vroot, "Работа2")), "папка попапа остаётся на диске");
        T.Throws(ErrorCode.NotFound, () => w.Actions.Undo(e.Id), "устаревшая операция не отменяется вслепую");

        // возврат с удалением записи из попапа и отмена, которая возвращает и файл, и запись
        var a = Path.Combine(w.Files, "а.txt"); var b = Path.Combine(w.Files, "б.txt"); var c = Path.Combine(w.Files, "в.txt");
        foreach (var f in new[] { a, b, c }) File.WriteAllText(f, "x");
        var q = w.Popups.Create("Учёба");
        items.Add(q.Id, new[] { a, b, c });
        var idB = w.Repo.Load(q.Id)!.Items[1].Id;
        vault.Store(b, "Учёба");
        var inV = Path.Combine(vroot, "Учёба", "б.txt");
        var ret = vault.Return(inV, w.Files, detach: true);
        var after = w.Repo.Load(q.Id)!;
        T.Ok(File.Exists(b) && after.Items.Count == 2 && after.Find(idB) == null, "возврат с detach убирает запись из попапа");
        w.Actions.Undo(ret.Id);
        var back = w.Repo.Load(q.Id)!;
        T.Ok(File.Exists(inV) && !File.Exists(b), "отмена возвращает файл в папку попапа");
        T.Ok(back.Items.Count == 3 && back.Items[1].Id == idB && back.Items[1].Target == inV, "отмена возвращает запись на прежнюю позицию");
        w.Actions.Undo(vault.Return(inV, w.Files, detach: true).Id);
        T.Ok(w.Repo.Load(q.Id)!.Items.Count(i => i.Id == idB) == 1, "повторный цикл не плодит дубли");
    }
}
