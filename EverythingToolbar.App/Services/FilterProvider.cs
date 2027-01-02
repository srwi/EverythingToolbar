using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using EverythingToolbar.Core.Data;

namespace EverythingToolbar.App.Services
{
    public class FilterProvider : ObservableObject
    {
        private readonly DefaultFilterProvider _defaultLoader;
        private readonly EverythingFilterProvider _everythingLoader;
        private readonly ISettings _settings;

        private ObservableCollection<Filter>? _filters;

        public ObservableCollection<Filter> Filters => _filters ??= BuildFilters();

        private ObservableCollection<Filter> BuildFilters()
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
            ISettings settings
        )
        {
            _defaultLoader = defaultLoader;
            _everythingLoader = everythingLoader;
            _settings = settings;

            _settings.PropertyChanged += OnSettingsChanged;
            _everythingLoader.PropertyChanged += OnFiltersChanged;
            _defaultLoader.PropertyChanged += OnFiltersChanged;
        }

        private void OnFiltersChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Filters))
                InvalidateFilters();
        }

        private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(ISettings.IsRegExEnabled) or nameof(ISettings.IsImportFilters))
                InvalidateFilters();
        }

        private void InvalidateFilters()
        {
            _filters = null;
            OnPropertyChanged(nameof(Filters));
        }

        public Filter GetInitialFilter()
        {
            if (_settings.IsRememberFilter)
            {
                foreach (var filter in Filters)
                {
                    if (filter.Name == _settings.LastFilter)
                        return filter;
                }
            }

            return Filters[0];
        }
    }
}
