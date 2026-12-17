using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Properties;

namespace EverythingToolbar.Converters
{
    public enum ResultField
    {
        IsFileSystem,
        Type,
        Path,
        FullPath,
        HighlightedPath,
        Size,
        Extension,
        DateModified,
        Subtitle,
        HighlightedSubtitle,
        Summary,
    }

    public sealed class ResultFieldConverter : MarkupExtension, IValueConverter
    {
        public ResultField Field { get; set; }

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is not SearchResultItem item)
                return null;

            var file = item as SearchResult;
            return Field switch
            {
                ResultField.IsFileSystem => file != null,
                ResultField.Type => TypeLabel(item.Kind),
                ResultField.FullPath => file?.FullPathAndFileName,
                ResultField.Path => file?.Path,
                ResultField.HighlightedPath => file?.HighlightedPath ?? "",
                ResultField.Size => file?.HumanReadableFileSize ?? "",
                ResultField.Extension => file?.Extension ?? "",
                ResultField.DateModified => file?.HumanReadableDateModified ?? "",
                ResultField.Subtitle => file?.Path ?? TypeLabel(item.Kind),
                ResultField.HighlightedSubtitle => file?.HighlightedPath ?? TypeLabel(item.Kind),
                ResultField.Summary => file?.HumanReadableDateModified ?? TypeLabel(item.Kind),
                _ => throw new ArgumentOutOfRangeException(nameof(Field)),
            };
        }

        private static string TypeLabel(ResultKind kind) =>
            kind switch
            {
                ResultKind.File => Resources.DefaultFilterFile,
                ResultKind.Folder => Resources.DefaultFilterFolder,
                ResultKind.Application => Resources.StartMenuApplication,
                ResultKind.WindowsSetting => Resources.StartMenuSetting,
                _ => throw new ArgumentOutOfRangeException(nameof(kind)),
            };

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();

        public override object ProvideValue(IServiceProvider serviceProvider) => this;
    }
}
