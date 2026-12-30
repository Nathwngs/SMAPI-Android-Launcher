using Android.App;
using Android.Content;
using Android.Provider;
using Newtonsoft.Json.Linq;
using Launcher.Tool;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Launcher.UI;

internal static class ModInstaller
{
    public static string ModsDirPath = Path.Combine(FileTool.ExternalFilesDir, "Mods");
    public static Version GetMinGameVersion(JObject manifest)
    {
        try
        {
            return new Version(manifest["MinimumGameVersion"].ToString());
        }
        catch
        {
            return null;
        }
    }
    public static Version GetMinSMAPIVersion(JObject manifest)
    {
        try
        {
            return new Version(manifest["MinimumApiVersion"].ToString());
        }
        catch
        {
            return null;
        }
    }
    public static bool AssertModISupport(JObject manifest)
    {
        if (SMAPIInstaller.IsInstalled is false)
        {
            ToastNotifyTool.Notify("Can't check mod, please install SMAPI first!!");
            return false;
        }

        //must be 1.6++
        var minGameVersion = GetMinGameVersion(manifest);
        if (minGameVersion != null && minGameVersion < new Version(1, 6, 0))
        {
            ToastNotifyTool.Notify("Not support for game version 1.6");
            return false;
        }

        //check smapi must be 4.0.00++
        var minSMAPIVersion = GetMinSMAPIVersion(manifest);
        if (minSMAPIVersion != null & minSMAPIVersion < new Version(4, 0, 0))
        {
            ToastNotifyTool.Notify("Not support for game version 1.6");
            return false;
        }

        bool isContentPack = manifest.ContainsKey("ContentPackFor");
        return true;
    }

    public static async void OnClickImportFolder(Action onInstalledCallback = null)
    {
        InstallDebug.Log("import-folder: tap");
        try
        {
            var treeUri = await FilePickerTool.PickFolder();
            if (treeUri is null)
            {
                InstallDebug.Log("import-folder: cancelled");
                return;
            }

            TaskTool.Run(LauncherActivity.Instance, () =>
            {
                ImportModFolder(treeUri, onInstalledCallback);
                return Task.CompletedTask;
            });
        }
        catch (Exception ex)
        {
            InstallDebug.Log("import-folder: failed: " + ex);
            ErrorDialogTool.Show(ex);
        }
    }

    /// <summary>คัดลอกโฟลเดอร์ม็อดที่เลือกผ่าน SAF ลง staging แล้วสแกน manifest.json ติดตั้งทีละตัว (รองรับทั้งม็อดเดี่ยวและโฟลเดอร์รวมหลายม็อด)</summary>
    static void ImportModFolder(Android.Net.Uri treeUri, Action onInstalledCallback)
    {
        const int maxDepth = 20;
        TaskTool.SetTitle("Importing Mod Folder");
        TaskTool.SetProgress(0);

        var results = new List<ModInstallResult>();
        var failures = new List<string>();
        var staging = Path.Combine(Application.Context.CacheDir.AbsolutePath, "mod_folder_import");

        try
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, true);
            Directory.CreateDirectory(staging);

            var resolver = Application.Context.ContentResolver;
            string rootDocId = DocumentsContract.GetTreeDocumentId(treeUri);
            string rootName = QueryDocumentName(resolver, treeUri, rootDocId);
            if (!ModAnalyzer.DocumentPathMapper.IsValidSingleName(rootName))
                rootName = "ImportedMod";

            string rootDest = FileTool.SafeJoin(staging, rootName);
            Directory.CreateDirectory(rootDest);

            TaskTool.NewLine("Copying files from " + rootName + "...");
            int copiedFiles = 0;
            CopyTreeRecursive(resolver, treeUri, rootDocId, rootDest, 0, maxDepth, ref copiedFiles);
            InstallDebug.Log($"import-folder: copied {copiedFiles} file(s) from {rootName}");

            TaskTool.SetProgress(70);
            TaskTool.NewLine("Scanning manifests...");

            var manifestFiles = new List<string>();
            ModTool.FindManifestFile(staging, manifestFiles);
            if (manifestFiles.Count == 0)
                throw new Exception("No manifest.json found inside \"" + rootName + "\".");

