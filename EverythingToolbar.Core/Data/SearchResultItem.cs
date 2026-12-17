namespace EverythingToolbar.Core.Data
{
    public abstract record SearchResultItem
    {
        public abstract string DisplayName { get; }
        public abstract string HighlightedName { get; }
        public abstract ResultKind Kind { get; }
    }

    public enum ResultKind
    {
        File,
        Folder,
        Application,
        WindowsSetting,
    }

    public enum ResultColumn
    {
        Name,
        Type,
        Path,
        Size,
        Extension,
        DateModified,
    }
}
