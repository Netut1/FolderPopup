using System;
using System.Collections.Generic;
using System.Linq;
using FolderPopup.Domain;

namespace FolderPopup.Application
{
    public enum SafetyVerdict { Allowed, DriveRoot, SystemLocation, ProtectedFolderItself, OwnData }

    /// <summary>
    /// Что программе нельзя двигать/переименовывать/удалять ни при каких условиях: корни дисков,
    /// Windows, Program Files, корень профиля, сами «Рабочий стол»/«Документы» и данные самой программы.
    /// Чистая логика: список мест передаёт слой Windows.
    /// </summary>
    public sealed class PathSafetyPolicy
    {
        readonly string[] _protectedTrees;     // само место и всё внутри
        readonly string[] _protectedExact;     // только сама папка, внутри можно
        readonly string _ownData;

        public PathSafetyPolicy(IEnumerable<string> protectedTrees, IEnumerable<string> protectedExact, string ownDataDir)
        {
            _protectedTrees = protectedTrees.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
            _protectedExact = protectedExact.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
            _ownData = ownDataDir;
        }

        public SafetyVerdict Check(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return SafetyVerdict.DriveRoot;
            if (PathKey.IsDriveRoot(path) || PathKey.Parent(path) == null) return SafetyVerdict.DriveRoot;
            if (!string.IsNullOrEmpty(_ownData) && PathKey.IsInside(path, _ownData)) return SafetyVerdict.OwnData;
            foreach (var t in _protectedTrees) if (PathKey.IsInside(path, t)) return SafetyVerdict.SystemLocation;
            // «чужая» папка выше защищённой (например, весь диск C:\Users) тоже нельзя
            foreach (var t in _protectedTrees) if (PathKey.IsInside(t, path)) return SafetyVerdict.SystemLocation;
            foreach (var e in _protectedExact) if (PathKey.Equal(path, e) || PathKey.IsInside(e, path)) return SafetyVerdict.ProtectedFolderItself;
            return SafetyVerdict.Allowed;
        }

        public bool IsAllowed(string path) => Check(path) == SafetyVerdict.Allowed;
    }
}
