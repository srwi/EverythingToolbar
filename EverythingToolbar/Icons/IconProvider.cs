using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Win32;
using Windows.Win32.UI.Shell;

namespace EverythingToolbar.Icons
{
    internal static class ImageScalingHelper
    {
        public static int GetScaledSize(int logicalSize)
        {
            double dpi = PInvoke.GetDpiForSystem();
            if (dpi < 96)
                dpi = 96;
            return (int)Math.Ceiling(logicalSize * dpi / 96.0);
        }

        public static BitmapSource SetLogicalSize(BitmapSource source, int logicalSize, bool downOnly = false)
        {
            double targetLogicalSize = logicalSize;
            if (downOnly)
            {
                double systemDpi = PInvoke.GetDpiForSystem();
                if (systemDpi < 96)
                    systemDpi = 96;

                double nativeLogicalSize = source.PixelWidth * 96.0 / systemDpi;
                targetLogicalSize = Math.Min(logicalSize, nativeLogicalSize);
            }

            if (targetLogicalSize <= 0)
                return source;

            double targetDpi = source.PixelWidth * 96.0 / targetLogicalSize;
            if (Math.Abs(source.DpiX - targetDpi) < 0.1)
                return source;

            int width = source.PixelWidth;
            int height = source.PixelHeight;
            var format = source.Format;
            int stride = (width * format.BitsPerPixel + 7) / 8;
            byte[] pixels = new byte[stride * height];
            source.CopyPixels(pixels, stride, 0);
            var result = BitmapSource.Create(
                width,
                height,
                targetDpi,
                targetDpi,
                format,
                source.Palette,
                pixels,
                stride
            );
            result.Freeze();
            return result;
        }
    }

    public static class ThumbnailProvider
    {
        public static ImageSource? GetImage(string filePath, int imageSize, bool allowUpscaling = true)
        {
            IShellItemImageFactory? imageFactory = null;
            try
            {
                int scaledSize = ImageScalingHelper.GetScaledSize(imageSize);

                PInvoke.SHCreateItemFromParsingName(filePath, null, out IShellItemImageFactory factory);
                imageFactory = factory;

                factory.GetImage(
                    new System.Drawing.Size(scaledSize, scaledSize),
                    SIIGBF.SIIGBF_RESIZETOFIT,
                    out var hBitmap
                );

                try
                {
                    var imageSource = Imaging.CreateBitmapSourceFromHBitmap(
                        hBitmap.DangerousGetHandle(),
                        IntPtr.Zero,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions()
                    );
                    imageSource.Freeze();
                    return ImageScalingHelper.SetLogicalSize(imageSource, imageSize, downOnly: !allowUpscaling);
                }
                finally
                {
                    hBitmap.Dispose();
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                if (imageFactory != null && Marshal.IsComObject(imageFactory))
                    Marshal.ReleaseComObject(imageFactory);
            }
        }
    }

    public static class IconProvider
    {
        private static readonly ConcurrentDictionary<string, ImageSource> IconByIndexAndScaleCache = new();
        private static readonly ConcurrentDictionary<string, int> ExtensionToIndexMap = new();

        private static readonly int FallbackDirectoryIconIndex;
        private static readonly Lazy<int> ExtraLargeIconSize = new(GetExtraLargeIconSize);

