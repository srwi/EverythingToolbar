namespace EverythingToolbar.Core.Data
{
    public abstract record SearchResultItem
    {
        public abstract string DisplayName { get; }
        public abstract string HighlightedName { get; }
        public abstract string Subtitle { get; }
        public virtual string HighlightedSubtitle => Subtitle;
        public virtual string Summary => Subtitle;
        public virtual FileMetadata? FileDetails => null;
    }
}
