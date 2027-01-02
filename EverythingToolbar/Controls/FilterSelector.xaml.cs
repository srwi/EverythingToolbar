using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.DependencyInjection;
using EverythingToolbar.Core.Data;

namespace EverythingToolbar.Controls
{
    public partial class FilterSelector
    {
        public static readonly DependencyProperty SelectedFilterProperty = DependencyProperty.Register(
            nameof(SelectedFilter),
            typeof(Filter),
            typeof(FilterSelector),
            new FrameworkPropertyMetadata(
                null,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsMeasure
            )
        );

        public Filter? SelectedFilter
        {
            get => (Filter?)GetValue(SelectedFilterProperty);
            set => SetValue(SelectedFilterProperty, value);
        }

        private readonly ISettings _settings = Ioc.Default.GetRequiredService<ISettings>();
        private int _tabCount = -1;
        private bool _updatingItems;

        public FilterSelector()
        {
            InitializeComponent();
            MeasuredSelection.ItemContainerGenerator.ItemsChanged += (_, _) => InvalidateFilters();
            PropertyChangedEventManager.AddHandler(
                _settings,
                (_, _) => InvalidateFilters(),
                nameof(ISettings.MaxTabItems)
            );
            DataContext = Ioc.Default.GetRequiredService<FilterProvider>();
        }

        private void InvalidateFilters()
        {
            _tabCount = -1;
            InvalidateMeasure();
        }

        protected override Size MeasureOverride(Size constraint)
        {
            _updatingItems = true;
            try
            {
                ItemCollection filters = MeasuredSelection.Items;
                if (_tabCount < 0)
                    Tabs.ItemsSource = filters.Cast<Filter>().Take(_settings.MaxTabItems).ToArray();

                int selectedIndex = filters.IndexOf(SelectedFilter);
                MeasuredSelection.SelectedIndex = selectedIndex;
                FilterMeasurements.Measure(constraint);
                int count = FitTabs(constraint, filters.Count, selectedIndex);
                if (count != _tabCount)
                {
                    Overflow.ItemsSource = filters.Cast<Filter>().Skip(count).ToArray();
                    Overflow.Visibility = count < filters.Count ? Visibility.Visible : Visibility.Collapsed;
                    _tabCount = count;
                }

                Tabs.SelectedIndex = selectedIndex < count ? selectedIndex : -1;
                Overflow.SelectedIndex = selectedIndex >= count ? selectedIndex - count : -1;
                return base.MeasureOverride(constraint);
            }
            finally
            {
                _updatingItems = false;
            }
        }

        private int FitTabs(Size constraint, int filterCount, int selectedIndex)
        {
            int count = Tabs.Items.Count;
            Tabs.Visibility = Visibility.Visible;
            for (int i = 0; i < count; i++)
            {
                if (Tabs.ItemContainerGenerator.ContainerFromIndex(i) is TabItem tab)
                    tab.Visibility = Visibility.Visible;
            }

            // TabPanel visibility changes don't immediately invalidate the TabControl's cached width.
            Size unbounded = new(double.PositiveInfinity, constraint.Height);
            Tabs.InvalidateMeasure();
            Tabs.Measure(unbounded);

            // TabControl can select the first tab when it generates containers.
            Tabs.SelectedIndex = selectedIndex < count ? selectedIndex : -1;
            Tabs.Measure(unbounded);

            double width = Tabs.DesiredSize.Width;
            while (count > 0)
            {
                double dropdownWidth =
                    selectedIndex >= count
                        ? MeasuredSelection.DesiredSize.Width
                        : MeasuredEmptySelection.DesiredSize.Width;
                if (width + (count < filterCount ? dropdownWidth : 0) <= constraint.Width)
                    break;

                count--;
                if (Tabs.ItemContainerGenerator.ContainerFromIndex(count) is TabItem tab)
                {
                    width -= tab.DesiredSize.Width;
                    tab.Visibility = Visibility.Collapsed;
                }
            }

            if (count == 0)
                Tabs.Visibility = Visibility.Collapsed;
            else if (count < Tabs.Items.Count)
                Tabs.InvalidateMeasure();

            return count;
        }

        private void OnMeasurementSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.WidthChanged)
                InvalidateMeasure();
        }

        private void OnFilterSelected(object sender, SelectionChangedEventArgs e)
        {
            if (!_updatingItems && e.AddedItems.Count > 0 && e.AddedItems[0] is Filter selectedFilter)
                SetCurrentValue(SelectedFilterProperty, selectedFilter);
        }
    }
}
