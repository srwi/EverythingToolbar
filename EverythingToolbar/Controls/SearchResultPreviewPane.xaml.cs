using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.DependencyInjection;
using EverythingToolbar.Core.Data;
using EverythingToolbar.ViewModels;

namespace EverythingToolbar.Controls
{
    public partial class SearchResultPreviewPane
    {
        private readonly SearchResultPreviewPaneViewModel _viewModel =
            Ioc.Default.GetRequiredService<SearchResultPreviewPaneViewModel>();

        public sealed record PreviewActionItem(string Label, string Glyph, Action Action);

        public static readonly DependencyProperty SelectedResultProperty = DependencyProperty.Register(
            nameof(SelectedResult),
            typeof(SearchResultItem),
            typeof(SearchResultPreviewPane),
            new PropertyMetadata(null, OnSelectedResultChanged)
        );

        public static readonly DependencyProperty HasSelectionProperty = DependencyProperty.Register(
            nameof(HasSelection),
            typeof(bool),
            typeof(SearchResultPreviewPane),
            new PropertyMetadata(false)
        );

        public static readonly DependencyProperty ShowPathInfoProperty = DependencyProperty.Register(
            nameof(ShowPathInfo),
            typeof(bool),
            typeof(SearchResultPreviewPane),
            new PropertyMetadata(false)
        );

        public static readonly DependencyProperty ShowSizeInfoProperty = DependencyProperty.Register(
            nameof(ShowSizeInfo),
            typeof(bool),
            typeof(SearchResultPreviewPane),
            new PropertyMetadata(false)
        );

        public static readonly DependencyProperty HasVisibleFileInfoProperty = DependencyProperty.Register(
            nameof(HasVisibleFileInfo),
            typeof(bool),
            typeof(SearchResultPreviewPane),
            new PropertyMetadata(false)
        );

        public SearchResultItem? SelectedResult
        {
            get => (SearchResultItem?)GetValue(SelectedResultProperty);
            set => SetValue(SelectedResultProperty, value);
        }

        public bool HasSelection
        {
            get => (bool)GetValue(HasSelectionProperty);
            private set => SetValue(HasSelectionProperty, value);
        }

        public bool ShowPathInfo
        {
            get => (bool)GetValue(ShowPathInfoProperty);
            private set => SetValue(ShowPathInfoProperty, value);
        }

        public bool ShowSizeInfo
        {
            get => (bool)GetValue(ShowSizeInfoProperty);
            private set => SetValue(ShowSizeInfoProperty, value);
        }

        public bool HasVisibleFileInfo
        {
            get => (bool)GetValue(HasVisibleFileInfoProperty);
            private set => SetValue(HasVisibleFileInfoProperty, value);
        }

        public ObservableCollection<PreviewActionItem> PreviewActions { get; } = [];

        public SearchResultPreviewPane()
        {
            InitializeComponent();
            PropertyChangedEventManager.AddHandler(
                _viewModel.Settings,
                OnToolbarSettingsPropertyChanged,
                nameof(ISettings.ItemTemplate)
            );
        }

        private static void OnSelectedResultChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((SearchResultPreviewPane)d).RefreshActions();
        }

        private void OnToolbarSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
            UpdateFileInfoVisibility();

        private void RefreshActions()
        {
            HasSelection = SelectedResult != null;
            UpdateFileInfoVisibility();
            PreviewActions.Clear();

            if (SelectedResult is not { } result)
                return;

            PreviewActions.Add(new(Properties.Resources.ContextMenuOpen, "\uE8A5", () => _viewModel.Open(result)));
            if (result is not SearchResult file)
                return;

            PreviewActions.Add(
                new(Properties.Resources.ContextMenuOpenPath, "\uE838", () => _viewModel.OpenPath(file))
            );
            PreviewActions.Add(
                new(Properties.Resources.ContextMenuOpenWith, "\uE7AC", () => _viewModel.OpenWith(file))
            );
            PreviewActions.Add(
                new(Properties.Resources.ContextMenuShowInEverything, "\uF78B", () => _viewModel.ShowInEverything(file))
            );
            PreviewActions.Add(
                new(Properties.Resources.ContextMenuProperties, "\uE946", () => _viewModel.ShowProperties(file))
            );
        }

        private void UpdateFileInfoVisibility()
        {
            var template = _viewModel.Settings.ItemTemplate ?? "";
            bool isDetailed =
                template.Equals("NormalDetailed", StringComparison.OrdinalIgnoreCase)
                || template.Equals("CompactDetailed", StringComparison.OrdinalIgnoreCase);

            ShowPathInfo = !isDetailed && SelectedResult is SearchResult;
            ShowSizeInfo = !isDetailed && SelectedResult is SearchResult { IsFile: true };
            HasVisibleFileInfo = ShowPathInfo || ShowSizeInfo;
        }

        private void OnActionButtonClick(object sender, RoutedEventArgs e)
        {
            if (SelectedResult == null || sender is not Button { DataContext: PreviewActionItem item })
                return;

            // The action (a view-model method) hides the search window itself.
            item.Action();
        }
    }
}
