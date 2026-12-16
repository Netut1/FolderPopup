using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace FolderPopup.Infrastructure.Windows
{
    public sealed class ShellLinkData
    {
        public string Target { get; set; } = "";
        public string Arguments { get; set; } = "";
        public string WorkingDirectory { get; set; } = "";
        public string IconPath { get; set; } = "";
        public int IconIndex { get; set; }
        public string Description { get; set; } = "";
    }

    /// <summary>
    /// Чтение и запись .lnk через IShellLink. Заменяет WScript.Shell: тот создавался через dynamic без освобождения COM-объектов
    /// и блокируется некоторыми политиками безопасности.
    /// </summary>
    public static class ShellLink
    {
        const int Max = 1024;

        public static ShellLinkData? Read(string lnkPath)
        {
            object? obj = null;
            try
            {
                obj = new CShellLink();
                ((IPersistFile)obj).Load(lnkPath, 0 /* STGM_READ */);
                var link = (IShellLinkW)obj;
                var d = new ShellLinkData();
                var sb = new StringBuilder(Max);
                link.GetPath(sb, Max, IntPtr.Zero, 0); d.Target = sb.ToString();
                sb.Clear(); link.GetArguments(sb, Max); d.Arguments = sb.ToString();
                sb.Clear(); link.GetWorkingDirectory(sb, Max); d.WorkingDirectory = sb.ToString();
                sb.Clear(); link.GetDescription(sb, Max); d.Description = sb.ToString();
                sb.Clear(); link.GetIconLocation(sb, Max, out var idx); d.IconPath = sb.ToString(); d.IconIndex = idx;
                return d;
            }
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or InvalidCastException)
            {
                return null;
            }
            finally { Native.Release(obj); }
        }

        /// <summary>Пишет ярлык через временный файл: Проводник никогда не увидит наполовину записанный .lnk.</summary>
        public static void Write(string lnkPath, ShellLinkData data)
        {
            var dir = Path.GetDirectoryName(lnkPath)!;
            Directory.CreateDirectory(dir);
            var tmp = Path.Combine(dir, "." + Guid.NewGuid().ToString("N") + ".tmp.lnk");
            object? obj = null;
            try
            {
                obj = new CShellLink();
                var link = (IShellLinkW)obj;
                link.SetPath(data.Target);
                if (data.Arguments.Length > 0) link.SetArguments(data.Arguments);
                if (data.WorkingDirectory.Length > 0 && Directory.Exists(data.WorkingDirectory)) link.SetWorkingDirectory(data.WorkingDirectory);
                if (data.Description.Length > 0) link.SetDescription(data.Description);
                if (data.IconPath.Length > 0) link.SetIconLocation(data.IconPath, data.IconIndex);
                ((IPersistFile)obj).Save(tmp, true);
            }
            catch
            {
                try { File.Delete(tmp); } catch { }
                throw;
            }
            finally { Native.Release(obj); }

            try { File.Move(tmp, lnkPath, true); }
            catch { try { File.Delete(tmp); } catch { } throw; }
        }

        /// <summary>Сообщить Проводнику, что изменился только этот ярлык и рабочий стол. Кэш иконок системы не сбрасываем.</summary>
        public static void NotifyChanged(string lnkPath, string desktopDir)
        {
            try
            {
                Native.SHChangeNotify(unchecked((int)Native.SHCNE_UPDATEITEM), Native.SHCNF_PATHW, lnkPath, IntPtr.Zero);
                Native.SHChangeNotify(unchecked((int)Native.SHCNE_UPDATEDIR), Native.SHCNF_PATHW, desktopDir, IntPtr.Zero);
            }
            catch { /* уведомление необязательно */ }
        }
    }
}
