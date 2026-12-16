namespace FolderPopup.Domain
{
    /// <summary>Тип элемента попапа. В popup.json хранится строкой в нижнем регистре (см. Infrastructure).</summary>
    public enum ItemKind
    {
        File,
        Folder,
        App,
        /// <summary>Копия ярлыка, у которого нет обычного пути (хранится внутри данных попапа).</summary>
        Link,
        /// <summary>Приложение из меню «Пуск» (Store/UWP), Target = AppUserModelID.</summary>
        StartApp
    }
}
