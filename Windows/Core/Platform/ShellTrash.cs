using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace AbuCleaner.Core;

[GeneratedComInterface, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
internal partial interface IShellItem
{
    void BindToHandler(nint context, in Guid handler, in Guid type, out nint result);
    void GetParent(out nint parent);
    [PreserveSig] int GetDisplayName(uint kind, out nint name);
    void GetAttributes(uint mask, out uint attributes);
    void Compare(nint other, uint hint, out int order);
}

[GeneratedComInterface, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")]
internal partial interface IFileOperationProgressSink
{
    [PreserveSig] int StartOperations();
    [PreserveSig] int FinishOperations(int result);
    [PreserveSig] int PreRenameItem(uint flags, nint item, nint name);
    [PreserveSig] int PostRenameItem(uint flags, nint item, nint name, int result, nint created);
    [PreserveSig] int PreMoveItem(uint flags, nint item, nint target, nint name);
    [PreserveSig] int PostMoveItem(uint flags, nint item, nint target, nint name, int result, nint created);
    [PreserveSig] int PreCopyItem(uint flags, nint item, nint target, nint name);
    [PreserveSig] int PostCopyItem(uint flags, nint item, nint target, nint name, int result, nint created);
    [PreserveSig] int PreDeleteItem(uint flags, nint item);
    [PreserveSig] int PostDeleteItem(uint flags, nint item, int result, IShellItem? created);
    [PreserveSig] int PreNewItem(uint flags, nint target, nint name);
    [PreserveSig] int PostNewItem(uint flags, nint target, nint name, nint template, uint attributes, int result, nint created);
    [PreserveSig] int UpdateProgress(uint total, uint done);
    [PreserveSig] int ResetTimer();
    [PreserveSig] int PauseTimer();
    [PreserveSig] int ResumeTimer();
}

[GeneratedComInterface, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
internal partial interface IFileOperation
{
    void Advise(IFileOperationProgressSink sink, out uint cookie);
    void Unadvise(uint cookie);
    void SetOperationFlags(uint flags);
    void SetProgressMessage(nint message);
    void SetProgressDialog(nint dialog);
    void SetProperties(nint properties);
    void SetOwnerWindow(nint window);
    void ApplyPropertiesToItem(nint item);
    void ApplyPropertiesToItems(nint items);
    void RenameItem(nint item, nint name, nint sink);
    void RenameItems(nint items, nint name);
    void MoveItem(nint item, nint target, nint name, nint sink);
    void MoveItems(nint items, nint target);
    void CopyItem(nint item, nint target, nint name, nint sink);
    void CopyItems(nint items, nint target);
    void DeleteItem(IShellItem item, nint sink);
    void DeleteItems(nint items);
    void NewItem(nint target, uint attributes, nint name, nint template, nint sink);
    [PreserveSig] int PerformOperations();
    [PreserveSig] int GetAnyOperationsAborted(out int aborted);
}

/// <summary>Achtet darauf, dass Windows wirklich in den Papierkorb legt, und merkt sich, wohin.</summary>
[GeneratedComClass]
internal sealed partial class RecycleSink : IFileOperationProgressSink
{
    private const uint RecycleIfPossible = 0x80;
    public bool WouldDelete { get; private set; }
    public int? Result { get; private set; }
    public string? Destination { get; private set; }

    public int PreDeleteItem(uint flags, nint item)
    {
        // Fehlt dieses Zeichen, würde Windows endgültig löschen. Dann bricht Abu Cleaner ab.
        if ((flags & RecycleIfPossible) != 0) return 0;
        WouldDelete = true;
        return unchecked((int)0x8000_4004);
    }
    public int PostDeleteItem(uint flags, nint item, int result, IShellItem? created)
    {
        Result = result;
        if (created is not null && created.GetDisplayName(0x8005_8000, out var name) >= 0) { Destination = Marshal.PtrToStringUni(name); Marshal.FreeCoTaskMem(name); }
        return 0;
    }
    public int StartOperations() => 0;
    public int FinishOperations(int result) => 0;
    public int PreRenameItem(uint flags, nint item, nint name) => 0;
    public int PostRenameItem(uint flags, nint item, nint name, int result, nint created) => 0;
    public int PreMoveItem(uint flags, nint item, nint target, nint name) => 0;
    public int PostMoveItem(uint flags, nint item, nint target, nint name, int result, nint created) => 0;
    public int PreCopyItem(uint flags, nint item, nint target, nint name) => 0;
    public int PostCopyItem(uint flags, nint item, nint target, nint name, int result, nint created) => 0;
    public int PreNewItem(uint flags, nint target, nint name) => 0;
    public int PostNewItem(uint flags, nint target, nint name, nint template, uint attributes, int result, nint created) => 0;
    public int UpdateProgress(uint total, uint done) => 0;
    public int ResetTimer() => 0;
    public int PauseTimer() => 0;
    public int ResumeTimer() => 0;
}

public sealed class NoBinException() : ReportedException(P("There’s no Recycle Bin here, or the item doesn’t fit in it. Abu Cleaner doesn’t delete anything permanently, so it stays where it is.", "Hier gibt es keinen Papierkorb, oder das Objekt passt nicht hinein. Abu Cleaner löscht nichts endgültig, deshalb bleibt es liegen."));

/// <summary>Legt über die Windows-Shell in den Papierkorb, genau wie der Explorer.</summary>
public sealed partial class SystemTrasher(RecycleBin bin) : ITrasher
{
    // Ohne Rückfragen und Fenster, in den Papierkorb, rückgängig im Explorer, bei Fehlern sofort anhalten.
    // 0x2000: Zu „Seite.htm“ gehörende Ordner werden nicht ungefragt mitgenommen.
    private const uint Flags = 0x4 | 0x10 | 0x200 | 0x400 | 0x2000 | 0x0008_0000 | 0x0010_0000 | 0x2000_0000;

    public string Trash(string path)
    {
        var stamp = FileStamp.Of(path);
        string? destination = null;
        Exception? problem = null;
        // Die Shell verlangt einen eigenen Faden mit Apartment.
        var worker = new Thread(() => { try { destination = Move(path); } catch (Exception error) { problem = error; } });
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        worker.Join();
        if (problem is not null) throw problem;
        if (destination is not null && Fs.Exists(destination)) return destination;
        return bin.Find(path, stamp) ?? throw new ReportedException(P("Windows moved the item but didn’t say where. Check the Recycle Bin.", "Windows hat das Objekt verschoben, aber nicht gesagt, wohin. Schau im Papierkorb nach."));
    }

    private static string? Move(string path)
    {
        var started = CoInitializeEx(0, 2);
        try
        {
            Marshal.ThrowExceptionForHR(CoCreateInstance(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"), 0, 7, typeof(IFileOperation).GUID, out var operation));
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, 0, typeof(IShellItem).GUID, out var item));
            var sink = new RecycleSink();
            operation.SetOperationFlags(Flags);
            operation.Advise(sink, out var cookie);
            operation.DeleteItem(item, 0);
            var result = operation.PerformOperations();
            operation.GetAnyOperationsAborted(out var aborted);
            operation.Unadvise(cookie);
            if (sink.WouldDelete) throw new NoBinException();
            if (sink.Result is < 0 and var failed) Marshal.ThrowExceptionForHR(failed);
            Marshal.ThrowExceptionForHR(result);
            if (aborted != 0 || Fs.Exists(path)) throw new ReportedException(P("Windows stopped the move. An app may still be using it.", "Windows hat das Verschieben abgebrochen. Vielleicht ist noch ein Programm damit beschäftigt."));
            return sink.Destination;
        }
        finally { if (started >= 0) CoUninitialize(); }
    }

    [LibraryImport("ole32.dll")] private static partial int CoInitializeEx(nint reserved, uint model);
    [LibraryImport("ole32.dll")] private static partial void CoUninitialize();
    [LibraryImport("ole32.dll")] private static partial int CoCreateInstance(in Guid type, nint outer, uint context, in Guid wanted, out IFileOperation result);
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)] private static partial int SHCreateItemFromParsingName(string path, nint context, in Guid wanted, out IShellItem item);
    [LibraryImport("shell32.dll")] internal static partial int SHUpdateRecycleBinIcon();
}
