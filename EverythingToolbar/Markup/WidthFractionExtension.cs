using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace EverythingToolbar.Markup
{
    public sealed class WidthFractionExtension(string elementName, double fraction) : MarkupExtension, IValueConverter
    {
        public override object ProvideValue(IServiceProvider serviceProvider) =>
            new Binding(nameof(FrameworkElement.ActualWidth))
            {
                ElementName = elementName,
                Converter = this,
            }.ProvideValue(serviceProvider);

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is double width && width > 0 ? width * fraction : double.PositiveInfinity;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            Binding.DoNothing;
    }
}
