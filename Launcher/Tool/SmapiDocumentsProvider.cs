using Android.Database;
using Android.OS;
using Android.Provider;
using Android.Runtime;
using Android.Webkit;
using ModAnalyzer;
using System;
using System.IO;

namespace Launcher.Tool;

/// <summary>
/// Exposes the launcher's external files directory (Mods, Saves, ErrorLogs, save-backups)
/// to Android's system Files app and SAF-compatible file managers on Android 11-16+
/// without requiring restricted Android/data access, root, or Shizuku.
/// Registered in AndroidManifest.xml with android.permission.MANAGE_DOCUMENTS.
/// </summary>
[Register("abc.smapi.gameloader.SmapiDocumentsProvider")]
public sealed class SmapiDocumentsProvider : DocumentsProvider
{
    public const string Authority = "abc.smapi.gameloader.documents";
    public const string RootId = "smapi_files";

    static readonly string[] DefaultRootProjection =
    {
        DocumentsContract.Root.ColumnRootId,
        DocumentsContract.Root.ColumnFlags,
        DocumentsContract.Root.ColumnIcon,
        DocumentsContract.Root.ColumnTitle,
        DocumentsContract.Root.ColumnSummary,
        DocumentsContract.Root.ColumnDocumentId,
        DocumentsContract.Root.ColumnAvailableBytes,
    };

    static readonly string[] DefaultDocumentProjection =
    {
        DocumentsContract.Document.ColumnDocumentId,
        DocumentsContract.Document.ColumnMimeType,
        DocumentsContract.Document.ColumnDisplayName,
        DocumentsContract.Document.ColumnLastModified,
        DocumentsContract.Document.ColumnFlags,
        DocumentsContract.Document.ColumnSize,
    };

    public override bool OnCreate()
    {
        try
        {
            string root = GetRootDir();
            if (!string.IsNullOrEmpty(root))
                Directory.CreateDirectory(root);
        }
        catch (Exception ex)
        {
            Console.WriteLine("SmapiDocumentsProvider.OnCreate failed: " + ex);
        }
        return true;
    }

    string GetRootDir()
    {
        var dir = Context?.GetExternalFilesDir(null);
        return dir?.AbsolutePath ?? FileTool.ExternalFilesDir;
    }

    public override ICursor QueryRoots(string[] projection)
    {
        var cursor = new MatrixCursor(projection ?? DefaultRootProjection);
        string rootDir = GetRootDir();
        if (string.IsNullOrEmpty(rootDir))
            return cursor;

        long availableBytes = -1;
        try
        {
            Directory.CreateDirectory(rootDir);
            availableBytes = new StatFs(rootDir).AvailableBytes;
        }
        catch (Exception)
        {
            // Ignore StatFs error; -1 signals unknown free space to Files app
        }

        int flags = (int)(DocumentRootFlags.SupportsCreate
            | DocumentRootFlags.LocalOnly
            | DocumentRootFlags.SupportsIsChild);

        var row = cursor.NewRow();
        row.Add(DocumentsContract.Root.ColumnRootId, RootId);
        row.Add(DocumentsContract.Root.ColumnFlags, flags);
        row.Add(DocumentsContract.Root.ColumnIcon, Resource.Drawable.smapi_icon);
        row.Add(DocumentsContract.Root.ColumnTitle, "SMAPI Launcher");
        row.Add(DocumentsContract.Root.ColumnSummary, "Mods, Saves & Logs");
        row.Add(DocumentsContract.Root.ColumnDocumentId, DocumentPathMapper.RootDocumentId);
        if (availableBytes >= 0)
            row.Add(DocumentsContract.Root.ColumnAvailableBytes, availableBytes);

        return cursor;
    }

    public override ICursor QueryDocument(string documentId, string[] projection)
    {
        string rootDir = GetRootDir();
        string fullPath = ResolveOrThrow(rootDir, documentId);

        var cursor = new MatrixCursor(projection ?? DefaultDocumentProjection);
        IncludeEntry(cursor, rootDir, fullPath, documentId);
        return cursor;
    }

