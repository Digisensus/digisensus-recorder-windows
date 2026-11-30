using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DigisensusRecorder.App;

public static class AppIcon
{
    private static readonly Uri Source = new("pack://application:,,,/Assets/AppIcon.ico");
    private static ImageSource? large;

    public static ImageSource Large => large ??= LargestFrame();

    private static ImageSource LargestFrame()
    {
        var decoder = BitmapDecoder.Create(Source, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        return decoder.Frames.OrderByDescending(frame => frame.PixelWidth).First();
    }
}
