namespace EverythingToolbar.Core.Data
{
    public abstract record StartMenuEntry(string Name, string LaunchPath);

    public sealed record ApplicationEntry(string Name, string LaunchPath, string? AppId)
        : StartMenuEntry(Name, LaunchPath);

    public sealed record SettingsEntry(string Name, string LaunchPath, string Keywords)
        : StartMenuEntry(Name, LaunchPath);

    public sealed record StartMenuResult(StartMenuEntry Entry, string HighlightedTitle) : SearchResultItem
    {
        public override string DisplayName => Entry.Name;
        public override string HighlightedName => HighlightedTitle;
    }
}
