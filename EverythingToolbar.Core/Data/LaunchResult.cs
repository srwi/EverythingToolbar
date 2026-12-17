namespace EverythingToolbar.Core.Data
{
    public abstract record LaunchTarget(string Name, string LaunchPath);

    public sealed record ApplicationEntry(string Name, string LaunchPath, string? AppId)
        : LaunchTarget(Name, LaunchPath);

    public sealed record SettingsEntry(string Name, string LaunchPath, string Keywords)
        : LaunchTarget(Name, LaunchPath);

    public sealed record LaunchResult(LaunchTarget Entry, string HighlightedTitle, string Description)
        : SearchResultItem
    {
        public override string Subtitle => Description;
        public override string DisplayName => Entry.Name;
        public override string HighlightedName => HighlightedTitle;
    }
}
