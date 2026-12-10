using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PDFPageComposer.App.Converters;

public sealed class BgraImageConverter : IMultiValueConverter
{
    /// <summary>
    /// One frozen bitmap per pixel buffer: a page shown in many cards (source list, output tray, preview grid, the
    /// same page added many times) is decoded once. Entries go away with their pixel buffer.
    /// </summary>
    private static readonly ConditionalWeakTable<byte[], BitmapSource> Cache = new();

    public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 4 ||
            values[0] is not byte[] { Length: > 0 } pixels ||
            values[1] is not int pixelWidth ||
            values[2] is not int pixelHeight ||
            values[3] is not int stride ||
            pixelWidth <= 0 ||
            pixelHeight <= 0 ||
            stride <= 0 ||
            (long)stride * pixelHeight > pixels.Length)
        {
            return null;
        }

        if (Cache.TryGetValue(pixels, out var cached) &&
            cached.PixelWidth == pixelWidth &&
            cached.PixelHeight == pixelHeight)
        {
            return cached;
        }

        var bitmap = BitmapSource.Create(
            pixelWidth,
            pixelHeight,
            96,
            96,
            PixelFormats.Bgra32,
            null,
            pixels,
            stride);
        bitmap.Freeze();
        Cache.AddOrUpdate(pixels, bitmap);
        return bitmap;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
