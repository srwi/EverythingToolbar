using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using EverythingToolbar.Core.Data;
using Resources = EverythingToolbar.Properties.Resources;

namespace EverythingToolbar.Controls
{
    internal sealed class DetailsView
    {
        public const string NormalTemplateKey = "NormalTabular";
        public const string CompactTemplateKey = "CompactTabular";

        private const double MinFillWidth = 80;
        private const double MinNameWidth = 120;
        private const double MinSizeWidth = 58;
        private const double MinColumnWidth = 40;
        private const double NormalWidthScale = 1.15;

        // Below this, the name gets the path column's room: the path also shows in the tooltip and the preview.
        private const double ComfortableNameWidth = 200;
        private const string SortAscendingGlyph = "\uE70E";
        private const string SortDescendingGlyph = "\uE70D";

        // Sizes and dates sort largest and newest first on the first click, like File Explorer.
        private static readonly DetailsColumn[] AllColumns =
        [
            new(ResultColumn.Name, () => Resources.SortByName, 260, MinNameWidth, "DetailsNameCell", false),
            new(ResultColumn.Type, () => Resources.CustomActionsType, 140, MinColumnWidth, "DetailsTypeCell", false),
            new(ResultColumn.Path, () => Resources.SortByPath, 300, MinFillWidth, "DetailsPathCell", false),
            new(
                ResultColumn.Size,
                () => Resources.SortBySize,
                MinSizeWidth,
                MinSizeWidth,
                "DetailsSizeCell",
                true,
                TextAlignment.Right
            ),
            new(
                ResultColumn.Extension,
                () => Resources.SortByExtension,
                70,
                MinColumnWidth,
                "DetailsExtensionCell",
                false
            ),
            new(
                ResultColumn.DateModified,
                () => Resources.SortByDateModified,
                115,
                MinColumnWidth,
                "DetailsDateModifiedCell",
                true
            ),
        ];

        private static readonly DependencyPropertyDescriptor ColumnWidthDescriptor =
            DependencyPropertyDescriptor.FromProperty(GridViewColumn.WidthProperty, typeof(GridViewColumn));

        private readonly ListView _listView;
        private readonly Style _defaultItemStyle;
        private readonly ISettings _settings;
        private readonly SearchState _searchState;
        private SearchProviderDescriptor _provider;
        private readonly List<DetailsColumnHeader> _headers = [];

        // The widths the user chose, apart from what fitting the window made of them.
        private readonly Dictionary<GridViewColumn, double> _chosenWidths = [];

        // The widths as last laid out, to tell how far a drag moved a column's border.
        private readonly Dictionary<GridViewColumn, double> _laidOutWidths = [];
        private GridViewColumn? _fillColumn;
        private GridViewColumn? _nameColumn;
        private GridViewColumn? _sizeColumn;
        private bool _isActive;
        private bool _isCompact;
        private bool _isFitting;

        public DetailsView(ListView listView, ISettings settings, SearchState searchState)
        {
            _listView = listView;
            _settings = settings;
            _searchState = searchState;
            _provider = SearchProviderFactory.Describe(searchState.Filter.Source);
            _defaultItemStyle = listView.ItemContainerStyle;

            listView.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnHeaderClicked));
            listView.AddHandler(
                Thumb.DragCompletedEvent,
                new DragCompletedEventHandler(OnHeaderResized),
                handledEventsToo: true
            );
            listView.SizeChanged += (_, _) => AlignHeaderRow();
            listView.Unloaded += (_, _) => UnwatchColumns();
            listView.Loaded += (_, _) =>
            {
                if (_isActive && _chosenWidths.Count == 0)
                    Apply();
            };

            // The viewport takes its new width only after the list has been resized.
            listView.AddHandler(
                ScrollViewer.ScrollChangedEvent,
                new ScrollChangedEventHandler(
                    (_, e) =>
                    {
                        if (e.ViewportWidthChange != 0)
                            FitColumns();
                    }
                )
            );
            PropertyChangedEventManager.AddHandler(_settings, OnSettingsChanged, string.Empty);
            PropertyChangedEventManager.AddHandler(_searchState, OnSearchStateChanged, string.Empty);

