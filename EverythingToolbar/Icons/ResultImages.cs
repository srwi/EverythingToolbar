using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using EverythingToolbar.Core.Data;

namespace EverythingToolbar.Icons
{
    public sealed class ResultImages : ObservableObject
    {
        private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".png",
            ".jpg",
            ".jpeg",
            ".gif",
            ".bmp",
            ".tiff",
            ".ico",
            ".webp",
        };

        private static readonly ISettings Settings = Ioc.Default.GetRequiredService<ISettings>();

        private const int IconSize = 16;
        internal const int PreviewIconSize = 64;
        private const int PreviewThumbnailSize = 380;

        private static readonly PropertyChangedEventArgs IconChangedArgs = new(nameof(Icon));
        private static readonly PropertyChangedEventArgs PreviewImageChangedArgs = new(nameof(PreviewImage));

        private readonly SearchResult _result;
        private ImageSource? _icon;
        private ImageSource? _previewImage;
        private bool _iconInitialized;
        private bool _useThumbnail;
        private int _iconClaimed;
        private int _previewClaimed;

        internal ResultImages(SearchResult result)
        {
            _result = result;
        }

        public ImageSource? Icon
        {
            get => _icon;
            private set
            {
                _icon = value;
                OnPropertyChanged(IconChangedArgs);
            }
        }

        public ImageSource? PreviewImage
        {
            get => _previewImage;
            private set
            {
                _previewImage = value;
                OnPropertyChanged(PreviewImageChangedArgs);
            }
        }

        public void EnsureIconLoading()
        {
            if (Volatile.Read(ref _iconClaimed) != 0)
                return;

            if (Settings.IsExtensionIconsOnly)
            {
                Volatile.Write(ref _iconClaimed, 1);
                Icon ??= IconProvider.GetImage(_result.FullPathAndFileName, _result.IsFile, 32);
                return;
            }

            if (!_iconInitialized)
            {
                _iconInitialized = true;
                _useThumbnail = Settings.IsThumbnailsEnabled && IsImageFile;
            }

            if (
                ResultImageCache.TryGetRefinedIcon(
                    _result.FullPathAndFileName,
                    _useThumbnail,
                    out ImageSource? refinedIcon
                )
            )
            {
                Volatile.Write(ref _iconClaimed, 1);
                Icon = refinedIcon;
                return;
            }

            Icon ??= IconProvider.GetImage(_result.FullPathAndFileName, _result.IsFile, _useThumbnail ? IconSize : 32);
            IconLoader.Enqueue(this, _useThumbnail);
        }

        public void EnsurePreviewLoading()
        {
            if (Volatile.Read(ref _previewClaimed) != 0)
                return;

            PreviewImage ??= IconProvider.GetImage(_result.FullPathAndFileName, _result.IsFile, PreviewIconSize);

            if (Settings.IsExtensionIconsOnly)
            {
                Volatile.Write(ref _previewClaimed, 1);
                return;
            }

            IconLoader.EnqueuePreview(this);
        }

        public void SetFixedIcon(ImageSource icon)
        {
            Volatile.Write(ref _iconClaimed, 1);
            Icon = icon;
        }

        // Runs on an IconLoader STA worker thread; may block on the file system.
        internal ImageSource? LoadRefinedIcon(bool useThumbnail)
        {
            if (Interlocked.Exchange(ref _iconClaimed, 1) != 0)
                return null;

            if (useThumbnail)
            {
                return File.Exists(_result.FullPathAndFileName)
                    ? ThumbnailProvider.GetImage(_result.FullPathAndFileName, IconSize)
                    : null;
            }

            return IconProvider.GetExactImage(_result.FullPathAndFileName, 32);
        }

        // Applied by IconLoader on the dispatcher once the refined icon is ready.
        internal void ApplyRefinedIcon(ImageSource icon)
        {
            ResultImageCache.SetRefinedIcon(_result.FullPathAndFileName, _useThumbnail, icon);
            Icon = icon;
        }

        // Runs on an IconLoader STA worker thread; may block on the file system.
        internal ImageSource? LoadRefinedPreviewImage()
        {
            if (Interlocked.Exchange(ref _previewClaimed, 1) != 0)
                return null;

            string path = _result.FullPathAndFileName;
            if (IsImageFile && File.Exists(path))
            {
                return ThumbnailProvider.GetImage(path, PreviewThumbnailSize, allowUpscaling: false);
            }

            return IconProvider.GetExactImage(path, PreviewIconSize);
        }

        // Applied by IconLoader on the dispatcher once the refined preview image is ready.
        internal void ApplyRefinedPreviewImage(ImageSource image)
        {
            PreviewImage = image;
        }

        private bool IsImageFile => ImageExtensions.Contains(Path.GetExtension(_result.FullPathAndFileName));
    }

    internal static class ResultImageCache
    {
        private const int MaxRefinedIcons = 4096;

        private static readonly ConditionalWeakTable<SearchResult, ResultImages> Table = new();

        private static readonly ConcurrentDictionary<(string Path, bool UseThumbnail), ImageSource> RefinedIcons =
            new();

        public static ResultImages Get(SearchResult result) => Table.GetValue(result, static r => new ResultImages(r));

        public static bool TryGetRefinedIcon(
            string path,
            bool useThumbnail,
            [NotNullWhen(true)] out ImageSource? icon
        ) => RefinedIcons.TryGetValue((path, useThumbnail), out icon);

        public static void SetRefinedIcon(string path, bool useThumbnail, ImageSource icon)
        {
            if (RefinedIcons.Count >= MaxRefinedIcons)
                RefinedIcons.Clear();

            RefinedIcons[(path, useThumbnail)] = icon;
        }
    }
}
