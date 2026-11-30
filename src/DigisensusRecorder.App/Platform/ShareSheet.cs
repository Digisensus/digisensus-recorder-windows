using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using DigisensusRecorder.Core;
using Windows.ApplicationModel.DataTransfer;
using WinRT;

namespace DigisensusRecorder.App;

public static class ShareSheet
{
    private static readonly Guid ManagerInterface = new("a5caee9b-8708-49d1-8d36-67d25a8da00c");
    private static readonly ConditionalWeakTable<Window, Offer> Offers = [];

    [ComImport]
    [Guid("3A3DCD6C-3EAB-43DC-BCDE-45671CE800C8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDataTransferManagerInterop
    {
        IntPtr GetForWindow(IntPtr window, in Guid riid);

        void ShowShareUIForWindow(IntPtr window);
    }

    public static void Prepare(Window window, IAppLog log)
    {
        try
        {
            Offers.Add(window, new Offer(window, log));
        }
        catch (Exception error) when (error is COMException or InvalidCastException or NotSupportedException or TypeLoadException)
        {
            log.Write($"share: not available: {error.Message}");
        }
    }

    public static bool Show(Window window, string title, string text)
    {
        if (text.Length == 0 || !Offers.TryGetValue(window, out var offer)) return false;
        return offer.Show(title, text);
    }

    private sealed class Offer
    {
        private readonly IntPtr handle;
        private readonly IDataTransferManagerInterop interop;
        private readonly DataTransferManager manager;
        private readonly IAppLog log;
        private string title = "";
        private string text = "";

        public Offer(Window window, IAppLog log)
        {
            this.log = log;
            handle = new WindowInteropHelper(window).EnsureHandle();
            interop = DataTransferManager.As<IDataTransferManagerInterop>();
            manager = MarshalInterface<DataTransferManager>.FromAbi(interop.GetForWindow(handle, ManagerInterface));
            manager.DataRequested += Provide;
        }

        public bool Show(string title, string text)
        {
            this.title = title;
            this.text = text;
            try
            {
                interop.ShowShareUIForWindow(handle);
                return true;
            }
            catch (Exception error) when (error is COMException or InvalidCastException)
            {
                log.Write($"share: could not open: {error.Message}");
                return false;
            }
        }

        private void Provide(DataTransferManager sender, DataRequestedEventArgs asked)
        {
            try
            {
                asked.Request.Data.Properties.Title = title.Length > 0 ? title : AppPaths.AppName;
                asked.Request.Data.SetText(text);
                log.Write($"share: gave {text.Length} characters");
            }
            catch (Exception error)
            {
                log.Write($"share: {error.GetType().Name}: {error.Message}");
                asked.Request.FailWithDisplayText(error.Message);
            }
        }
    }
}
