namespace EverythingToolbar.Core.Data
{
    public abstract record SearchResultItem
    {
        public abstract string DisplayName { get; }
        public abstract string HighlightedName { get; }
    }
}
