using System;
using System.IO;
using System.Security.Cryptography;

namespace FolderPopup.Infrastructure
{
    public interface IContentSigner
    {
        string Sign(byte[] content);
        bool Verify(byte[] content, string signature);
    }

    /// <summary>
    /// HMAC-SHA256 с ключом на пользователя (случайные 32 байта в файле данных программы).
    /// Назначение: заметить, что popup.json изменили вне программы (ручная правка, облачная синхронизация, «тихая» подмена).
    /// Это не защита от вредоносной программы того же пользователя: она может прочитать ключ.
    /// </summary>
    public sealed class HmacSigner : IContentSigner
    {
        readonly byte[] _key;

        public HmacSigner(string keyFile)
        {
            if (File.Exists(keyFile))
            {
                var k = File.ReadAllBytes(keyFile);
                if (k.Length == 32) { _key = k; return; }
            }
            _key = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(_key);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(keyFile))!);
            var tmp = keyFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllBytes(tmp, _key);
            try { File.Move(tmp, keyFile); }
            catch (IOException)
            {
                // другой процесс успел раньше: берём его ключ
                File.Delete(tmp);
                _key = File.ReadAllBytes(keyFile);
            }
        }

        public string Sign(byte[] content)
        {
            using var h = new HMACSHA256(_key);
            return Convert.ToBase64String(h.ComputeHash(content));
        }

        public bool Verify(byte[] content, string signature)
        {
            byte[] expected, given;
            try { expected = Convert.FromBase64String(Sign(content)); given = Convert.FromBase64String(signature.Trim()); }
            catch (FormatException) { return false; }
            return CryptographicOperations.FixedTimeEquals(expected, given);
        }
    }
}
