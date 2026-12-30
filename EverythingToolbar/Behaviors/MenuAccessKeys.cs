using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace EverythingToolbar.Behaviors
{
    public static class MenuAccessKeys
    {
        public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
            "Enabled",
            typeof(bool),
            typeof(MenuAccessKeys),
            new PropertyMetadata(false, OnEnabledChanged)
        );

        public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

        public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);

        public static readonly DependencyProperty PreferredKeyProperty = DependencyProperty.RegisterAttached(
            "PreferredKey",
            typeof(char),
            typeof(MenuAccessKeys),
            new PropertyMetadata('\0')
        );

        public static void SetPreferredKey(DependencyObject element, char value) =>
            element.SetValue(PreferredKeyProperty, value);

        public static char GetPreferredKey(DependencyObject element) => (char)element.GetValue(PreferredKeyProperty);

        private static readonly DependencyProperty OriginalHeaderProperty = DependencyProperty.RegisterAttached(
            "OriginalHeader",
            typeof(string),
            typeof(MenuAccessKeys),
            new PropertyMetadata(null)
        );

        private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not ContextMenu contextMenu)
                return;

            contextMenu.Opened -= OnContextMenuOpened;
            if ((bool)e.NewValue)
            {
                contextMenu.Opened += OnContextMenuOpened;
            }
        }

        private static void OnContextMenuOpened(object sender, RoutedEventArgs e)
        {
            if (sender is ContextMenu contextMenu)
            {
                Apply(contextMenu);
            }
        }

        public static void Apply(ItemsControl container)
        {
            List<MenuItem> items = container.Items.OfType<MenuItem>().ToList();
            List<(MenuItem Item, string RawHeader, char PreferredKey)> entries = [];

            foreach (MenuItem item in items)
            {
                char preferredKey = char.ToUpperInvariant(GetPreferredKey(item));
                if (!item.IsEnabled && preferredKey == '\0')
                    continue;

                string? raw = (string?)item.GetValue(OriginalHeaderProperty);
                if (raw == null)
                {
                    if (item.Header is not string headerText || string.IsNullOrEmpty(headerText))
                        continue;

                    raw = headerText;
                    item.SetValue(OriginalHeaderProperty, raw);
                }

                entries.Add((item, raw, preferredKey));
            }

            HashSet<char> usedKeys = [];
            HashSet<MenuItem> assigned = [];

            // Pass 1: assign preferred keys that appear directly in the localized label.
            foreach ((MenuItem item, string raw, char preferredKey) in entries)
            {
                if (preferredKey == '\0' || usedKeys.Contains(preferredKey))
                    continue;

                if (TryFindCharIndex(raw, c => char.ToUpperInvariant(c) == preferredKey, out int index))
                {
                    SetHeaderIfChanged(item, InsertAccessKey(raw, index));
                    usedKeys.Add(preferredKey);
                    assigned.Add(item);
                }
            }

            // Pass 2: assign preferred keys to non-Latin labels before Latin fallbacks can claim them.
            foreach ((MenuItem item, string raw, char preferredKey) in entries)
            {
                if (assigned.Contains(item) || preferredKey == '\0' || usedKeys.Contains(preferredKey))
                    continue;

                if (!ContainsAsciiLetter(raw))
                {
                    SetHeaderIfChanged(item, AppendAccessKey(raw, preferredKey));
                    usedKeys.Add(preferredKey);
                    assigned.Add(item);
                }
            }

            // Pass 3: pick the first free ASCII letter for remaining Latin labels, falling back to preferred key.
            foreach ((MenuItem item, string raw, char preferredKey) in entries)
            {
                if (assigned.Contains(item))
                    continue;

                if (
                    TryFindCharIndex(
                        raw,
                        c => IsAsciiLetter(c) && !usedKeys.Contains(char.ToUpperInvariant(c)),
                        out int index
                    )
                )
                {
                    SetHeaderIfChanged(item, InsertAccessKey(raw, index));
                    usedKeys.Add(char.ToUpperInvariant(raw[index]));
                }
                else if (preferredKey != '\0' && !usedKeys.Contains(preferredKey))
                {
                    SetHeaderIfChanged(item, AppendAccessKey(raw, preferredKey));
                    usedKeys.Add(preferredKey);
                }
                else
                {
                    SetHeaderIfChanged(item, EscapeAccessKeys(raw));
                }
            }
        }

        private static void SetHeaderIfChanged(MenuItem item, string header)
        {
            if (!Equals(item.Header, header))
            {
                item.Header = header;
            }
        }

        private static bool ContainsAsciiLetter(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (IsAsciiLetter(text[i]))
                    return true;
            }

            return false;
        }

        private static bool TryFindCharIndex(string text, Func<char, bool> predicate, out int index)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (IsWordStart(text, i) && predicate(text[i]))
                {
                    index = i;
                    return true;
                }
            }

            for (int i = 0; i < text.Length; i++)
            {
                if (predicate(text[i]))
                {
                    index = i;
                    return true;
                }
            }

            index = -1;
            return false;
        }

        private static bool IsWordStart(string text, int index) => index == 0 || !char.IsLetterOrDigit(text[index - 1]);

        private static bool IsAsciiLetter(char c) => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z';

        private static string EscapeAccessKeys(string text) => text.Replace("_", "__");

        private static string InsertAccessKey(string raw, int index) =>
            EscapeAccessKeys(raw[..index]) + "_" + EscapeAccessKeys(raw[index..]);

        private static string AppendAccessKey(string raw, char upperKey)
        {
            if (raw.EndsWith("..."))
                return EscapeAccessKeys(raw[..^3]) + $" (_{upperKey})...";

            if (raw.EndsWith('…'))
                return EscapeAccessKeys(raw[..^1]) + $" (_{upperKey})…";

            return EscapeAccessKeys(raw) + $" (_{upperKey})";
        }
    }
}
