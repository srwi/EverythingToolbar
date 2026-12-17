using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using EverythingToolbar.Core.Data;

namespace EverythingToolbar.App.Services
{
    public class FilterProvider : ObservableObject
    {
        private readonly DefaultFilterProvider _defaultLoader;
        private readonly EverythingFilterProvider _everythingLoader;
        private readonly ISettings _settings;
        private readonly Filter _startMenu;

        // Cached so repeated reads return the same instances; invalidated (nulled) whenever an input
        // changes, via NotifyFilterCollectionsChanged. Previously every get allocated a fresh collection.
        private ObservableCollection<Filter>? _filters;
        private ObservableCollection<Filter>? _visibleFilters;
        private ObservableCollection<Filter>? _overflowFilters;

        public ObservableCollection<Filter> Filters => _filters ??= BuildFilters();

        private int VisibleCount =>
            System.Math.Clamp(_settings.MaxTabItems, 0, Filters.Count) + (_settings.IsStartMenuFilterEnabled ? 1 : 0);

        public ObservableCollection<Filter> VisibleFilters =>
            _visibleFilters ??= new ObservableCollection<Filter>(Filters.Take(VisibleCount));

        public ObservableCollection<Filter> OverflowFilters =>
            _overflowFilters ??= new ObservableCollection<Filter>(Filters.Skip(VisibleCount));

        private ObservableCollection<Filter> BuildFilters()
        {
            var filters = GetEverythingFilters();
            if (!_settings.IsStartMenuFilterEnabled)
                return filters;
            return new ObservableCollection<Filter>(filters.Prepend(_startMenu));
        }

        private ObservableCollection<Filter> GetEverythingFilters()
        {
            if (_settings.IsRegExEnabled)
                return new ObservableCollection<Filter>([_defaultLoader.AllFilter]);

            if (_settings.IsImportFilters)
            {
                var everythingFilters = _everythingLoader.Filters;

                if (everythingFilters?.Count > 0)
                    return everythingFilters;

                return new ObservableCollection<Filter>([_defaultLoader.AllFilter]);
            }

            return _defaultLoader.Filters;
        }

        public FilterProvider(
            DefaultFilterProvider defaultLoader,
            EverythingFilterProvider everythingLoader,
            ISettings settings,
            IFilterNames names
        )
        {
            _defaultLoader = defaultLoader;
            _everythingLoader = everythingLoader;
            _settings = settings;
            _startMenu = new Filter
            {
                Name = names.StartMenu,
                Source = SearchSource.StartMenu,
                Icon = "\uE138",
            };

            _settings.PropertyChanged += OnSettingsChanged;
            _everythingLoader.PropertyChanged += OnEverythingFiltersChanged;
            _defaultLoader.PropertyChanged += OnDefaultFiltersChanged;
        }

        private void OnDefaultFiltersChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DefaultFilterProvider.Filters))
            {
                NotifyFilterCollectionsChanged();
            }
        }

        private void OnEverythingFiltersChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(EverythingFilterProvider.Filters))
            {
                NotifyFilterCollectionsChanged();
            }
        }

        private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case nameof(ISettings.IsRegExEnabled):
                case nameof(ISettings.IsImportFilters):
                case nameof(ISettings.IsStartMenuFilterEnabled):
                case nameof(ISettings.MaxTabItems):
                    NotifyFilterCollectionsChanged();
                    break;
            }
        }

        private void NotifyFilterCollectionsChanged()
        {
            _filters = null;
            _visibleFilters = null;
            _overflowFilters = null;

            OnPropertyChanged(nameof(Filters));
            OnPropertyChanged(nameof(VisibleFilters));
            OnPropertyChanged(nameof(OverflowFilters));
        }

        public Filter GetInitialFilter()
        {
            if (_settings.IsRememberFilter)
            {
                if (_settings.WasStartMenuSelected && _settings.IsStartMenuFilterEnabled)
                    return _startMenu;
                foreach (var filter in Filters)
                {
                    if (filter.UsesEverything && filter.Name == _settings.LastFilter)
                        return filter;
                }
            }

            return Filters.First(filter => filter.UsesEverything);
        }
    }
}
