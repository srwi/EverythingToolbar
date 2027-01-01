using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Icons;
using EverythingToolbar.Search;
using Windows.Win32.UI.Shell;

namespace EverythingToolbar.ViewModels
{
    public sealed record PreviewActionItem(string Label, string Glyph, IRelayCommand Command);

    public sealed partial class SearchResultPreviewPaneViewModel : ObservableObject
    {
        private enum SelectionKind
        {
            None,
            Single,
            Multiple,
        }

        private static readonly Lazy<ImageSource?> MultipleSelectionIcon = new(() =>
            IconProvider.GetStockImage(SHSTOCKICONID.SIID_STACK, ResultImages.PreviewIconSize)
        );

        private readonly SearchSession _session;
        private readonly ISettings _settings;
        private readonly SearchCommands _commands;

        private ResultImages? _trackedImages;
        private SelectionKind _selectionKind = SelectionKind.None;

        [ObservableProperty]
        private SearchResult? _primaryResult;

        [ObservableProperty]
        private ImageSource? _previewImage;

        [ObservableProperty]
        private string _headerText = string.Empty;

        [ObservableProperty]
        private bool _hasSelection;

        [ObservableProperty]
        private bool _showPathInfo;

        [ObservableProperty]
        private bool _showSizeInfo;

        [ObservableProperty]
        private bool _hasVisibleFileInfo;

        public ObservableCollection<PreviewActionItem> PreviewActions { get; } = [];

        public SearchResultPreviewPaneViewModel(SearchSession session, ISettings settings, SearchCommands commands)
        {
            _session = session;
            _settings = settings;
            _commands = commands;
        }

        public void Attach()
        {
            _session.PropertyChanged -= OnSessionPropertyChanged;
            _session.PropertyChanged += OnSessionPropertyChanged;
            _settings.PropertyChanged -= OnSettingsPropertyChanged;
            _settings.PropertyChanged += OnSettingsPropertyChanged;
            Refresh();
        }

        public void Detach()
        {
            _session.PropertyChanged -= OnSessionPropertyChanged;
            _settings.PropertyChanged -= OnSettingsPropertyChanged;
            TrackPreviewImages(null);
        }

        private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SearchSession.SelectedResults))
                Refresh();
        }

        private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ISettings.ItemTemplate) && PrimaryResult is { } single)
                UpdateFileInfoVisibility(single);
        }

        private void OnTrackedImagesPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ResultImages.PreviewImage) && _trackedImages != null)
                PreviewImage = _trackedImages.PreviewImage;
        }

        private void Refresh()
        {
            IReadOnlyList<SearchResult> results = _session.SelectedResults;
            int count = results.Count;

            if (count == 0)
            {
                TrackPreviewImages(null);
                PrimaryResult = null;
                PreviewImage = null;
                HeaderText = string.Empty;
                HasSelection = false;
                ClearFileInfoVisibility();
                UpdateActions(SelectionKind.None);
                return;
            }

            if (count == 1)
            {
                SearchResult single = results[0];
                ResultImages images = ResultImageCache.Get(single);
                TrackPreviewImages(images);
                PrimaryResult = single;
                PreviewImage = images.PreviewImage;
                HeaderText = single.FileName;
                HasSelection = true;
                UpdateFileInfoVisibility(single);
                UpdateActions(SelectionKind.Single);
                return;
            }

            TrackPreviewImages(null);
            PrimaryResult = null;
            PreviewImage = MultipleSelectionIcon.Value;
            HeaderText = string.Format(Properties.Resources.PreviewPaneMultipleResultsSelected, count);
            HasSelection = true;
            ClearFileInfoVisibility();
            UpdateActions(SelectionKind.Multiple);
        }

        private void TrackPreviewImages(ResultImages? images)
        {
            if (ReferenceEquals(_trackedImages, images))
                return;

            if (_trackedImages != null)
                _trackedImages.PropertyChanged -= OnTrackedImagesPropertyChanged;

            _trackedImages = images;

            if (_trackedImages != null)
            {
                _trackedImages.PropertyChanged += OnTrackedImagesPropertyChanged;
                _trackedImages.EnsurePreviewLoading();
            }
        }

        private void UpdateFileInfoVisibility(SearchResult result)
        {
            string template = _settings.ItemTemplate ?? "";
            bool isDetailed =
                template.Equals("NormalDetailed", StringComparison.OrdinalIgnoreCase)
                || template.Equals("CompactDetailed", StringComparison.OrdinalIgnoreCase);

            ShowPathInfo = !isDetailed;
            ShowSizeInfo = !isDetailed && result.IsFile;
            HasVisibleFileInfo = ShowPathInfo || ShowSizeInfo;
        }

        private void ClearFileInfoVisibility()
        {
            ShowPathInfo = false;
            ShowSizeInfo = false;
            HasVisibleFileInfo = false;
        }

        private void UpdateActions(SelectionKind kind)
        {
            if (_selectionKind == kind)
                return;

            _selectionKind = kind;
            PreviewActions.Clear();

            switch (kind)
            {
                case SelectionKind.Single:
                    AddAction(Properties.Resources.ContextMenuOpen, "\uE8A5", _commands.OpenCommand);
                    AddAction(Properties.Resources.ContextMenuOpenPath, "\uE838", _commands.OpenPathCommand);
                    AddAction(Properties.Resources.ContextMenuOpenWith, "\uE7AC", _commands.OpenWithCommand);
                    AddAction(
                        Properties.Resources.ContextMenuShowInEverything,
                        "\uF78B",
                        _commands.ShowInEverythingCommand
                    );
                    AddAction(Properties.Resources.ContextMenuProperties, "\uE946", _commands.ShowPropertiesCommand);
                    break;
                case SelectionKind.Multiple:
                    AddAction(Properties.Resources.ContextMenuProperties, "\uE946", _commands.ShowPropertiesCommand);
                    break;
            }
        }

        private void AddAction(string label, string glyph, IRelayCommand command)
        {
            PreviewActions.Add(new PreviewActionItem(label, glyph, command));
        }
    }
}
