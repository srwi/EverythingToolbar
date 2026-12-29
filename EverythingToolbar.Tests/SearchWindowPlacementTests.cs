using System;
using System.Drawing;
using EverythingToolbar.Behaviors;

namespace EverythingToolbar.Tests
{
    // dotnet run --project EverythingToolbar.Tests
    internal static class SearchWindowPlacementTests
    {
        public static void Main()
        {
            SelectMonitorForEachOpen();
            FitOnMonitorChange();
            RespectTaskbarAndAlignment();
            Console.WriteLine("Search window placement tests passed.");
        }

        private static void SelectMonitorForEachOpen()
        {
            string? primary = "main";
            var cursor = "secondary";
            var primaryReads = 0;

            string Select(bool hotkey, bool enabled, bool atCursor = false, string? toolbar = null) =>
                PopupLayout.SelectScreen(
                    atCursor,
                    hotkey,
                    enabled,
                    toolbar,
                    () =>
                    {
                        primaryReads++;
                        return primary;
                    },
                    () => cursor
                );

            Equal("secondary", Select(hotkey: true, enabled: false), "default hotkey");
            Equal("secondary", Select(hotkey: false, enabled: true), "regular toggle");
            Equal("secondary", Select(false, true, atCursor: true), "standalone Start menu");
            Equal("bar", Select(false, true, toolbar: "bar"), "attached Start menu");
            Equal("bar", Select(true, true, toolbar: "bar"), "attached hotkey");
            Equal("secondary", Select(true, true, atCursor: true, toolbar: "bar"), "explicit cursor wins");
            Equal(0, primaryReads, "unaffected paths must not query the primary monitor");

            Equal("main", Select(true, true), "standalone hotkey");
            primary = "new primary";
            Equal("new primary", Select(true, true), "primary changed while hidden");
            primary = null;
            Equal("secondary", Select(true, true), "missing primary");
            primary = cursor = "only";
            Equal("only", Select(true, true), "single monitor");
            Equal("only", Select(true, false), "single monitor with preference off");
        }

        private static void FitOnMonitorChange()
        {
            var large = new PopupLayout(
                new Rectangle(0, 0, 2560, 1392),
                new Rectangle(0, 1392, 2560, 48),
                Edge.Bottom,
                12
            );
            var small = new PopupLayout(
                new Rectangle(-1580, -210, 1560, 810),
                new Rectangle(-1600, 612, 1600, 48),
                Edge.Bottom,
                18
            );
            var original = large.FitSize(1400, 700, 1);
            Equal(new Size(1400, 700), original, "100% size");
            Equal(new Point(580, 680), large.GetPosition(original, null, true, false), "centered");

            var fitted = small.FitSize(1400, 700, 1.5);
            Equal(new Size(1524, 774), fitted, "150% size clipped to work area and margins");
            Equal(new Point(-1562, -192), small.GetPosition(fitted, null, true, false), "negative origin");
            Equal(original, large.FitSize(1400, 700, 1), "return to larger monitor");

            var narrow = new PopupLayout(
                new Rectangle(0, 0, 1024, 728),
                new Rectangle(0, 768, 1024, 0),
                Edge.Bottom,
                24
            );
            var minimum = narrow.FitSize(600, 300, 2);
            Equal(new Size(976, 600), minimum, "200% minimum width exceeds available space");
            Equal(new Point(24, 104), narrow.GetPosition(minimum, null, false, false), "no taskbar handle");
        }

        private static void RespectTaskbarAndAlignment()
        {
            var area = new Rectangle(0, 0, 1920, 1080);
            var bottom = new PopupLayout(area, new Rectangle(0, 1032, 1920, 48), Edge.Bottom, 15);
            var size = bottom.FitSize(703, 501, 1.25);
            Equal(new Size(879, 626), size, "125% pixel rounding");
            Equal(new Point(1026, 391), bottom.GetPosition(size, null, false, true), "right to left");
            var box = new Rectangle(900, 1032, 300, 48);
            Equal(new Point(900, 391), bottom.GetPosition(size, box, true, false), "toolbar before center");
            Equal(new Point(321, 391), bottom.GetPosition(size, box, false, true), "right-aligned toolbar");

            var top = new PopupLayout(area, new Rectangle(0, 0, 1920, 48), Edge.Top, 15);
            Equal(new Point(15, 63), top.GetPosition(size, null, false, false), "top bar");
            var left = new PopupLayout(area, new Rectangle(0, 0, 48, 1080), Edge.Left, 0);
            var sideBox = new Rectangle(0, 920, 48, 64);
            Equal(new Point(48, 454), left.GetPosition(size, sideBox, false, false), "left bar near bottom");
            var right = new PopupLayout(area, new Rectangle(1872, 0, 48, 1080), Edge.Right, 0);
            Equal(new Point(993, 0), right.GetPosition(size, null, false, false), "right bar");
        }

        private static void Equal<T>(T expected, T actual, string scenario)
            where T : IEquatable<T>
        {
            if (!expected.Equals(actual))
                throw new InvalidOperationException($"{scenario}: expected {expected}, got {actual}");
        }
    }
}
