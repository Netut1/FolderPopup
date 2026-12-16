using System;

namespace FolderPopup.Application
{
    /// <summary>Код ошибки. Текст для пользователя подбирает слой интерфейса (локализация не в ядре).</summary>
    public enum ErrorCode
    {
        InvalidName, NameTaken, NotFound, AlreadyExists, ProtectedPath, InsideItself,
        NotAllowedForKind, Concurrency, Io, Corrupt, Unverified
    }

    public sealed class OperationException : Exception
    {
        public OperationException(ErrorCode code, string message, Exception? inner = null) : base(message, inner) { Code = code; }
        public ErrorCode Code { get; }
    }
}
