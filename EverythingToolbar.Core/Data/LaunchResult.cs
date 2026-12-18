namespace EverythingToolbar.Core.Data
{
    public abstract record LaunchTarget(string Name, string LaunchPath);

    public sealed record ApplicationEntry(string Name, string LaunchPath, string? AppId)
        : LaunchTarget(Name, LaunchPath);

    public sealed record SettingsEntry(string Name, string LaunchPath, string Keywords, string Icon = "\uE713")
        : LaunchTarget(Name, LaunchPath);

    public sealed record LaunchResult(LaunchTarget Entry, string HighlightedTitle) : SearchResultItem
    {
        public override ResultKind Kind => Entry is SettingsEntry ? ResultKind.WindowsSetting : ResultKind.Application;
        public override string DisplayName => Entry.Name;
        public override string HighlightedName => HighlightedTitle;
    }
}
