using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using ExtractNow.Interop;

namespace ExtractNow.Views;

public class ProgressWindow : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private IOperationsProgressDialog? _dialog;
    private IShellItem? _sourceItem;
    private IShellItem? _destItem;
    private string? _archivePath;
    private string? _destPath;
    private CancellationTokenSource? _cancellation;
    private DispatcherTimer? _cancelPollTimer;
    private bool _disposed;

    public CancellationTokenSource? Cancellation
    {
        get => _cancellation;
        set
        {
            _cancellation = value;
            StartCancelPolling();
        }
    }

    public ProgressWindow()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
    }

    public void Show()
    {
        var comType = Type.GetTypeFromCLSID(new Guid("F8383852-FCD3-11d1-A6B9-006097DF5BD4"));
        if (comType == null)
            throw new InvalidOperationException("The Windows Shell progress dialog (CLSID_ProgressDialog) is not available on this system.");

        _dialog = (IOperationsProgressDialog)Activator.CreateInstance(comType)!;
        _dialog.StartProgressDialog(IntPtr.Zero, OPPROGDLGF.DEFAULT);
        _dialog.SetOperation(SPACTION.COPYING);
        _dialog.SetMode(PDMODE.DEFAULT);

        UpdateNativeLocations();
    }

    public void SetArchiveName(string name)
    {
        _archivePath = name;
        UpdateNativeLocations();
    }

    public void SetDestination(string path)
    {
        _destPath = path;
        UpdateNativeLocations();
    }

    public void SetProgress(int percent)
    {
        if (_dialog == null) return;
        percent = Math.Clamp(percent, 0, 100);
        _dialog.UpdateProgress((ulong)percent, 100, 0, 0, 0, 0);
    }

    public void SetStatus(string status)
    {
    }

    public void Close()
    {
        Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _cancelPollTimer?.Stop();

        if (_dialog != null)
        {
            try { _dialog.StopProgressDialog(); } catch { }
            try { Marshal.ReleaseComObject(_dialog); } catch { }
            _dialog = null;
        }

        if (_sourceItem != null)
        {
            try { Marshal.ReleaseComObject(_sourceItem); } catch { }
            _sourceItem = null;
        }

        if (_destItem != null)
        {
            try { Marshal.ReleaseComObject(_destItem); } catch { }
            _destItem = null;
        }
    }

    private void UpdateNativeLocations()
    {
        if (_dialog == null || _archivePath == null || _destPath == null)
            return;

        try
        {
            var sourceItem = SHCreateItemFromParsingName(_archivePath, IntPtr.Zero, new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"));
            var destItem = SHCreateItemFromParsingName(_destPath, IntPtr.Zero, new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"));

            _dialog.UpdateLocations(sourceItem, destItem);

            if (_sourceItem != null) try { Marshal.ReleaseComObject(_sourceItem); } catch { }
            if (_destItem != null) try { Marshal.ReleaseComObject(_destItem); } catch { }

            _sourceItem = sourceItem;
            _destItem = destItem;
        }
        catch
        {
        }
    }

    private void StartCancelPolling()
    {
        if (_cancelPollTimer != null) return;

        _cancelPollTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _cancelPollTimer.Tick += OnPollCancellation;
        _cancelPollTimer.Start();
    }

    private void OnPollCancellation(object? sender, EventArgs e)
    {
        if (_dialog == null || _cancellation == null) return;
        if (_cancellation.IsCancellationRequested) return;

        try
        {
            int hr = _dialog.GetOperationStatus(out var status);
            if (hr == 0 && (status & OPPROGDLGSTATUS.CANCELED) != 0)
            {
                _cancellation.Cancel();
            }
        }
        catch
        {
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern IShellItem SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        IntPtr pbc,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid);
}
