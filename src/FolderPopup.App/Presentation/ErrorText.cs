using System;
using System.IO;
using FolderPopup.Application;
using FolderPopup.Domain;

namespace FolderPopup.Presentation;

/// <summary>Текст ошибки для человека. Ядро отдаёт коды, формулировки и перевод живут здесь.</summary>
public static class ErrorText
{
    public static string Of(Exception ex) => ex switch
    {
        OperationException oe => Of(oe),
        DomainException de => de.Message,
        UnauthorizedAccessException => L.T("Нет доступа к файлу или папке."),
        IOException io => io.Message,
        _ => ex.Message
    };

    static string Of(OperationException e) => e.Code switch
    {
        ErrorCode.InvalidName => L.T("Название не должно быть пустым и содержать символы \\ / : * ? \" < > |"),
        ErrorCode.NameTaken => L.T("Попап с таким названием уже есть."),
        ErrorCode.NotFound => L.T("Не найдено:") + " " + Tail(e.Message),
        ErrorCode.AlreadyExists => L.T("Там уже есть файл или папка с таким именем.") + " " + Tail(e.Message),
        ErrorCode.ProtectedPath => L.T("Это защищённое место, его нельзя менять из программы.") + " " + Tail(e.Message),
        ErrorCode.InsideItself => L.T("Нельзя переместить папку внутрь самой себя."),
        ErrorCode.NotAllowedForKind => L.T("Для этого элемента действие недоступно."),
        ErrorCode.Concurrency => L.T("Данные только что изменились в другом окне. Повторите действие."),
        ErrorCode.Corrupt => L.T("Файл данных повреждён."),
        ErrorCode.Unverified => L.T("Файл данных изменён вне программы."),
        _ => e.Message
    };

    // в сообщении ядра путь идёт после двоеточия
    static string Tail(string msg)
    {
        int i = msg.IndexOf(": ", StringComparison.Ordinal);
        return i >= 0 ? msg.Substring(i + 2) : "";
    }
}
