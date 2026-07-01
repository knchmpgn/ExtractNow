using System;
using System.Runtime.InteropServices;

namespace ExtractNow.Interop;

[ComImport]
[Guid("F8383852-FCD3-11d1-A6B9-006097DF5BD4")]
internal class ProgressDialogCoClass { }

[ComImport]
[Guid("0C9FB851-E5C9-43EB-A370-F0677B13874C")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IOperationsProgressDialog
{
    void StartProgressDialog(IntPtr hwndOwner, OPPROGDLGF flags);
    void StopProgressDialog();
    void SetOperation(SPACTION spaction);
    void SetMode(PDMODE mode);
    void UpdateProgress(ulong ullPointsCurrent, ulong ullPointsTotal, ulong ullSizeCurrent, ulong ullSizeTotal, ulong ullItemsCurrent, ulong ullItemsTotal);
    void UpdateLocations(IShellItem psiSource, IShellItem psiTarget);
    void ResetTimer();
    void PauseTimer();
    void ResumeTimer();
    void GetMilliseconds(out uint pullElapsed, out uint pullRemaining);

    [PreserveSig]
    int GetOperationStatus(out OPPROGDLGSTATUS popstatus);
}

[ComImport]
[Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItem
{
}

[Flags]
internal enum OPPROGDLGF : uint
{
    DEFAULT = 0,
    MODAL = 0x00000001,
    NOMINIMIZE = 0x00000002,
    DONTDISPLAYSOURCEPATH = 0x00000200,
    DONTDISPLAYDESTPATH = 0x00000400,
    NOMULTIPLEESTIMATES = 0x00000800,
    DONTDISPLAYLOCATIONS = 0x00001000,
}

internal enum SPACTION : uint
{
    NONE = 0,
    MOVING = 1,
    COPYING = 2,
    RECYCLING = 3,
    APPLYINGATTRIBS = 4,
    DOWNLOADING = 5,
    SEARCHING_FOR_FILES = 6,
    SEARCHING_INTERNET = 7,
    CALCULATING = 8,
    UPLOADING = 9,
    SEARCHING_FOR_COMPUTERS = 10,
    DELETING = 11,
    RENAMING = 12,
}

internal enum PDMODE : uint
{
    DEFAULT = 0,
    RUN = 1,
    PREFLIGHT = 2,
    UNDOING = 3,
    ERRORS = 4,
    INDETERMINATE = 5,
}

[Flags]
internal enum OPPROGDLGSTATUS : uint
{
    IN_PROGRESS = 0x00000001,
    CANCELED = 0x00000002,
    PAUSED = 0x00000004,
}
