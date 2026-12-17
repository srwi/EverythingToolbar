using EverythingToolbar.Core.Data;
using EverythingToolbar.Search;

namespace EverythingToolbar.ViewModels
{
    public sealed class SearchResultPreviewPaneViewModel
    {
        private readonly SearchCommands _commands;

        public ISettings Settings { get; }

        public SearchResultPreviewPaneViewModel(ISettings settings, SearchCommands commands)
        {
            Settings = settings;
            _commands = commands;
        }

        internal void Execute(ResultAction action, SearchResultItem result) => _commands.Execute(action, result);
    }
}
