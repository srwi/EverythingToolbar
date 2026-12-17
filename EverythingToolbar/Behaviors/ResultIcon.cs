using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Icons;

namespace EverythingToolbar.Behaviors
{
    public static class ResultIcon
    {
        private static readonly ConditionalWeakTable<ApplicationEntry, Task<ImageSource?>> AppIcons = new();

        public static readonly DependencyProperty ApplicationProperty = DependencyProperty.RegisterAttached(
            "Application",
            typeof(ApplicationEntry),
            typeof(ResultIcon),
            new PropertyMetadata(null, OnApplicationChanged)
        );

        public static ApplicationEntry? GetApplication(DependencyObject element) =>
            (ApplicationEntry?)element.GetValue(ApplicationProperty);

        public static void SetApplication(DependencyObject element, ApplicationEntry? value) =>
            element.SetValue(ApplicationProperty, value);

        private static async void OnApplicationChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is not Image image)
                return;
            image.Source = null;
            if (e.NewValue is not ApplicationEntry app)
                return;
            var icon = await AppIcons.GetValue(
                app,
                static entry => Task.Run(() => ThumbnailProvider.GetImage(entry.LaunchPath, 64))
            );
            if (ReferenceEquals(GetApplication(image), app))
                image.Source = icon;
        }

        public static readonly DependencyProperty ResultProperty = DependencyProperty.RegisterAttached(
            "Result",
            typeof(SearchResult),
            typeof(ResultIcon),
            new PropertyMetadata(null, OnResultChanged)
        );

        public static void SetResult(DependencyObject element, SearchResult? value) =>
            element.SetValue(ResultProperty, value);

        public static SearchResult? GetResult(DependencyObject element) =>
            (SearchResult?)element.GetValue(ResultProperty);

        public static readonly DependencyProperty PreviewResultProperty = DependencyProperty.RegisterAttached(
            "PreviewResult",
            typeof(SearchResult),
            typeof(ResultIcon),
            new PropertyMetadata(null, OnPreviewResultChanged)
        );

        public static void SetPreviewResult(DependencyObject element, SearchResult? value) =>
            element.SetValue(PreviewResultProperty, value);

        public static SearchResult? GetPreviewResult(DependencyObject element) =>
            (SearchResult?)element.GetValue(PreviewResultProperty);

        private static void OnResultChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Image image)
                return;

            if (e.NewValue is not SearchResult result)
            {
                BindingOperations.ClearBinding(image, Image.SourceProperty);
                return;
            }

            var images = ResultImageCache.Get(result);
            images.EnsureIconLoading();
            BindingOperations.SetBinding(
                image,
                Image.SourceProperty,
                new Binding(nameof(ResultImages.Icon)) { Source = images }
            );
        }

        private static void OnPreviewResultChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Image image)
                return;

            if (e.NewValue is not SearchResult result)
            {
                BindingOperations.ClearBinding(image, Image.SourceProperty);
                return;
            }

            var images = ResultImageCache.Get(result);
            images.EnsurePreviewLoading();
            BindingOperations.SetBinding(
                image,
                Image.SourceProperty,
                new Binding(nameof(ResultImages.PreviewImage)) { Source = images }
            );
        }
    }
}
