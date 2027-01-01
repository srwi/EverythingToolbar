using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Icons;

namespace EverythingToolbar.Behaviors
{
    public static class ResultIcon
    {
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

        private static void OnResultChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Image image)
                return;

            if (e.NewValue is not SearchResult result)
            {
                BindingOperations.ClearBinding(image, Image.SourceProperty);
                return;
            }

            ResultImages images = ResultImageCache.Get(result);
            images.EnsureIconLoading();
            BindingOperations.SetBinding(
                image,
                Image.SourceProperty,
                new Binding(nameof(ResultImages.Icon)) { Source = images }
            );
        }
    }
}
