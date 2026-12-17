using System;
using System.Collections.Generic;
using System.Linq;
using EverythingToolbar.Core.Data;
using EverythingToolbar.Core.Search;

namespace EverythingToolbar.App.Search
{
    public sealed class EverythingSorting(IEverythingClient everything, ISettings settings) : ISearchSorting
    {
        private sealed record EverythingSortOption(SortBy Key)
            : SortOption(
                $"SortBy{Key}",
                Key switch
                {
                    SortBy.Name => ResultColumn.Name,
                    SortBy.Path => ResultColumn.Path,
                    SortBy.Size => ResultColumn.Size,
                    SortBy.Extension => ResultColumn.Extension,
                    SortBy.DateModified => ResultColumn.DateModified,
                    _ => null,
                }
            );

        private bool _overrideKey;
        private bool _overrideDirection;

        public IReadOnlyList<SortOption> Options { get; } =
            Enum.GetValues<SortBy>().Select(key => new EverythingSortOption(key)).ToArray();

        internal SortBy GetKey(Filter filter) =>
            !_overrideKey && filter.SortBy is { } key ? key : (SortBy)settings.SortBy;

        internal bool IsDescending(Filter filter) =>
            !_overrideDirection && filter.SortBy != null ? filter.SortDescending : settings.IsSortDescending;

        public SortOrder Current(Filter filter) => new(Options[(int)GetKey(filter)], IsDescending(filter));

        public bool IsSortSetting(string setting) =>
            setting is nameof(ISettings.SortBy) or nameof(ISettings.IsSortDescending);

        public void ResetOverrides()
        {
            _overrideKey = false;
            _overrideDirection = false;
        }

        public bool TrySet(Filter filter, SortOption? option, bool? descending)
        {
            if (option != null)
            {
                if (option is not EverythingSortOption { Key: var key })
                    return false;
                if (
                    (descending == null || key != GetKey(filter))
                    && key is not (SortBy.TypeName or SortBy.FileListFilename)
                    && !everything.GetIsFastSort(key, descending ?? IsDescending(filter))
                )
                    return false;

                _overrideKey = true;
                settings.SortBy = (int)key;
            }

            if (descending is { } direction)
            {
                _overrideDirection = true;
                settings.IsSortDescending = direction;
            }
            return true;
        }
    }
}