            Apply();
        }

        public bool IsInHeader(object? source)
        {
            if (!_isActive)
                return false;

            for (
                var element = source as DependencyObject;
                element is Visual;
                element = VisualTreeHelper.GetParent(element)
            )
            {
                if (element is GridViewColumnHeader)
                    return true;
                if (element is ListViewItem)
                    return false;
            }

            return false;
        }

        private void Apply()
        {
            _provider = SearchProviderFactory.Describe(_searchState.Filter.Source);
            UnwatchColumns();

            bool isNormal = string.Equals(
                _settings.ItemTemplate,
                NormalTemplateKey,
                StringComparison.OrdinalIgnoreCase
            );
            bool isCompact = string.Equals(
                _settings.ItemTemplate,
                CompactTemplateKey,
                StringComparison.OrdinalIgnoreCase
            );
            if (!isNormal && !isCompact)
            {
                if (_isActive)
                {
                    _listView.View = null;
                    _listView.ItemContainerStyle = _defaultItemStyle;
                    _headers.Clear();
                }

                _isActive = false;
                return;
            }

            _isActive = true;
            _isCompact = isCompact;
            ApplyDensityResources();
            _listView.ItemContainerStyle = (Style)_listView.FindResource("DetailsItemStyle");
            _listView.View = BuildGridView();
            UpdateSortGlyphs();

            // The header row only exists once the list has applied the template that comes with the view.
            _listView.Dispatcher.BeginInvoke(AlignHeaderRow, DispatcherPriority.Loaded);
        }

        private void ApplyDensityResources()
        {
            _listView.Resources["DetailsNameFontSize"] = Pt(_isCompact ? 9 : 12);
            _listView.Resources["DetailsSecondaryFontSize"] = Pt(_isCompact ? 9 : 10);
            _listView.Resources["DetailsRowMargin"] = _isCompact
                ? new Thickness(0, 3, 0, 3)
                : new Thickness(0, 6, 0, 6);
        }

        private static double Pt(double points) => points * 96.0 / 72.0;

        private GridView BuildGridView()
        {
            var shown = ShownColumns();
            var widths = SavedWidths();
            var fillKey = shown.Contains(ResultColumn.Path) ? ResultColumn.Path : ResultColumn.Name;
            var view = new GridView
            {
                AllowsColumnReorder = false,
                ColumnHeaderContainerStyle = (Style)_listView.FindResource("DetailsHeaderStyle"),
                ColumnHeaderContextMenu = BuildColumnMenu(shown),
            };

            _headers.Clear();
            _fillColumn = null;
            _nameColumn = null;
            _sizeColumn = null;
            foreach (var column in AllColumns.Where(c => shown.Contains(c.Key)))
            {
                var header = new DetailsColumnHeader(column);
                _headers.Add(header);
                var width = widths.TryGetValue(column.Key.ToString(), out var saved)
                    ? saved
                    : Math.Round(column.DefaultWidth * WidthScale);
                if (column.Key == ResultColumn.Size)
                    width = Math.Max(width, Math.Ceiling(column.MinWidth * WidthScale));

                var gridColumn = new GridViewColumn
                {
                    Header = header,
                    Width = width,
                    CellTemplate = (DataTemplate)_listView.FindResource(column.CellTemplateKey),
                };
                view.Columns.Add(gridColumn);

                if (column.Key == ResultColumn.Name)
                    _nameColumn = gridColumn;
                if (column.Key == ResultColumn.Size)
                    _sizeColumn = gridColumn;
                if (column.Key == fillKey)
                    _fillColumn = gridColumn;

                _chosenWidths[gridColumn] = width;
                _laidOutWidths[gridColumn] = width;
                ColumnWidthDescriptor.AddValueChanged(gridColumn, OnColumnWidthChanged);
            }

            return view;
        }

        private void UnwatchColumns()
        {
            foreach (var gridColumn in _chosenWidths.Keys)
                ColumnWidthDescriptor.RemoveValueChanged(gridColumn, OnColumnWidthChanged);
            _chosenWidths.Clear();
            _laidOutWidths.Clear();
        }

        // Rows are inset by the theme's item margin, so the header row is inset by the same amount.
        private void AlignHeaderRow()
        {
            if (!_isActive)
                return;

            if (SearchResultsView.FindVisualChild<GridViewHeaderRowPresenter>(_listView) is { } headerRow)
            {
                var margin = ItemMargin();
                headerRow.Margin = new Thickness(margin.Left, 0, margin.Right, 0);
                HideLastGripper(headerRow);
            }

            FitColumns();
        }

        // The last border is the window's edge, so its grip would show a resize cursor that does nothing.
        private void HideLastGripper(GridViewHeaderRowPresenter headerRow)
        {
            if (_listView.View is not GridView view || view.Columns.Count == 0)
                return;

            var last = view.Columns[^1];
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(headerRow); i++)
            {
                if (VisualTreeHelper.GetChild(headerRow, i) is not GridViewColumnHeader { Column: not null } header)
                    continue;

                header.ApplyTemplate();
                if (header.Template?.FindName("PART_HeaderGripper", header) is Thumb gripper)
                    gripper.Visibility = header.Column == last ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        // Dragging a border moves only that border: the column to its right gives or takes the width. The columns
        // keep filling the window and the border stays under the pointer. The last border is the window's edge.
        private void OnColumnWidthChanged(object? sender, EventArgs e)
        {
            if (_isFitting || sender is not GridViewColumn gridColumn || _listView.View is not GridView view)
                return;

            var old = _laidOutWidths.GetValueOrDefault(gridColumn, gridColumn.ActualWidth);
            var index = view.Columns.IndexOf(gridColumn);
            var next = index >= 0 && index + 1 < view.Columns.Count ? view.Columns[index + 1] : null;
            var width = gridColumn.Width;

            // WPF requests auto-sizing on double-click. Keep the existing widths in our fixed-width layout.
            if (next == null || double.IsNaN(width))
            {
                _isFitting = true;
                gridColumn.Width = old;
                _isFitting = false;
                return;
            }

            var nextOld = _laidOutWidths.GetValueOrDefault(next, next.ActualWidth);
            var min = Math.Min(MinWidth(gridColumn), old);
            var max = Math.Max(min, old + nextOld - Math.Min(MinWidth(next), nextOld));
            width = Math.Clamp(width, min, max);

            _isFitting = true;
            SetWidth(gridColumn, width);
            SetWidth(next, nextOld - (width - old));
            _isFitting = false;
        }

        private void SetWidth(GridViewColumn gridColumn, double width)
        {
            gridColumn.Width = width;
            _laidOutWidths[gridColumn] = width;
            _chosenWidths[gridColumn] = width;
        }

        private double WidthScale => _isCompact ? 1.0 : NormalWidthScale;

        private double MinWidth(GridViewColumn gridColumn) =>
            Math.Ceiling(
                (gridColumn.Header is DetailsColumnHeader header ? header.Column.MinWidth : MinColumnWidth) * WidthScale
            );

        private void FitColumns()
        {
            if (!_isActive || _isFitting || _fillColumn == null || _listView.View is not GridView view)
                return;

            var viewport = SearchResultsView.FindVisualChild<ScrollViewer>(_listView)?.ViewportWidth ?? 0;
            if (viewport <= 0)
                return;

            var margin = ItemMargin();
            var available = viewport - margin.Left - margin.Right - 1;
            var widths = view.Columns.ToDictionary(c => c, c => _chosenWidths.GetValueOrDefault(c, c.ActualWidth));
            var name = _nameColumn != null && _nameColumn != _fillColumn ? _nameColumn : null;
            var room = available - view.Columns.Where(c => c != _fillColumn && c != name).Sum(c => widths[c]);

            // The name keeps the width it was given while the path column keeps at least its minimum. When that
            // doesn't fit, the name gives way down to a comfortable width; below that the path column goes, as
            // the path also shows in the tooltip and the preview.
            GridViewColumn widest = _fillColumn;
            if (name != null)
            {
                if (room >= widths[name] + MinFillWidth)
                {
                    widths[_fillColumn] = room - widths[name];
                }
                else if (room >= ComfortableNameWidth + MinFillWidth)
                {
                    widths[name] = room - MinFillWidth;
                    widths[_fillColumn] = MinFillWidth;
                }
                else
                {
                    widths[name] = room;
                    widths[_fillColumn] = 0;
                    widest = name;
                }
            }
            else
            {
                widths[_fillColumn] = room;
            }

            // Shrink the remaining widths proportionally after reserving the minimum for Size.
            if (widths[widest] < MinWidth(widest))
            {
                widths[widest] = MinWidth(widest);
                double sizeMinimum = _sizeColumn == null ? 0 : Math.Clamp(available, 0, MinWidth(_sizeColumn));
                var factor = (available - sizeMinimum) / (widths.Values.Sum() - sizeMinimum);
                foreach (var gridColumn in widths.Keys.ToList())
                {
                    double minimum = gridColumn == _sizeColumn ? sizeMinimum : 0;
                    widths[gridColumn] = minimum + (widths[gridColumn] - minimum) * factor;
                }
            }

            _isFitting = true;
            foreach (var (gridColumn, width) in widths)
            {
                gridColumn.Width = width <= 0 ? 0 : Math.Max(16, Math.Floor(width));
                _laidOutWidths[gridColumn] = gridColumn.Width;
            }
            _isFitting = false;
        }

        private Thickness ItemMargin() =>
            _listView.TryFindResource("ListViewItemMargin") is Thickness margin ? margin : new Thickness();

        private ContextMenu BuildColumnMenu(HashSet<ResultColumn> shown)
        {
            var menu = new ContextMenu();
            foreach (var column in AllColumns.Where(c => _provider.SupportedColumns.Contains(c.Key)))
            {
                var item = new MenuItem
                {
                    Header = column.Title(),
                    IsCheckable = true,
                    IsChecked = shown.Contains(column.Key),
                    IsEnabled = column.Key != ResultColumn.Name,
                    Tag = column.Key,
                };
                item.Click += OnColumnMenuItemClicked;
                menu.Items.Add(item);
            }

            return menu;
        }

        private void OnColumnMenuItemClicked(object sender, RoutedEventArgs e)
        {
            if (sender is not MenuItem { Tag: ResultColumn key })
                return;

            SaveWidths();

            var shown = ShownColumns();
            if (!shown.Remove(key))
                shown.Add(key);

            _provider.WriteColumns(
                _settings,
                string.Join(",", AllColumns.Where(c => shown.Contains(c.Key)).Select(c => c.Key))
            );
        }

        private void OnHeaderClicked(object sender, RoutedEventArgs e)
        {
            if (
                !_isActive
                || e.OriginalSource is not GridViewColumnHeader { Column.Header: DetailsColumnHeader header }
                || !_provider.SortKeys.TryGetValue(header.Column.Key, out SortBy sortBy)
            )
                return;

            var column = header.Column;
            bool isCurrent = _searchState.EffectiveSortBy == sortBy;
            bool descending = isCurrent ? !_searchState.EffectiveIsSortDescending : column.DescendingFirst;

            if (!isCurrent && !_searchState.CanSortBy(sortBy, descending))
            {
                FluentMessageBox
                    .CreateRegular(
                        Resources.MessageBoxFastSortUnavailable,
                        Resources.MessageBoxFastSortUnavailableTitle
                    )
                    .ShowDialogAsync();
                return;
            }

            _searchState.SetSort(sortBy, descending);
        }

        private void OnHeaderResized(object sender, DragCompletedEventArgs e)
        {
            if (_isActive && e.OriginalSource is Thumb { TemplatedParent: GridViewColumnHeader })
                SaveWidths();
        }

        private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ISettings.ItemTemplate) || e.PropertyName == _provider.ColumnsSetting)
                _listView.Dispatcher.BeginInvoke(Apply);
        }

        private void OnSearchStateChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (
                _isActive
                && e.PropertyName
                    is null
                        or ""
                        or nameof(SearchState.EffectiveSortBy)
                        or nameof(SearchState.EffectiveIsSortDescending)
                        or nameof(SearchState.SortBy)
                        or nameof(SearchState.IsSortDescending)
                        or nameof(SearchState.Filter)
            )
                _listView.Dispatcher.BeginInvoke(() =>
                {
                    if (_provider != SearchProviderFactory.Describe(_searchState.Filter.Source))
                        Apply();
                    else
                        UpdateSortGlyphs();
                });
        }

        private void UpdateSortGlyphs()
        {
            var sortBy = _searchState.EffectiveSortBy;
            var glyph = _searchState.EffectiveIsSortDescending ? SortDescendingGlyph : SortAscendingGlyph;
            foreach (var header in _headers)
                header.SortGlyph =
                    _provider.SortKeys.TryGetValue(header.Column.Key, out SortBy key) && key == sortBy ? glyph : "";
        }

        private HashSet<ResultColumn> ShownColumns()
        {
            string[] keys = (_provider.ReadColumns(_settings) ?? "").Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
            );
            return _provider
                .SupportedColumns.Where(column => column == ResultColumn.Name || keys.Contains(column.ToString()))
                .ToHashSet();
        }

        private Dictionary<string, double> SavedWidths()
        {
            var widths = new Dictionary<string, double>();
            foreach (
                var part in (_settings.DetailsColumnWidths ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            )
            {
                var pair = part.Split(':');
                if (
                    pair.Length == 2
                    && double.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var width)
                    && double.IsFinite(width)
                    && width > 0
                )
                    widths[pair[0].Trim()] = width;
            }

            return widths;
        }

        // The fill column's width follows the window, so only the chosen widths of the others are kept. Widths
        // of hidden columns stay, so a column comes back at the width it had.
        private void SaveWidths()
        {
            var widths = SavedWidths();
            foreach (var (gridColumn, width) in _chosenWidths)
            {
                if (gridColumn != _fillColumn && gridColumn.Header is DetailsColumnHeader header && width > 0)
                    widths[header.Column.Key.ToString()] = Math.Round(width);
            }

            _settings.DetailsColumnWidths = string.Join(
                ";",
                widths.Select(w => w.Key + ":" + w.Value.ToString(CultureInfo.InvariantCulture))
            );
        }

        internal sealed record DetailsColumn(
            ResultColumn Key,
            Func<string> Title,
            double DefaultWidth,
            double MinWidth,
            string CellTemplateKey,
            bool DescendingFirst,
            TextAlignment TextAlignment = TextAlignment.Left
        );

        internal sealed class DetailsColumnHeader(DetailsColumn column) : ObservableObject
        {
            private string _sortGlyph = "";

            public DetailsColumn Column { get; } = column;

            public string Title { get; } = column.Title();

            public TextAlignment TextAlignment { get; } = column.TextAlignment;

            public string SortGlyph
            {
                get => _sortGlyph;
                set => SetProperty(ref _sortGlyph, value);
            }
        }
    }
}
