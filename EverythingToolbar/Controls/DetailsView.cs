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
using EverythingToolbar.ViewModels;
using Resources = EverythingToolbar.Properties.Resources;

namespace EverythingToolbar.Controls
{
    /// <summary>
    /// The Details view: one row per result with a column for each property, under a header row. Clicking a
    /// column header sorts by it and clicking it again reverses the order; right-clicking the header chooses the
    /// columns. The chosen columns and their widths are kept in the settings. The columns always fit the window:
    /// the path column takes the width the others leave, and in a narrow window all of them give way.
    /// </summary>
    internal sealed class DetailsView
    {
        public const string TemplateKey = "Details";

        private const string NameKey = "Name";
        private const string PathKey = "Path";
        private const double MinFillWidth = 80;
        private const double MinNameWidth = 120;
        private const double MinSizeWidth = 70;
        private const double MinColumnWidth = 40;

        // Below this, the name gets the path column's room: the path also shows in the tooltip and the preview.
        private const double ComfortableNameWidth = 200;
        private const string SortAscendingGlyph = "";
        private const string SortDescendingGlyph = "";
        private const string CheckGlyph = "";

        // Sizes and dates sort largest and newest first on the first click, like File Explorer.
        private static readonly DetailsColumn[] AllColumns =
        [
            new(NameKey, SortBy.Name, () => Resources.SortByName, 260, "DetailsNameCell", false),
            new(PathKey, SortBy.Path, () => Resources.SortByPath, 300, "DetailsPathCell", false),
            new("Size", SortBy.Size, () => Resources.SortBySize, MinSizeWidth, "DetailsSizeCell", true),
            new("Extension", SortBy.Extension, () => Resources.SortByExtension, 70, "DetailsExtensionCell", false),
            new(
                "DateModified",
                SortBy.DateModified,
                () => Resources.SortByDateModified,
                115,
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
        private readonly SettingsControlViewModel _settingsViewModel;
        private readonly List<DetailsColumnHeader> _headers = [];

        // The widths the user chose, apart from what fitting the window made of them.
        private readonly Dictionary<GridViewColumn, double> _chosenWidths = [];

        // The widths as last laid out, to tell how far a drag moved a column's border.
        private readonly Dictionary<GridViewColumn, double> _laidOutWidths = [];
        private GridViewColumn? _fillColumn;
        private GridViewColumn? _nameColumn;
        private GridViewColumn? _sizeColumn;
        private bool _isActive;
        private bool _isFitting;

        public DetailsView(
            ListView listView,
            ISettings settings,
            SearchState searchState,
            SettingsControlViewModel settingsViewModel
        )
        {
            _listView = listView;
            _settings = settings;
            _searchState = searchState;
            _settingsViewModel = settingsViewModel;
            _defaultItemStyle = listView.ItemContainerStyle;

            listView.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnHeaderClicked));
            listView.AddHandler(
                Thumb.DragCompletedEvent,
                new DragCompletedEventHandler(OnHeaderResized),
                handledEventsToo: true
            );
            listView.SizeChanged += (_, _) => AlignHeaderRow();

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

        /// <summary>Whether a mouse event started in the header row, which has a menu of its own.</summary>
        public static bool IsInHeader(object? source)
        {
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
            UnwatchColumns();

            bool active = string.Equals(_settings.ItemTemplate, TemplateKey, StringComparison.OrdinalIgnoreCase);
            if (!active)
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
            _listView.ItemContainerStyle = (Style)_listView.FindResource("DetailsItemStyle");
            _listView.View = BuildGridView();
            UpdateSortGlyphs();

            // The header row only exists once the list has applied the template that comes with the view.
            _listView.Dispatcher.BeginInvoke(AlignHeaderRow, DispatcherPriority.Loaded);
        }

        private GridView BuildGridView()
        {
            var shown = ShownColumns();
            var widths = SavedWidths();
            var fillKey = shown.Contains(PathKey) ? PathKey : NameKey;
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
                var width = widths.TryGetValue(column.Key, out var saved) ? saved : column.DefaultWidth;
                bool isSize = column.SortBy == SortBy.Size;
                if (isSize)
                    width = Math.Max(width, MinSizeWidth);

                var gridColumn = new GridViewColumn
                {
                    Header = header,
                    Width = width,
                    CellTemplate = (DataTemplate)_listView.FindResource(column.CellTemplateKey),
                };
                view.Columns.Add(gridColumn);

                if (column.Key == NameKey)
                    _nameColumn = gridColumn;
                if (isSize)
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

            if (FindDescendant<GridViewHeaderRowPresenter>(_listView) is { } headerRow)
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
            double nextWidth = 0;

            if (next == null || double.IsNaN(width))
            {
                width = old;
            }
            else
            {
                var nextOld = _laidOutWidths.GetValueOrDefault(next, next.ActualWidth);
                var min = Math.Min(MinWidth(gridColumn), old);
                var max = Math.Max(min, old + nextOld - Math.Min(MinWidth(next), nextOld));
                width = Math.Clamp(width, min, max);
                nextWidth = nextOld - (width - old);
            }

            _isFitting = true;
            SetWidth(gridColumn, width);
            if (next != null)
                SetWidth(next, nextWidth);
            _isFitting = false;
        }

        private void SetWidth(GridViewColumn gridColumn, double width)
        {
            gridColumn.Width = width;
            _laidOutWidths[gridColumn] = width;
            _chosenWidths[gridColumn] = width;
        }

        private double MinWidth(GridViewColumn gridColumn) =>
            gridColumn == _fillColumn ? MinFillWidth
            : gridColumn == _nameColumn ? MinNameWidth
            : gridColumn == _sizeColumn ? MinSizeWidth
            : MinColumnWidth;

        private void FitColumns()
        {
            if (!_isActive || _isFitting || _fillColumn == null || _listView.View is not GridView view)
                return;

            var viewport = FindDescendant<ScrollViewer>(_listView)?.ViewportWidth ?? 0;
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
                double sizeMinimum = _sizeColumn == null ? 0 : Math.Clamp(available, 0, MinSizeWidth);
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

        private ContextMenu BuildColumnMenu(HashSet<string> shown)
        {
            var menu = new ContextMenu();
            foreach (var column in AllColumns)
            {
                var item = new MenuItem
                {
                    Header = column.Title(),
                    Icon = shown.Contains(column.Key) ? CheckGlyph : null,
                    IsEnabled = column.Key != NameKey,
                    Tag = column.Key,
                };
                item.Click += OnColumnMenuItemClicked;
                menu.Items.Add(item);
            }

            return menu;
        }

        private void OnColumnMenuItemClicked(object sender, RoutedEventArgs e)
        {
            if (sender is not MenuItem { Tag: string key })
                return;

            SaveWidths();

            var shown = ShownColumns();
            if (!shown.Remove(key))
                shown.Add(key);

            _settings.DetailsColumns = string.Join(
                ",",
                AllColumns.Where(c => shown.Contains(c.Key)).Select(c => c.Key)
            );
        }

        private void OnHeaderClicked(object sender, RoutedEventArgs e)
        {
            if (
                !_isActive || e.OriginalSource is not GridViewColumnHeader { Column.Header: DetailsColumnHeader header }
            )
                return;

            var column = header.Column;
            bool isCurrent = _searchState.EffectiveSortBy == column.SortBy;
            bool descending = isCurrent ? !_searchState.EffectiveIsSortDescending : column.DescendingFirst;

            if (!isCurrent && !_settingsViewModel.CanSortBy(column.SortBy, descending))
            {
                FluentMessageBox
                    .CreateRegular(
                        Resources.MessageBoxFastSortUnavailable,
                        Resources.MessageBoxFastSortUnavailableTitle
                    )
                    .ShowDialogAsync();
                return;
            }

            _searchState.SetSort(column.SortBy, descending);
        }

        private void OnHeaderResized(object sender, DragCompletedEventArgs e)
        {
            if (_isActive && e.OriginalSource is Thumb { TemplatedParent: GridViewColumnHeader })
                SaveWidths();
        }

        private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(ISettings.ItemTemplate) or nameof(ISettings.DetailsColumns))
                _listView.Dispatcher.BeginInvoke(Apply);
        }

