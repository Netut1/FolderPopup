using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using FolderPopup.Application;

namespace FolderPopup.Infrastructure.Windows
{
    /// <summary>
    /// Приложения меню «Пуск» через папку shell:AppsFolder (то же, что видит «Пуск»).
    /// Без PowerShell: нет запуска постороннего процесса и нет зависаний на ReadToEnd.
    /// Перебор идёт в отдельном STA-потоке с таймаутом; если оболочка зависла, зависнет только этот поток, а не окно.
    /// </summary>
    public sealed class StartAppsCatalog : IStartAppsCatalog
    {
        public const string Prefix = "shell:AppsFolder\\";
        readonly TimeSpan _timeout;
        readonly object _gate = new object();
        List<StartAppInfo>? _cache;

        public StartAppsCatalog(TimeSpan? timeout = null) { _timeout = timeout ?? TimeSpan.FromSeconds(30); }

        public static string ParsingName(string appId) => Prefix + appId;

        public IReadOnlyList<StartAppInfo> List(bool refresh = false)
        {
            lock (_gate)
            {
                if (_cache != null && !refresh) return _cache;
                var res = RunWithTimeout(Enumerate) ?? new List<StartAppInfo>();
                var sorted = res.GroupBy(a => a.AppId, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                                .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (sorted.Count > 0) _cache = sorted;   // пустой результат не кэшируем: попробуем ещё раз
                return sorted;
            }
        }

        public StartAppInfo? FindByName(string name) =>
            List().FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.CurrentCultureIgnoreCase));

        public bool Exists(string appId)
        {
            if (string.IsNullOrWhiteSpace(appId) || appId.IndexOfAny(new[] { '\0', '\r', '\n' }) >= 0) return false;
            // не успели проверить — это не «не найдено»: на слабом компьютере ярлык не должен бледнеть
            return RunWithTimeout<bool?>(() =>
            {
                var iid = Native.IID_IShellItem;
                if (Native.SHCreateItemFromParsingName(ParsingName(appId), IntPtr.Zero, ref iid, out var o) != 0) return false;
                Native.Release(o);
                return true;
            }, TimeSpan.FromSeconds(3)) ?? true;
        }

        T? RunWithTimeout<T>(Func<T> work, TimeSpan? limit = null)
        {
            T? result = default;
            Exception? error = null;
            var t = new Thread(() => { try { result = work(); } catch (Exception ex) { error = ex; } })
            { IsBackground = true, Name = "StartApps" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            if (!t.Join(limit ?? _timeout)) return default;   // поток остаётся фоновым и не мешает выходу
            return error == null ? result : default;
        }

        // куда ведёт ярлык «Пуска»; у приложений Store пусто
        static string TargetOf(IShellItem item)
        {
            if (item is not IShellItem2 item2) return "";   // тот же объект, освобождается вместе с item
            var key = IconNative.TargetParsingPath;
            return item2.GetString(ref key, out var p) == 0 ? Native.TakeString(p) ?? "" : "";
        }

        static List<StartAppInfo> Enumerate()
        {
            var list = new List<StartAppInfo>();
            var iidItem = Native.IID_IShellItem;
            if (Native.SHCreateItemFromParsingName("shell:AppsFolder", IntPtr.Zero, ref iidItem, out var rootObj) != 0) return list;
            var root = (IShellItem)rootObj;
            IntPtr pEnum = IntPtr.Zero;
            object? enumObj = null;
            try
            {
                var bhid = Native.BHID_EnumItems;
                var riid = Native.IID_IEnumShellItems;
                if (root.BindToHandler(IntPtr.Zero, ref bhid, ref riid, out pEnum) != 0 || pEnum == IntPtr.Zero) return list;
                enumObj = System.Runtime.InteropServices.Marshal.GetObjectForIUnknown(pEnum);
                var en = (IEnumShellItems)enumObj;
                while (en.Next(1, out var item, out var fetched) == 0 && fetched == 1)
                {
                    try
                    {
                        item.GetDisplayName(Native.SIGDN_NORMALDISPLAY, out var pName);
                        item.GetDisplayName(Native.SIGDN_PARENTRELATIVEPARSING, out var pId);
                        var name = Native.TakeString(pName);
                        var id = Native.TakeString(pId);
                        if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(id))
                        {
                            var target = TargetOf(item);
                            list.Add(new StartAppInfo(name!, id!, target,
                                                      isJunk: AppRules.IsJunk(name!, id!, target, FileCheck.IsDeadTarget(target))));
                        }
                    }
                    finally { Native.Release(item); }
                }
            }
            finally
            {
                if (pEnum != IntPtr.Zero) System.Runtime.InteropServices.Marshal.Release(pEnum);
                Native.Release(enumObj);
                Native.Release(root);
            }
            return list;
        }
    }
}
