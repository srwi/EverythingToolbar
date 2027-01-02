using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace EverythingToolbar.Converters
{
    public class FontSizeFromHeightConverter : MarkupExtension, IMultiValueConverter
    {
        private const double BaseHeight = 32.0;
        private const double BaseFontSize = 15.0;
        private const double ScaleRate = 0.25; // 1 DIP font reduction per 4 DIP height reduction

        public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
        {
            if (values[0] is not double height || !double.IsFinite(height) || height <= 0)
                return BaseFontSize;

            double baseSize = Math.Clamp(Math.Round(BaseFontSize - (BaseHeight - height) * ScaleRate, 1), 12, 15);
            if (
                values[2] is not double factor
                || factor <= 1
                || values[1] is not double lineSpacing
                || lineSpacing <= 0
                || values[3] is not Thickness padding
                || values[4] is not Thickness border
            )
                return baseSize;

            // The shell fixes the taskbar height. Leave room for the text box border and padding.
            double contentHeight = height - padding.Top - padding.Bottom - border.Top - border.Bottom;
            double available = Math.Max(baseSize, contentHeight / lineSpacing);
            return Math.Min(baseSize * factor, available);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException("This converter cannot be used in two-way binding.");

        public override object ProvideValue(IServiceProvider serviceProvider) => this;
    }
}
