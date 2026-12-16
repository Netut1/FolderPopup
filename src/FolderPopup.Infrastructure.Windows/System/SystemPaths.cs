using System;
using System.Collections.Generic;
using System.IO;
using FolderPopup.Application;

namespace FolderPopup.Infrastructure.Windows
{
    /// <summary>Какие места Windows программа не трогает: политика безопасности путей для этой машины.</summary>
    public static class SystemPaths
    {
        public static PathSafetyPolicy CreatePolicy(string ownDataDir)
        {
            string F(Environment.SpecialFolder f) => Environment.GetFolderPath(f);

            // место и всё, что внутри
            var trees = new List<string>
            {
                F(Environment.SpecialFolder.Windows),
                F(Environment.SpecialFolder.System),
                F(Environment.SpecialFolder.SystemX86),
                F(Environment.SpecialFolder.ProgramFiles),
                F(Environment.SpecialFolder.ProgramFilesX86),
                F(Environment.SpecialFolder.CommonProgramFiles),
                F(Environment.SpecialFolder.CommonApplicationData)      // ProgramData
            };
            var sysDrive = Path.GetPathRoot(F(Environment.SpecialFolder.Windows)) ?? "C:\\";
            trees.Add(Path.Combine(sysDrive, "Recovery"));
            trees.Add(Path.Combine(sysDrive, "$Recycle.Bin"));
            trees.Add(Path.Combine(sysDrive, "System Volume Information"));

            // только сама папка; внутри можно работать
            var exact = new List<string>
            {
                F(Environment.SpecialFolder.UserProfile),
                F(Environment.SpecialFolder.DesktopDirectory),
                F(Environment.SpecialFolder.CommonDesktopDirectory),
                F(Environment.SpecialFolder.MyDocuments),
                F(Environment.SpecialFolder.MyPictures),
                F(Environment.SpecialFolder.MyMusic),
                F(Environment.SpecialFolder.MyVideos),
                F(Environment.SpecialFolder.ApplicationData),
                F(Environment.SpecialFolder.LocalApplicationData),
                F(Environment.SpecialFolder.Programs),
                F(Environment.SpecialFolder.StartMenu)
            };
            var dl = KnownFolder(Native.FOLDERID_Downloads);
            if (dl != null) exact.Add(dl);

            return new PathSafetyPolicy(trees, exact, ownDataDir);
        }

        static string? KnownFolder(Guid id)
        {
            try
            {
                if (Native.SHGetKnownFolderPath(id, 0, IntPtr.Zero, out var p) == 0) return Native.TakeString(p);
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
            return null;
        }
    }
}
