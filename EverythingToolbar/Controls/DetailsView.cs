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
using EverythingToolbar.Converters;
using EverythingToolbar.Core.Data;
using Resources = EverythingToolbar.Properties.Resources;

namespace EverythingToolbar.Controls
{
    internal sealed class DetailsView
    {
        public const string NormalTemplateKey = "NormalTabular";
        public const string CompactTemplateKey = "CompactTabular";

        private const string NameKey = "Name";
        private const string PathKey = "Path";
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
            new(NameKey, SortBy.Name, () => Resources.SortByName, 260, MinNameWidth, "DetailsNameCell", false),
            new(PathKey, SortBy.Path, () => Resources.SortByPath, 300, MinFillWidth, "DetailsPathCell", false),
            new(
                "Size",
                SortBy.Size,
                () => Resources.SortBySize,
                MinSizeWidth,
                MinSizeWidth,
                "DetailsSizeCell",
                true,
                TextAlignment.Right
            ),
            new(
                "Extension",
                SortBy.Extension,
                () => Resources.SortByExtension,
                70,
                MinColumnWidth,
                "DetailsExtensionCell",
                false
            ),
            new(
                "DateModified",
                SortBy.DateModified,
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
        private double _textScale;

        public DetailsView(ListView listView, ISettings settings, SearchState searchState)
        {
            _listView = listView;
            _settings = settings;
            _searchState = searchState;
            _defaultItemStyle = listView.ItemContainerStyle;

            // Both the preview and the search list use the result fonts, independently of page typography.
            TextScaleConverter.SetSettingsPercent(listView, TextScaleConverter.DefaultPercent);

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
                        if (e.ViewportWidthChange == 0)
                            return;
                        if (_isActive)
                            FitColumns();
                        else if (_textScale > 1)
                            FitTemplateColumns(e.ViewportWidth);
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
            UnwatchColumns();

            var template = _settings.ItemTemplate;
            bool isNormalTable = string.Equals(template, NormalTemplateKey, StringComparison.OrdinalIgnoreCase);
            bool isCompactTable = string.Equals(template, CompactTemplateKey, StringComparison.OrdinalIgnoreCase);
            _isCompact = isCompactTable || template is "Compact" or "CompactDetailed";
            ApplyTextScale();
            if (!isNormalTable && !isCompactTable)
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
            _listView.Resources["DetailsRowMargin"] = _isCompact
                ? new Thickness(0, 3, 0, 3)
                : new Thickness(0, 6, 0, 6);
            _listView.ItemContainerStyle = (Style)_listView.FindResource("DetailsItemStyle");
            _listView.View = BuildGridView();
            UpdateSortGlyphs();

            // The header row only exists once the list has applied the template that comes with the view.
            _listView.Dispatcher.BeginInvoke(AlignHeaderRow, DispatcherPriority.Loaded);
        }

        private void ApplyTextScale()
        {
            _textScale = TextScaleConverter.Factor(_settings.TextScalePercent);
            _listView.Resources["ResultNameFontSize"] = Pt(_isCompact ? 9 : 12) * _textScale;
            _listView.Resources["ResultSecondaryFontSize"] = Pt(_isCompact ? 9 : 10) * _textScale;
            _listView.Resources["ResultMetadataTrimming"] =
                _textScale > 1 ? TextTrimming.CharacterEllipsis : TextTrimming.None;
            var viewport = _textScale > 1
                ? SearchResultsView.FindVisualChild<ScrollViewer>(_listView)?.ViewportWidth
                : null;
            FitTemplateColumns(viewport ?? 0);
        }

        private void FitTemplateColumns(double viewport)
        {
            // At larger sizes an auto-sized date can push the name out of a narrow results pane.
            // Keep the original auto widths at 100%, including the fixed 62 DIP size column.
            var margin = ItemMargin();
            var available = viewport > 0 ? Math.Max(0, viewport - margin.Left - margin.Right) : double.PositiveInfinity;
            var size = Math.Min(62 * Math.Max(1, _textScale), available / 4);
            _listView.Resources["CompactSizeColumnWidth"] = new GridLength(size);
            // Auto columns measure their contents with infinite width. Constrain the text itself
            // (excluding its horizontal margins) so WPF lays out an ellipsis before clipping.
            _listView.Resources["CompactDateMaxWidth"] = Math.Max(0, available / 2 - size - 4);
            _listView.Resources["ResultMetadataMaxWidth"] = Math.Max(0, available * 0.4 - (_isCompact ? 4 : 20));
        }

        private static double Pt(double points) => points * 96.0 / 72.0;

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
                var width = widths.TryGetValue(column.Key, out var saved)
                    ? saved
                    : Math.Round(column.DefaultWidth * WidthScale);
                if (column.SortBy == SortBy.Size)
                    width = Math.Max(width, Math.Ceiling(column.MinWidth * WidthScale));

                var gridColumn = new GridViewColumn
                {
                    Header = header,
                    Width = width,
                    CellTemplate = (DataTemplate)_listView.FindResource(column.CellTemplateKey),
                };
                view.Columns.Add(gridColumn);

                if (column.Key == NameKey)
                    _nameColumn = gridColumn;
                if (column.SortBy == SortBy.Size)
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

        private double MinWidth(GridViewColumn gridColumn)
        {
            double min = gridColumn.Header is DetailsColumnHeader header ? header.Column.MinWidth : MinColumnWidth;
            return Math.Ceiling(min * WidthScale * (gridColumn == _sizeColumn ? Math.Max(1, _textScale) : 1));
        }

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
            // Reserve room for larger numbers without changing the widths the user chose.
            if (_sizeColumn != null && _textScale > 1)
                widths[_sizeColumn] = Math.Max(widths[_sizeColumn], MinWidth(_sizeColumn));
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

                // At high text scales the reserved Size width can leave less than the icon and
                // cell padding for Name. Share the remaining space with the metadata instead.
                var nameFloor = Math.Min(MinFillWidth, available / 2);
                if (_textScale > 1 && widest == _nameColumn && available > 0 && widths[widest] < nameFloor)
                {
                    var shrink = (available - nameFloor) / (available - widths[widest]);
                    foreach (var column in view.Columns)
                        widths[column] = column == widest ? nameFloor : widths[column] * shrink;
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
                    IsCheckable = true,
                    IsChecked = shown.Contains(column.Key),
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

            if (!isCurrent && !_searchState.CanSortBy(column.SortBy, descending))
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
            else if (e.PropertyName == nameof(ISettings.TextScalePercent))
                _listView.Dispatcher.BeginInvoke(() =>
                {
                    ApplyTextScale();
                    FitColumns();
                });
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
                    widths[header.Column.Key] = Math.Round(width);
            }

            _settings.DetailsColumnWidths = string.Join(
                ";",
                widths.Select(w => w.Key + ":" + w.Value.ToString(CultureInfo.InvariantCulture))
            );
        }

        internal sealed record DetailsColumn(
            string Key,
            SortBy SortBy,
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
