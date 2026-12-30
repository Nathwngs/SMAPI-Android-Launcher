using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Provider;
using Launcher.Tool;
using ModAnalyzer;
using SharpCompress.Archives;
using SharpCompress.Readers;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Launcher;

internal static class FileTool
{
    public static string ExternalFilesDir = Application.Context.GetExternalFilesDir(null).AbsolutePath;
    public static string InternalFilesDir = Application.Context.FilesDir.AbsolutePath;
    public static string ExternalAppDir = ExternalFilesDir.Substring(0, ExternalFilesDir.Length - 6);
    public static string SafePath(string path)
    {
        path = path.Replace("\\", "/");
        path = path.Replace("//", "/");
        return path;
    }
    public static float ConvertBytesToMB(long bytes)
    {
        return bytes / (1024f * 1024f);
    }

    internal static void MakeSureDirectory(string dir)
    {
        //leftover file from an aborted extract makes CreateDirectory throw "already exists"
        if (File.Exists(dir))
            File.Delete(dir);
        Directory.CreateDirectory(dir);
    }
    internal static void MakeSureFilePath(string filePath)
    {
        var dir = Path.GetDirectoryName(filePath);
        MakeSureDirectory(dir);
    }

    /// <summary>คัดลอกทับไฟล์เดิม โดยไม่ลบไฟล์ที่ไม่ได้อยู่ใน source (เช่น config ของ mod)</summary>
    internal static void CopyDirectory(string sourceDir, string targetDir)
    {
        MakeSureDirectory(targetDir);

        foreach (var file in Directory.GetFiles(sourceDir))
            File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), true);

        foreach (var dir in Directory.GetDirectories(sourceDir))
            CopyDirectory(dir, Path.Combine(targetDir, Path.GetFileName(dir)));
    }

    internal static void Delete(string filePath)
    {
        if (File.Exists(filePath))
            File.Delete(filePath);
    }

    internal static string GetFirstDirNameFromFilePath(string fileName)
    {
        string fileDirPath = Path.GetDirectoryName(fileName);
        string[] dirNames = fileDirPath.Split(Path.DirectorySeparatorChar);
        return dirNames.FirstOrDefault();
    }

    //beware don't use entry.Name, it's not works if it dir entry
    internal static bool IsEntryDirectory(ZipArchiveEntry entry) => entry.FullName.EndsWith("/");
    internal static bool IsEntryFile(ZipArchiveEntry entry) => !IsEntryDirectory(entry);

    /// <summary>แตก archive (zip/rar/7z) ลงโฟลเดอร์ปลายทาง — SharpCompress รองรับทั้งสามแบบ</summary>
    internal static void ExtractArchiveTo(string archivePath, string destinationDir)
    {
        using var archive = ArchiveFactory.OpenArchive(archivePath);
        ExtractArchiveTo(archive, destinationDir);
    }

    internal static void ExtractArchiveTo(IArchive archive, string destinationDir)
    {
        // Solid archive (ค่าเริ่มต้นของ .7z และ .rar หลายไฟล์) ต้องแตกแบบ sequential รอบเดียว
        // ไม่งั้นการเรียก entry.OpenEntryStream() ทีละไฟล์จะแตกข้อมูลใหม่ตั้งแต่ต้นก้อนทุกครั้ง
        if (archive.IsSolid)
        {
            using var reader = archive.ExtractAllEntries();
            while (reader.MoveToNextEntry())
            {
                if (reader.Entry.IsDirectory || string.IsNullOrEmpty(reader.Entry.Key))
                    continue;

                var destPath = SafeJoin(destinationDir, reader.Entry.Key);
                MakeSureFilePath(destPath);
                using var output = File.Create(destPath);
                reader.WriteEntryTo(output);
            }
            return;
        }

        foreach (var entry in archive.Entries)
        {
            if (entry.IsDirectory || string.IsNullOrEmpty(entry.Key))
                continue;

            var destPath = SafeJoin(destinationDir, entry.Key);
            MakeSureFilePath(destPath);
            using var input = entry.OpenEntryStream();
            using var output = File.Create(destPath);
            input.CopyTo(output);
        }
    }

    /// <summary>กัน path traversal จากชื่อ entry ใน archive ที่ผู้ใช้ pick มา (trust boundary)</summary>
    internal static string SafeJoin(string root, string relativePath)
    {
        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        var dest = Path.GetFullPath(Path.Combine(root, relativePath.Replace('\\', '/')));

        if (dest.StartsWith(rootFull, StringComparison.Ordinal) is false)
            throw new InvalidDataException("Unsafe archive entry: " + relativePath);

        return dest;
    }

    internal static void OpenAppFilesExternalFilesDir(string additionPath)
    {
        string initPath = Path.Combine(ExternalFilesDir, additionPath);
        OpenAppFiles(initPath);
    }
    const string BaseDocumentPrimaryPath = "content://com.android.externalstorage.documents/document/primary";
    internal static void OpenAppFiles(string initDirPath)
    {
        try
        {
            //check path not exist, use external files dir 
            if (Directory.Exists(initDirPath) is false)
            {
                //default at ../files path
                initDirPath = ExternalFilesDir;
            }

            // Prefer system DocumentsUI on our own DocumentsProvider so Android 11-16+ opens the
            // folder directly without hitting Android/data restrictions or third-party file managers
            // that fail to parse custom DocumentsProvider URIs.
            if (DocumentPathMapper.TryBuildDocumentId(ExternalFilesDir, initDirPath, out string docId))
            {
                bool isRoot = DocumentPathMapper.IsRootDocument(docId);
                var uri = isRoot
                    ? DocumentsContract.BuildRootUri(SmapiDocumentsProvider.Authority, SmapiDocumentsProvider.RootId)
                    : DocumentsContract.BuildDocumentUri(SmapiDocumentsProvider.Authority, docId);
                string mime = isRoot
                    ? DocumentsContract.Root.MimeTypeItem
                    : DocumentsContract.Document.MimeTypeDir;

                if (TryLaunchDocumentsUi(uri, mime))
                    return;

                // Fallback: open the SMAPI Launcher root in DocumentsUI if direct subfolder view wasn't accepted
                if (!isRoot)
                {
                    var rootUri = DocumentsContract.BuildRootUri(SmapiDocumentsProvider.Authority, SmapiDocumentsProvider.RootId);
                    if (TryLaunchDocumentsUi(rootUri, DocumentsContract.Root.MimeTypeItem))
                        return;
                }
            }

            //safe path!!
            //remove path /storage/emulated/0
            initDirPath = initDirPath.Replace("/storage/emulated/0/", "");
            var uriString = $"{BaseDocumentPrimaryPath}%3A{initDirPath.Replace("/", "%2F")}";
            Intent intent = new Intent(Intent.ActionView);
            intent.SetDataAndType(Android.Net.Uri.Parse(uriString), DocumentsContract.Document.MimeTypeDir);

            //ready
            Intent chooser = Intent.CreateChooser(intent, "Choose an app to open this file");
            chooser.AddFlags(ActivityFlags.NewTask);

            Application.Context.StartActivity(chooser);

        }
        catch (Exception ex)
        {
            ErrorDialogTool.Show(ex);
        }
    }

    static bool TryLaunchDocumentsUi(Android.Net.Uri uri, string mimeType)
    {
        string[] candidates = { "com.google.android.documentsui", "com.android.documentsui" };
        foreach (string pkg in candidates)
        {
            var intent = new Intent(Intent.ActionView);
            intent.SetDataAndType(uri, mimeType);
            intent.SetPackage(pkg);
            intent.AddFlags(
                ActivityFlags.NewTask
                | ActivityFlags.GrantReadUriPermission
                | ActivityFlags.GrantWriteUriPermission);

            try
            {
                Application.Context.StartActivity(intent);
                return true;
            }
            catch (ActivityNotFoundException)
            {
                // Try next DocumentsUI package
            }
        }

        return false;
    }
}