        private void OnSearchStateChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (_isActive)
                _listView.Dispatcher.BeginInvoke(UpdateSortGlyphs);
        }

        private void UpdateSortGlyphs()
        {
            var sortBy = _searchState.EffectiveSortBy;
            var glyph = _searchState.EffectiveIsSortDescending ? SortDescendingGlyph : SortAscendingGlyph;
            foreach (var header in _headers)
                header.SortGlyph = header.Column.SortBy == sortBy ? glyph : "";
        }

        private HashSet<string> ShownColumns() =>
            new(
                (_settings.DetailsColumns ?? "").Split(
                    ',',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                )
            )
            {
                NameKey,
            };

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
                    widths[header.Column.Key] = Math.Round(width);
            }

            _settings.DetailsColumnWidths = string.Join(
                ";",
                widths.Select(w => w.Key + ":" + w.Value.ToString(CultureInfo.InvariantCulture))
            );
        }

        private static T? FindDescendant<T>(DependencyObject parent)
            where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T match)
                    return match;
                if (FindDescendant<T>(child) is { } found)
                    return found;
            }

            return null;
        }

        internal sealed record DetailsColumn(
            string Key,
            SortBy SortBy,
            Func<string> Title,
            double DefaultWidth,
            string CellTemplateKey,
            bool DescendingFirst
        );

        internal sealed class DetailsColumnHeader(DetailsColumn column) : ObservableObject
        {
            private string _sortGlyph = "";

            public DetailsColumn Column { get; } = column;

            public string Title { get; } = column.Title();

            public string SortGlyph
            {
                get => _sortGlyph;
                set => SetProperty(ref _sortGlyph, value);
            }
        }
    }
}
