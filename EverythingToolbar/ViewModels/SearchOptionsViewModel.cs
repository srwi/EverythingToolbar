using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using EverythingToolbar.Properties;

namespace EverythingToolbar.ViewModels
{
    public sealed class SearchOptionViewModel(SearchOptionDefinition option, ISettings settings) : ObservableObject
    {
        public string Label =>
            Resources.ResourceManager.GetString(option.LabelKey, Resources.Culture) ?? option.LabelKey;
        public string Setting => option.Setting;
        public bool IsEnabled => option.IsEnabled?.Invoke(settings) ?? true;

        public bool IsChecked
        {
            get => option.Read(settings);
            set
            {
                if (IsEnabled)
                    option.Write(settings, value);
            }
        }

        internal void Refresh()
        {
            OnPropertyChanged(nameof(IsChecked));
            OnPropertyChanged(nameof(IsEnabled));
        }
    }

    public sealed class SearchOptionsViewModel
    {
        private readonly SearchState _state;
        private readonly ISettings _settings;
        private readonly Dictionary<SearchOptionDefinition, SearchOptionViewModel> _items = [];

        public SearchOptionsViewModel(SearchState state, ISettings settings)
        {
            _state = state;
            _settings = settings;
            settings.PropertyChanged += OnSettingsChanged;
        }

        private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (_items.Keys.Any(option => option.Setting == e.PropertyName))
            {
                foreach (var item in _items.Values)
                    item.Refresh();
            }
        }

        private SearchOptionViewModel GetItem(SearchOptionDefinition option)
        {
            if (!_items.TryGetValue(option, out var item))
                _items.Add(option, item = new SearchOptionViewModel(option, _settings));
            return item;
        }

        public IEnumerable<SearchOptionViewModel[]> Groups =>
            _state
                .Provider.Descriptor.SearchOptionGroups.Select(group =>
                    group.AvailableOptions.Select(GetItem).ToArray()
                )
                .Where(group => group.Length > 0);

        public bool TryToggle(Key key)
        {
            string? setting = key switch
            {
                Key.I => nameof(ISettings.IsMatchCase),
                Key.B => nameof(ISettings.IsMatchWholeWord),
                Key.U => nameof(ISettings.IsMatchPath),
                Key.R => nameof(ISettings.IsRegExEnabled),
                _ => null,
            };
            if (setting == null || _state.Provider.Descriptor.FindOption(setting) is not { } option)
                return false;

            var item = GetItem(option);
            if (!item.IsEnabled)
                return false;

            item.IsChecked = !item.IsChecked;
            return true;
        }
    }
}
