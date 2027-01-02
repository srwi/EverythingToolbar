using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;
using CommunityToolkit.Mvvm.DependencyInjection;

namespace EverythingToolbar.Markup
{
    public sealed class ScaledSizeExtension(string value) : MarkupExtension, IValueConverter
    {
        private readonly double _size = (double)new LengthConverter().ConvertFromInvariantString(value)!;

        public override object ProvideValue(IServiceProvider serviceProvider) =>
            new Binding(nameof(TextScaleService.Factor))
            {
                Source = Ioc.Default.GetRequiredService<TextScaleService>(),
                Mode = BindingMode.OneWay,
                Converter = this,
                FallbackValue = _size,
            }.ProvideValue(serviceProvider);

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is double factor ? _size * factor : _size;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            Binding.DoNothing;
    }
}
