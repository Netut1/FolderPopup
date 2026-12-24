using System;
using System.IO;
using System.ComponentModel;
using System.Runtime.InteropServices;
using FolderPopup.Application;
using FolderPopup.Domain;

namespace FolderPopup.Presentation;

/// <summary>Текст ошибки для человека. Ядро отдаёт коды, формулировки и перевод живут здесь.</summary>
public static class ErrorText
{
    public static string Of(Exception ex) => ex switch
    {
        OperationException oe => Of(oe),
        DomainException de => Domain(de),
        UnauthorizedAccessException => L.T("ui.no_access_to_the_file_or_folder"),
        IOException => L.T("ui.error.io"),
        Win32Exception or COMException => L.T("ui.error.windows"),
        _ => L.T("ui.error.unexpected")
    };

    static string Domain(DomainException error) => error.Code switch
    {
        DomainErrorCode.InvalidName => L.T("ui.error.domain_invalid_name"),
        DomainErrorCode.ItemNotFound => L.T("ui.error.domain_item_not_found"),
        _ => L.T("ui.error.unexpected")
    };

    static string Of(OperationException e) => e.Code switch
    {
        ErrorCode.InvalidName => L.T("ui.the_name_must_not_be_empty_or_contain_the_characters"),
        ErrorCode.NameTaken => L.T("ui.a_popup_with_this_name_already_exists"),
        ErrorCode.NotFound => L.T("ui.error.not_found.prefix") + " " + Tail(e.Message),
        ErrorCode.AlreadyExists => L.T("ui.a_file_or_folder_with_this_name_already_exists_there") + " " + Tail(e.Message),
        ErrorCode.ProtectedPath => L.T("ui.this_is_a_protected_location_and_cannot_be_changed_from_the_program") + " " + Tail(e.Message),
        ErrorCode.InsideItself => L.T("ui.a_folder_cannot_be_moved_into_itself"),
        ErrorCode.NotAllowedForKind => L.T("ui.this_action_is_not_available_for_this_item"),
        ErrorCode.Concurrency => L.T("ui.the_data_was_just_changed_in_another_window_please_repeat_the_action"),
        ErrorCode.Corrupt => L.T("ui.the_data_file_is_damaged"),
        ErrorCode.Unverified => L.T("ui.the_data_file_was_changed_outside_the_program"),
        ErrorCode.Io => L.T("ui.error.io"),
        _ => L.T("ui.error.unexpected")
    };

    // в сообщении ядра путь идёт после двоеточия
    static string Tail(string msg)
    {
        int i = msg.IndexOf(": ", StringComparison.Ordinal);
        return i >= 0 ? msg.Substring(i + 2) : "";
    }
}
