namespace EverythingToolbar.ViewModels
{
    public sealed class FilterSelectorViewModel(FilterProvider filterProvider)
    {
        public FilterProvider FilterProvider { get; } = filterProvider;
    }
}
