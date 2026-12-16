# Folder Popup 2.0 — рефакторинг, этапы 1–2 (ядро и слой Windows)

Этап 1: чистое ядро без WPF и Windows API, тестируется на любой ОС (76 проверок).
Этап 2: слой Windows (COM/Shell/Authenticode). Он собирается, но на Windows ещё не запускался: проверьте у себя (см. ниже).

    src/FolderPopup.Domain          правила: Popup, PopupItem, PathKey, PopupName (без IO)
    src/FolderPopup.Application     сценарии и порты: PopupService, ItemService, FileActionService, LaunchService, PathSafetyPolicy
    src/FolderPopup.Infrastructure  реализации без Windows API: JsonPopupRepository, журнал, ManagedFileOperations, HmacSigner
    src/FolderPopup.Infrastructure.Windows  оболочка Windows: IShellLink, «Пуск» (AppsFolder), иконки, мониторы/DPI, запуск, обновления
    tests/FolderPopup.Tests         консольный раннер (без NuGet): dotnet run --project tests/FolderPopup.Tests

Зависимости: Infrastructure(.Windows) -> Application -> Domain. Обратных нет.

## Слой Windows (этап 2)
- Ярлыки рабочего стола: IShellLink (COM), метка владельца `FolderPopup:<id>` в описании. Чужие .lnk не перезаписываются, закреплённые на панели задач копии не трогаются.
- «Пуск»: перебор shell:AppsFolder в STA-потоке с таймаутом (без PowerShell). Иконки: IShellItemImageFactory в отдельном потоке с таймаутом и повторами; HBITMAP в SafeHandle.
- Мониторы: рабочая область и DPI монитора под курсором (раньше учитывался только основной).
- SystemPaths: список защищённых мест (Windows, Program Files, ProgramData, профиль, «Рабочий стол», «Документы», «Загрузки» и т.д.).
- Запуск: ShellExecute; аргументы и рабочая папка только у программ; управляющие символы отклоняются.
- Обновления: GitHub API, SHA-256 из релиза обязателен, только https://github.com, личная папка со случайным именем, Authenticode (WinVerifyTrust): неверная подпись = отказ, подписи нет = можно только при совпавшем SHA-256. Автозапуска нет.
- LegacyCleanup: убирает остаток реестрового приёма версии 1.x из меню Проводника. В версии 2 закрепление на панель задач через реестр удалено.

Что проверить на Windows: `dotnet build FolderPopup.slnx`, `dotnet run --project tests/FolderPopup.Tests`. Реальное поведение COM, иконок, мониторов и подписи я на Linux проверить не мог.

## Данные
- popup.json совместим со старым форматом (Id/Name/Version/Items/Hidden/Aliases, Kind строкой). Добавлено поле Revision.
- Запись: блокировка между процессами -> проверка Revision -> временный файл с уникальным именем -> File.Replace с .bak.
- Битый файл: копия в popup.json.corrupt-*, данные из .bak, пользователю возвращается список проблем.
- Подпись popup.json (HMAC-SHA256): замечает правку вне программы. От вредоносной программы того же пользователя не защищает.

## Оригиналы на диске
Только через FileActionService: проверка пути (PathSafetyPolicy) -> операция -> журнал -> Undo.
Переименование и перемещение обновляют ссылки во всех попапах (элементы, скрытые, свои названия).
Удаления навсегда нет: «удалить» = в корзину программы, Undo возвращает.

## Следующие этапы
2. (сделано, см. выше) Infrastructure.Windows.
3. Фоновый процесс (трей) + named pipe, ручная композиция (без DI-контейнера), MVVM, окна на ViewModel, единый стиль меню (TextBox, системное меню, трей).
4. UX: клавиатура и UI Automation в попапе, асинхронные размеры/иконки, лимит 300 с индикатором.
5. Инсталлятор, ReadyToRun, миграция 1.x -> 2.0, финальный аудит.
