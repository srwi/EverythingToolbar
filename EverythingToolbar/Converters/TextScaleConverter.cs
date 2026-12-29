using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace EverythingToolbar.Converters
{
    public static class TextScaleConverter
    {
        public const int DefaultPercent = 100;
        public const double MinimumPercent = 90;
        public const double MaximumPercent = 150;

        public static double Factor(int percent) =>
            Math.Clamp(percent, MinimumPercent, MaximumPercent) / DefaultPercent;

        // A page can supply its own typography, including local FontSize values on SettingItem labels.
        // Inherit the preference through navigation, then apply it only to the text itself.
        public static readonly DependencyProperty SettingsPercentProperty = DependencyProperty.RegisterAttached(
            "SettingsPercent",
            typeof(int),
            typeof(TextScaleConverter),
            new FrameworkPropertyMetadata(
                DefaultPercent,
                FrameworkPropertyMetadataOptions.Inherits
                    | FrameworkPropertyMetadataOptions.OverridesInheritanceBehavior,
                OnSettingsPercentChanged
            )
        );

        public static int GetSettingsPercent(DependencyObject element) =>
            (int)element.GetValue(SettingsPercentProperty);

        public static void SetSettingsPercent(DependencyObject element, int value) =>
            element.SetValue(SettingsPercentProperty, value);

        private static readonly DependencyProperty InheritedFontOverrideProperty = DependencyProperty.RegisterAttached(
            "InheritedFontOverride",
            typeof(double),
            typeof(TextScaleConverter)
        );

        private static void OnSettingsPercentChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is not FrameworkElement element || element is not (TextBlock or TextBox))
                return;

            // Wait for a newly navigated page to resolve its styles and template bindings.
            element.Loaded -= OnTextLoaded;
            if (!element.IsLoaded && (int)e.NewValue != DefaultPercent)
                element.Loaded += OnTextLoaded;
            else
                ApplySettingsFont(element);
        }

        private static void OnTextLoaded(object sender, RoutedEventArgs e)
        {
            var element = (FrameworkElement)sender;
            element.Loaded -= OnTextLoaded;
            ApplySettingsFont(element);
        }

        private static void ApplySettingsFont(FrameworkElement element)
        {
            if (element is TextBlock block)
            {
                var family = block.FontFamily.Source ?? "";
                if (
                    block.TemplatedParent is TextBox
                    || family.Contains("Icon", StringComparison.OrdinalIgnoreCase)
                    || family.Contains("MDL2", StringComparison.OrdinalIgnoreCase)
                )
                    return;
            }

            // Undo just our previous adjustment. Recover the live source even when a style or parent changed.
            var fontSize = TextElement.FontSizeProperty;
            if (element.ReadLocalValue(InheritedFontOverrideProperty) is double previous)
            {
                if (Equals(element.ReadLocalValue(fontSize), previous))
                    element.ClearValue(fontSize);
                element.ClearValue(InheritedFontOverrideProperty);
            }
            else
                element.InvalidateProperty(fontSize);

            var percent = GetSettingsPercent(element);
            if (percent == DefaultPercent)
                return;

            var size = (double)element.GetValue(fontSize) * Factor(percent);
            // WPF can discard SetCurrentValue for an inherited value. Only that case needs a temporary local size.
            if (DependencyPropertyHelper.GetValueSource(element, fontSize).BaseValueSource == BaseValueSource.Inherited)
            {
                element.SetValue(InheritedFontOverrideProperty, size);
                element.SetValue(fontSize, size);
            }
            else
                element.SetCurrentValue(fontSize, size);
        }
    }
}