            var result = new ModInstallResult { ZipFileName = rootName };
            for (int i = 0; i < manifestFiles.Count; i++)
            {
                TaskTool.SetProgress(70 + (i * 30 / manifestFiles.Count));
                result.Mods.Add(InstallStagedMod(manifestFiles[i], staging, rootName));
            }
            results.Add(result);
            TaskTool.SetProgress(100);
            TaskTool.NewLine($"Done: {result.Mods.Count} mod(s) imported");
        }
        catch (Exception ex)
        {
            failures.Add(ex.Message);
            InstallDebug.Log($"import-folder: failed: {ex.GetType().Name}: {ex.Message}");
            TaskTool.NewLine("Failed: " + ex.Message);
        }
        finally
        {
            try
            {
                if (Directory.Exists(staging))
                    Directory.Delete(staging, true);
            }
            catch (Exception) { }
        }

        TaskTool.CloseBusyDialog();
        TaskTool.RunMainThread(() =>
        {
            new ModInstallResultDialog(LauncherActivity.Instance, results, failures).Show();
            onInstalledCallback?.Invoke();
        });
    }

    static string QueryDocumentName(ContentResolver resolver, Android.Net.Uri treeUri, string docId)
    {
        try
        {
            var docUri = DocumentsContract.BuildDocumentUriUsingTree(treeUri, docId);
            string[] projection = { DocumentsContract.Document.ColumnDisplayName };
            using var cursor = resolver.Query(docUri, projection, null, null, null);
            if (cursor is not null && cursor.MoveToFirst())
            {
                string name = cursor.GetString(0);
                if (!string.IsNullOrWhiteSpace(name))
                    return name.Trim();
            }
        }
        catch (Exception)
        {
            // Fall back to parsing docId
        }

        int slash = docId.LastIndexOf('/');
        int colon = docId.LastIndexOf(':');
        int cut = Math.Max(slash, colon);
        return cut >= 0 && cut + 1 < docId.Length ? docId.Substring(cut + 1) : docId;
    }

    static void CopyTreeRecursive(
        ContentResolver resolver,
        Android.Net.Uri treeUri,
        string parentDocId,
        string destDir,
        int depth,
        int maxDepth,
        ref int copiedFiles)
    {
        if (depth > maxDepth)
            return;

        var childrenUri = DocumentsContract.BuildChildDocumentsUriUsingTree(treeUri, parentDocId);
        string[] projection =
        {
            DocumentsContract.Document.ColumnDocumentId,
            DocumentsContract.Document.ColumnDisplayName,
            DocumentsContract.Document.ColumnMimeType,
        };

        using var cursor = resolver.Query(childrenUri, projection, null, null, null);
        if (cursor is null)
            return;

        while (cursor.MoveToNext())
        {
            string childDocId = cursor.GetString(0);
            string name = cursor.GetString(1);
            string mime = cursor.GetString(2);

            if (string.IsNullOrWhiteSpace(childDocId) || string.IsNullOrWhiteSpace(name))
                continue;

            // Skip macOS archive metadata and git internals
            if (string.Equals(name, "__MACOSX", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, ".git", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, ".DS_Store", StringComparison.OrdinalIgnoreCase))
                continue;

            string destPath = FileTool.SafeJoin(destDir, name);
            if (string.Equals(mime, DocumentsContract.Document.MimeTypeDir, StringComparison.Ordinal))
            {
                Directory.CreateDirectory(destPath);
                CopyTreeRecursive(resolver, treeUri, childDocId, destPath, depth + 1, maxDepth, ref copiedFiles);
            }
            else
            {
                var fileUri = DocumentsContract.BuildDocumentUriUsingTree(treeUri, childDocId);
                using var input = resolver.OpenInputStream(fileUri);
                if (input is null)
                    continue;
                using var output = File.Create(destPath);
                input.CopyTo(output);
                copiedFiles++;
                if (copiedFiles % 25 == 0)
                    TaskTool.NewLine($"Copied {copiedFiles} files...");
            }
        }
    }

    public static async void OnClickInstallMod(Action OnInstalledCallback = null)
    {
        InstallDebug.Log("install: tap");
        try
        {
            var files = await FilePickerTool.PickZipFiles();
            InstallDebug.Log($"install: picker returned {(files is null ? "null" : files.Count + " file(s)")}");

            if (files is null)
            {
                // null = permission/provider/copy error (ยกเลิกจะได้ list ว่าง)
                InstallDebug.ShowDialog("Install Debug — no file received");
                return;
            }

            if (files.Count == 0)
                return;

            TaskTool.Run(LauncherActivity.Instance, () =>
            {
                InstallModZips(files, OnInstalledCallback);
                return Task.CompletedTask;
            });
        }
        catch (Exception ex)
        {
            InstallDebug.Log("install: failed: " + ex);
            ErrorDialogTool.Show(ex);
        }
    }

    /// <summary>ติดตั้งหลายไฟล์แบบต่อเนื่อง: progress popup + สรุปผลท้ายงาน (ไฟล์เสียไม่หยุดทั้งชุด)</summary>
    static void InstallModZips(List<string> files, Action onInstalledCallback)
    {
        InstallDebug.Log($"install: starting {files.Count} file(s)");
        TaskTool.SetTitle("Installing Mods");
        var results = new List<ModInstallResult>();
        var failures = new List<string>();

        for (int i = 0; i < files.Count; i++)
        {
            var file = files[i];
            var fileName = Path.GetFileName(file);
            InstallDebug.Log($"install: [{i + 1}/{files.Count}] {fileName}");
            TaskTool.NewLine($"[{i + 1}/{files.Count}] {fileName}");
            TaskTool.SetProgress(i * 100 / files.Count);

            try
            {
                results.Add(InstallModFile(file));
                InstallDebug.Log($"install: installed {fileName}");
            }
            catch (Exception ex)
            {
                failures.Add($"{fileName}: {ex.Message}");
                InstallDebug.Log($"install: failed {fileName}: {ex.GetType().Name}: {ex.Message}");
                TaskTool.NewLine("Failed: " + ex.Message);
            }
            finally
            {
                // ไฟล์เป็นสำเนาใน cache ที่ picker สร้างไว้ ใช้เสร็จแล้วลบได้
                try { File.Delete(file); } catch (Exception) { }
            }
        }

        TaskTool.SetProgress(100);
        TaskTool.NewLine(string.Format("Done: {0} installed, {1} failed",
                results.Count, failures.Count));
        InstallDebug.Log($"install: done, {results.Count} installed, {failures.Count} failed");
        foreach (var failure in failures)
            InstallDebug.Log("install: " + failure);

        // ปิด progress ก่อนแล้วค่อยสรุปผล ไม่ให้ dialog ซ้อนกัน
        TaskTool.CloseBusyDialog();
        TaskTool.RunMainThread(() =>
        {
            new ModInstallResultDialog(LauncherActivity.Instance, results, failures).Show();
            onInstalledCallback?.Invoke();
        });
    }

    /// <summary>แตก archive ลง cache ก่อน เพื่อรู้ชื่อโฟลเดอร์จริงและ UniqueID แล้วค่อยวางลง Mods</summary>
    static ModInstallResult InstallModFile(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext is not (".rar" or ".zip" or ".7z"))
            throw new Exception("Unsupported file type: " + Path.GetExtension(filePath));

        var staging = Path.Combine(Application.Context.CacheDir.AbsolutePath, "mod_install");
        if (Directory.Exists(staging))
            Directory.Delete(staging, true);
        Directory.CreateDirectory(staging);

        try
        {
            // SharpCompress อ่านได้ทั้ง zip และ rar (BCL อ่าน rar ไม่ได้)
            FileTool.ExtractArchiveTo(filePath, staging);

            var manifestFiles = new List<string>();
            ModTool.FindManifestFile(staging, manifestFiles);
            if (manifestFiles.Count == 0)
                throw new Exception("Not found manifest.json");

            // mod pack: หลาย manifest ใน archive เดียวกันนับเป็นหลายม็อด
            var archiveName = Path.GetFileNameWithoutExtension(filePath);
            var result = new ModInstallResult { ZipFileName = Path.GetFileName(filePath) };
            foreach (var manifestFile in manifestFiles)
                result.Mods.Add(InstallStagedMod(manifestFile, staging, archiveName));

            return result;
        }
        finally
        {
            Directory.Delete(staging, true);
        }
    }

    /// <summary>วางม็อดจาก staging ลง Mods: ถ้ามี UniqueID เดิมอยู่แล้ว (รวมตัวที่ disable ซึ่งมี "." นำหน้า) เขียนทับโฟลเดอร์เดิม</summary>
    static (string Name, string Version) InstallStagedMod(string manifestFile, string staging, string archiveName)
    {
        var modDir = Path.GetDirectoryName(manifestFile);
        // manifest อยู่รากของ archive: ไม่มีชื่อโฟลเดอร์ ใช้ชื่อ archive แทน
        var folderName = modDir == staging ? archiveName : Path.GetFileName(modDir);

        var manifest = JObject.Parse(File.ReadAllText(manifestFile));
        var target = FindInstalledModFolder(manifest["UniqueID"]?.ToString())
            ?? Path.Combine(ModsDirPath, folderName);
        FileTool.CopyDirectory(modDir, target);

        return (
            manifest["Name"]?.ToString() ?? "(unknown)",
            manifest["Version"]?.ToString() ?? "?");
    }

    /// <summary>หา folder ม็อดที่มี UniqueID ตรงกัน (ค้นทั้ง Mods และ folder ที่ disable แล้ว)</summary>
    static string FindInstalledModFolder(string uniqueId)
    {
        if (string.IsNullOrEmpty(uniqueId))
            return null;

        var manifestFiles = new List<string>();
        ModTool.FindManifestFile(ModsDirPath, manifestFiles);
        var manifestFile = manifestFiles.FirstOrDefault(file =>
            string.Equals(ReadUniqueId(file), uniqueId, StringComparison.OrdinalIgnoreCase));

        return manifestFile is null ? null : Path.GetDirectoryName(manifestFile);
    }

    static string ReadUniqueId(string manifestFile)
    {
        try
        {
            return JObject.Parse(File.ReadAllText(manifestFile))["UniqueID"]?.ToString();
        }
        catch (Exception)
        {
            return null;
        }
    }
    internal static bool TryDeleteMod(string folderPath, bool cleaupParentFolder = false)
    {
        try
        {
            // check if is root Mods
            if (ModsDirPath == folderPath)
                return false;

            if (Directory.Exists(folderPath) is false)
                return false;

            Directory.Delete(folderPath, true);

            //clean up folder parent if need
            if (cleaupParentFolder)
            {
                var parentDir = Directory.GetParent(folderPath).FullName;
                if (parentDir != ModsDirPath)
                {
                    var dirs = Directory.GetDirectories(parentDir);
                    if (dirs.Length == 0)
                        Directory.Delete(parentDir, true);
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            ErrorDialogTool.Show(ex);
            return true;
        }
    }
}