    public override ICursor QueryChildDocuments(string parentDocumentId, string[] projection, string sortOrder)
    {
        string rootDir = GetRootDir();
        string parentDir = ResolveOrThrow(rootDir, parentDocumentId);

        var cursor = new MatrixCursor(projection ?? DefaultDocumentProjection);
        if (!Directory.Exists(parentDir))
            return cursor;

        string[] entries;
        try
        {
            entries = Directory.GetFileSystemEntries(parentDir);
        }
        catch (Exception)
        {
            return cursor;
        }

        // Folders first, then files alphabetically
        Array.Sort(entries, (a, b) =>
        {
            bool aDir = Directory.Exists(a);
            bool bDir = Directory.Exists(b);
            if (aDir != bDir)
                return aDir ? -1 : 1;
            return string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);
        });

        foreach (string entry in entries)
        {
            if (DocumentPathMapper.TryBuildDocumentId(rootDir, entry, out string childDocId))
                IncludeEntry(cursor, rootDir, entry, childDocId);
        }

        return cursor;
    }

    public override ParcelFileDescriptor OpenDocument(string documentId, string mode, CancellationSignal signal)
    {
        string rootDir = GetRootDir();
        string fullPath = ResolveOrThrow(rootDir, documentId);
        if (Directory.Exists(fullPath))
            throw new Java.IO.FileNotFoundException("Cannot open directory as file: " + documentId);

        var accessMode = ParcelFileDescriptor.ParseMode(mode);
        return ParcelFileDescriptor.Open(new Java.IO.File(fullPath), accessMode);
    }

    public override string CreateDocument(string parentDocumentId, string mimeType, string displayName)
    {
        if (!DocumentPathMapper.IsValidSingleName(displayName))
            throw new Java.Lang.IllegalArgumentException("Invalid file name: " + displayName);

        string rootDir = GetRootDir();
        string parentDir = ResolveOrThrow(rootDir, parentDocumentId);
        if (!Directory.Exists(parentDir))
            throw new Java.IO.FileNotFoundException("Parent directory not found: " + parentDocumentId);

        bool isDir = string.Equals(mimeType, DocumentsContract.Document.MimeTypeDir, StringComparison.Ordinal);
        string targetPath = DocumentPathMapper.PickUniquePath(parentDir, displayName, isDir);

        if (isDir)
        {
            Directory.CreateDirectory(targetPath);
        }
        else
        {
            using (File.Create(targetPath)) { }
        }

        if (!DocumentPathMapper.TryBuildDocumentId(rootDir, targetPath, out string newDocId))
            throw new Java.IO.FileNotFoundException("Failed to build document ID for: " + targetPath);

        return newDocId;
    }

    public override void DeleteDocument(string documentId)
    {
        if (DocumentPathMapper.IsRootDocument(documentId))
            throw new Java.Lang.UnsupportedOperationException("Cannot delete root directory.");

        string rootDir = GetRootDir();
        string fullPath = ResolveOrThrow(rootDir, documentId);

        if (Directory.Exists(fullPath))
            Directory.Delete(fullPath, recursive: true);
        else if (File.Exists(fullPath))
            File.Delete(fullPath);
        else
            throw new Java.IO.FileNotFoundException("Document not found: " + documentId);
    }

    public override string RenameDocument(string documentId, string displayName)
    {
        if (DocumentPathMapper.IsRootDocument(documentId))
            throw new Java.Lang.UnsupportedOperationException("Cannot rename root directory.");
        if (!DocumentPathMapper.IsValidSingleName(displayName))
            throw new Java.Lang.IllegalArgumentException("Invalid file name: " + displayName);

        string rootDir = GetRootDir();
        string fullPath = ResolveOrThrow(rootDir, documentId);
        string parentDir = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrEmpty(parentDir))
            throw new Java.IO.FileNotFoundException("Parent directory not found for: " + documentId);

        string newPath = Path.Combine(parentDir, displayName.Trim());
        if (File.Exists(newPath) || Directory.Exists(newPath))
            throw new Java.Lang.IllegalStateException("Target name already exists: " + displayName);

        if (Directory.Exists(fullPath))
            Directory.Move(fullPath, newPath);
        else if (File.Exists(fullPath))
            File.Move(fullPath, newPath);
        else
            throw new Java.IO.FileNotFoundException("Document not found: " + documentId);

        if (!DocumentPathMapper.TryBuildDocumentId(rootDir, newPath, out string newDocId))
            throw new Java.IO.FileNotFoundException("Failed to build document ID for: " + newPath);

        return newDocId;
    }

    public override bool IsChildDocument(string parentDocumentId, string documentId)
    {
        string rootDir = GetRootDir();
        return DocumentPathMapper.IsChildDocument(rootDir, parentDocumentId, documentId);
    }

    public override DocumentsContract.Path FindDocumentPath(string parentDocumentId, string childDocumentId)
    {
        string rootDir = GetRootDir();
        var segments = DocumentPathMapper.BuildDocumentPath(rootDir, parentDocumentId, childDocumentId);
        if (segments is null)
            throw new Java.IO.FileNotFoundException("Path not found: " + childDocumentId);

        string rootId = string.IsNullOrWhiteSpace(parentDocumentId) ? RootId : null;
        return new DocumentsContract.Path(rootId, segments);
    }

    static string ResolveOrThrow(string rootDir, string documentId)
    {
        if (!DocumentPathMapper.TryResolvePath(rootDir, documentId, out string fullPath))
            throw new Java.IO.FileNotFoundException("Invalid document ID: " + documentId);

        if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
            throw new Java.IO.FileNotFoundException("Path does not exist: " + documentId);

        return fullPath;
    }

    static void IncludeEntry(MatrixCursor cursor, string rootDir, string fullPath, string documentId)
    {
        bool isRoot = DocumentPathMapper.IsRootDocument(documentId);
        bool isDir = Directory.Exists(fullPath);

        string displayName = isRoot ? "SMAPI Launcher" : Path.GetFileName(fullPath);
        string mimeType = isDir ? DocumentsContract.Document.MimeTypeDir : ResolveMimeType(fullPath);

        long size = 0;
        long lastModifiedMs = 0;
        try
        {
            if (isDir)
            {
                var info = new DirectoryInfo(fullPath);
                lastModifiedMs = new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeMilliseconds();
            }
            else
            {
                var info = new FileInfo(fullPath);
                size = info.Length;
                lastModifiedMs = new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeMilliseconds();
            }
        }
        catch (Exception)
        {
            // Keep default 0 when stat fails
        }

        DocumentContractFlags flags;
        if (isRoot)
            flags = DocumentContractFlags.DirSupportsCreate;
        else if (isDir)
            flags = DocumentContractFlags.DirSupportsCreate
                | DocumentContractFlags.SupportsDelete
                | DocumentContractFlags.SupportsRename;
        else
            flags = DocumentContractFlags.SupportsWrite
                | DocumentContractFlags.SupportsDelete
                | DocumentContractFlags.SupportsRename;

        var row = cursor.NewRow();
        row.Add(DocumentsContract.Document.ColumnDocumentId, documentId);
        row.Add(DocumentsContract.Document.ColumnMimeType, mimeType);
        row.Add(DocumentsContract.Document.ColumnDisplayName, displayName);
        row.Add(DocumentsContract.Document.ColumnLastModified, lastModifiedMs);
        row.Add(DocumentsContract.Document.ColumnFlags, (int)flags);
        row.Add(DocumentsContract.Document.ColumnSize, size);
    }

    static string ResolveMimeType(string filePath)
    {
        string ext = Path.GetExtension(filePath).TrimStart('.').ToLowerInvariant();
        if (ext.Length == 0)
            return "application/octet-stream";

        return ext switch
        {
            "json" => "application/json",
            "txt" or "log" or "md" or "xml" => "text/plain",
            "png" => "image/png",
            "jpg" or "jpeg" => "image/jpeg",
            "zip" => "application/zip",
            _ => MimeTypeMap.Singleton?.GetMimeTypeFromExtension(ext) ?? "application/octet-stream"
        };
    }
}