        static IconProvider()
        {
            FallbackDirectoryIconIndex = GetIconIndex("asdf1234", IconIndexType.DirectoryName);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct ShFileInfo
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SHGetFileInfo(
            string pszPath,
            uint dwFileAttributes,
            ref ShFileInfo psfi,
            uint cbSizeFileInfo,
            uint uFlags
        );

        private const uint ShgfiSmallicon = 0x000000001;
        private const uint ShgfiSysiconindex = 0x000004000;
        private const uint ShgfiUsefileattributes = 0x000000010;
        private const uint FileAttributeNormal = 0x00000080;
        private const uint FileAttributeDirectory = 0x00000010;

        public static ImageSource? GetImage(string path, bool isFile, int iconSize)
        {
            int iconIndexByExt;
            if (isFile)
            {
                var extension = Path.GetExtension(path);
                if (!ExtensionToIndexMap.TryGetValue(extension, out iconIndexByExt))
                {
                    iconIndexByExt = GetIconIndex($"asdf1234.{extension}", IconIndexType.ByFileName);
                    ExtensionToIndexMap.TryAdd(extension, iconIndexByExt);
                }
            }
            else
            {
                iconIndexByExt = FallbackDirectoryIconIndex;
            }

            var iconByIndexAndScaleCacheKey = iconIndexByExt + "_" + iconSize;
            if (!IconByIndexAndScaleCache.TryGetValue(iconByIndexAndScaleCacheKey, out var iconByExtAndScale))
            {
                iconByExtAndScale = GetIconFromSystemImageList(iconIndexByExt, iconSize);
                if (iconByExtAndScale != null)
                {
                    IconByIndexAndScaleCache.TryAdd(iconByIndexAndScaleCacheKey, iconByExtAndScale);
                }
            }

            return iconByExtAndScale;
        }

        // Can block on network paths (SHGetFileInfo touches the file system) - do not call on the UI thread.
        public static ImageSource? GetExactImage(string path, int iconSize)
        {
            int exactIconIndex = GetIconIndex(path, IconIndexType.ByFilePath);
            if (exactIconIndex < 0)
                return null;

            var exactIconCacheKey = exactIconIndex + "_" + iconSize;
            if (IconByIndexAndScaleCache.TryGetValue(exactIconCacheKey, out var cachedExactIcon))
                return cachedExactIcon;

            ImageSource? exactIcon = GetIconFromSystemImageList(exactIconIndex, iconSize);
            if (exactIcon != null)
                IconByIndexAndScaleCache.TryAdd(exactIconCacheKey, exactIcon);

            return exactIcon;
        }

        private static int GetIconIndex(string path, IconIndexType indexType)
        {
            ShFileInfo shfi = new();
            uint flags = ShgfiSysiconindex | ShgfiSmallicon;
            uint fileAttributes = 0;
            if (indexType == IconIndexType.ByFileName)
            {
                fileAttributes = FileAttributeNormal;
                flags |= ShgfiUsefileattributes;
            }
            else if (indexType == IconIndexType.DirectoryName)
            {
                fileAttributes = FileAttributeDirectory;
                flags |= ShgfiUsefileattributes;
            }
            if (SHGetFileInfo(path, fileAttributes, ref shfi, (uint)Marshal.SizeOf(shfi), flags) == IntPtr.Zero)
                return -1;
            return shfi.iIcon;
        }

        enum IconIndexType
        {
            ByFileName,
            ByFilePath,
            DirectoryName,
        }

        private const int IldTransparent = 0x00000001;
        private const int ShilLarge = 0;
        private const int ShilSmall = 1;
        private const int ShilExtralarge = 2;
        private const int ShilJumbo = 4;

        private static ImageSource? GetIconFromSystemImageList(int iconIndex, int iconSize)
        {
            if (iconIndex < 0)
                return null;

            // SHIL_SMALL, SHIL_LARGE, and SHIL_EXTRALARGE are already scaled to system DPI by Windows.
            int imageListType = GetImageListType(iconSize);
            BitmapSource? bitmap = GetBitmapFromImageList(imageListType, iconIndex);
            if (bitmap == null)
                return null;

            // Windows draws icons without a 256x256 frame unscaled into the top-left corner of SHIL_JUMBO.
            // Crop to the SHIL_EXTRALARGE bounds when all pixels outside them are transparent.
            if (imageListType == ShilJumbo)
            {
                bitmap = CropIfTopLeftSubIcon(bitmap, ExtraLargeIconSize.Value);
            }

            return ImageScalingHelper.SetLogicalSize(bitmap, iconSize);
        }

        private static unsafe BitmapSource? GetBitmapFromImageList(int imageListType, int iconIndex)
        {
            Windows.Win32.UI.Controls.IImageList? imageList = null;
            try
            {
                Guid iid = typeof(Windows.Win32.UI.Controls.IImageList).GUID;
                if (PInvoke.SHGetImageList(imageListType, &iid, out object ppv).Failed)
                    return null;
                imageList = (Windows.Win32.UI.Controls.IImageList)ppv;

                imageList.GetIcon(iconIndex, IldTransparent, out var hIcon);
                if (hIcon == null || hIcon.IsInvalid)
                    return null;

                try
                {
                    BitmapSource imageSource = Imaging.CreateBitmapSourceFromHIcon(
                        hIcon.DangerousGetHandle(),
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions()
                    );
                    imageSource.Freeze();
                    return imageSource;
                }
                finally
                {
                    hIcon.Dispose();
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                if (imageList != null && Marshal.IsComObject(imageList))
                    Marshal.ReleaseComObject(imageList);
            }
        }

        private static unsafe int GetExtraLargeIconSize()
        {
            Windows.Win32.UI.Controls.IImageList? imageList = null;
            try
            {
                Guid iid = typeof(Windows.Win32.UI.Controls.IImageList).GUID;
                if (PInvoke.SHGetImageList(ShilExtralarge, &iid, out object ppv).Failed)
                    return ImageScalingHelper.GetScaledSize(48);
                imageList = (Windows.Win32.UI.Controls.IImageList)ppv;
                imageList.GetIconSize(out int cx, out int cy);
                return Math.Max(cx, cy);
            }
            catch
            {
                return ImageScalingHelper.GetScaledSize(48);
            }
            finally
            {
                if (imageList != null && Marshal.IsComObject(imageList))
                    Marshal.ReleaseComObject(imageList);
            }
        }

        private static BitmapSource CropIfTopLeftSubIcon(BitmapSource bitmap, int subSize)
        {
            int width = bitmap.PixelWidth;
            int height = bitmap.PixelHeight;
            if (subSize <= 0 || subSize >= width || subSize >= height)
                return bitmap;

            if (bitmap.Format != PixelFormats.Bgra32 && bitmap.Format != PixelFormats.Pbgra32)
                return bitmap;

            int stride = width * 4;
            int byteCount = stride * height;
            byte[] pixels = ArrayPool<byte>.Shared.Rent(byteCount);
            try
            {
                bitmap.CopyPixels(pixels, stride, 0);

                for (int y = subSize; y < height; y++)
                {
                    int rowOffset = y * stride;
                    for (int x = 0; x < width; x++)
                    {
                        if (pixels[rowOffset + x * 4 + 3] != 0)
                            return bitmap;
                    }
                }

                for (int y = 0; y < subSize; y++)
                {
                    int rowOffset = y * stride;
                    for (int x = subSize; x < width; x++)
                    {
                        if (pixels[rowOffset + x * 4 + 3] != 0)
                            return bitmap;
                    }
                }

                bool hasContent = false;
                for (int y = 0; y < subSize && !hasContent; y++)
                {
                    int rowOffset = y * stride;
                    for (int x = 0; x < subSize; x++)
                    {
                        if (pixels[rowOffset + x * 4 + 3] != 0)
                        {
                            hasContent = true;
                            break;
                        }
                    }
                }

                if (!hasContent)
                    return bitmap;

                BitmapSource cropped = BitmapSource.Create(
                    subSize,
                    subSize,
                    bitmap.DpiX,
                    bitmap.DpiY,
                    bitmap.Format,
                    bitmap.Palette,
                    pixels,
                    stride
                );
                cropped.Freeze();
                return cropped;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(pixels);
            }
        }

        private static int GetImageListType(int iconSize)
        {
            if (iconSize <= 16)
                return ShilSmall;
            if (iconSize <= 32)
                return ShilLarge;
            if (iconSize <= 48)
                return ShilExtralarge;
            return ShilJumbo;
        }
    }
}
