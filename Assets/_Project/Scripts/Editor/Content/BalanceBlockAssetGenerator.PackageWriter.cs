using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;

public static partial class BalanceBlockAssetGenerator
{
    static void ManageGeneratedPackage<T>(T draft, string block, string path, string dryKey,
        bool preview, bool validate, string head, Dictionary<string, string> sources,
        Dictionary<string, string> snapshot, Report report) where T : BaseConfig
    {
        var before = new Dictionary<string, string>(StringComparer.Ordinal);
        T existing = null;
        if (File.Exists(Full(path)))
        {
            existing = LoadBalanceAsset<T>(path, draft.Id);
            Capture(path, before);
        }
        else
            EnsureNewAssetPath(path);

        string expected = EditorJsonUtility.ToJson(draft);
        string previous = existing == null ? null : EditorJsonUtility.ToJson(existing);
        if (existing == null)
            report.Created = 1;
        else if (previous != expected)
            report.Updated = 1;
        else
            report.Same++;
        report.Add($"{block.ToUpperInvariant()}: пакет модели {path}");

        string sourceFingerprint = Fingerprint(sources.OrderBy(item => item.Key, StringComparer.Ordinal)
            .Select(item => item.Key + "=" + item.Value));
        string fingerprint = CreateFingerprintFromHashes(head, sourceFingerprint, path, snapshot, before);
        ComparePackageSources(sources, head, report);
        CompareSnapshot(snapshot, report);
        if (report.Errors != 0)
            return;

        if (preview)
        {
            EditorPrefs.SetString(dryKey, fingerprint);
            return;
        }
        if (validate)
        {
            if (previous != expected)
                report.Error("Пакет отличается от Excel или отсутствует. " + path);
            return;
        }
        if (!CanApply(report, EditorPrefs.GetString(dryKey, ""), fingerprint))
            return;
        if (previous == expected)
        {
            report.Add(block.ToUpperInvariant() + ": пакет уже совпадает с Excel.");
            return;
        }
        if (!EditorUtility.DisplayDialog("Сформировать ассеты блока " + block.Substring(5),
            "Записать смоделированные параметры в отдельный пакет? " + path, "Сформировать", "Отмена"))
        {
            report.Add("CANCELLED — " + block);
            return;
        }

        CompareSnapshot(snapshot, report);
        CompareSnapshot(before, report);
        ComparePackageSources(sources, head, report);
        if (existing != null && EditorUtility.IsDirty(existing))
            report.Error("В пакете есть несохранённые изменения. " + path);
        if (report.Errors != 0)
            return;

        EditorPrefs.DeleteKey(dryKey);
        SaveGeneratedPackage(draft, existing, previous, expected, block, path, snapshot, report);
    }

    static void ComparePackageSources(Dictionary<string, string> sources, string head, Report report)
    {
        if (sources.Any(source => !File.Exists(source.Key) || Hash(source.Key) != source.Value) ||
            head != GitCheck("rev-parse", "HEAD").Trim())
            report.Error("Источники или HEAD изменились. Повтори предпросмотр.");
    }

    static void SaveGeneratedPackage<T>(T draft, T existing, string previous,
        string expected, string block, string assetPath, Dictionary<string, string> snapshot, Report report) where T : BaseConfig
    {
        string path = Full(assetPath);
        bool create = existing == null;
        byte[] originalMeta = null;
        string backup = null;
        if (create)
            EnsureNewAssetPath(assetPath);
        else
        {
            originalMeta = File.ReadAllBytes(path + ".meta");
            backup = Full("Library/StarFrontierBalanceReports/backup_" + block + "_" +
                DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));
            Directory.CreateDirectory(backup);
            File.Copy(path, Path.Combine(backup, Path.GetFileName(path)));
            File.Copy(path + ".meta", Path.Combine(backup, Path.GetFileName(path) + ".meta"));
            report.Add("Recovery backup: " + backup);
        }

        try
        {
            if (create)
                AssetDatabase.CreateAsset(draft, assetPath);
            else
            {
                EditorUtility.CopySerialized(draft, existing);
                EditorUtility.SetDirty(existing);
            }

            var written = create ? draft : existing;
            AssetDatabase.SaveAssetIfDirty(written);
            if (EditorUtility.IsDirty(written) || (originalMeta != null &&
                !File.ReadAllBytes(path + ".meta").SequenceEqual(originalMeta)))
                throw new IOException("Пакет не сохранился или его GUID изменился.");

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var saved = LoadBalanceAsset<T>(assetPath, draft.Id);
            if (EditorJsonUtility.ToJson(saved) != expected)
                throw new InvalidDataException("После записи пакет не совпал с Excel.");
            ValidateRefs(saved, assetPath, report);
            CompareSnapshot(snapshot, report);
            if (report.Errors != 0)
                throw new InvalidDataException("Проверка ссылок или исходных ассетов обнаружила ошибку.");

            report.Add($"APPLIED: {report.Updated} updated, {report.Created} created; post-save verification passed.");
        }
        catch
        {
            if (create)
            {
                if ((File.Exists(path) || File.Exists(path + ".meta")) &&
                    !AssetDatabase.DeleteAsset(assetPath))
                    report.Error("Не удалось удалить несохранённый пакет при откате.");
            }
            else
            {
                File.Copy(Path.Combine(backup, Path.GetFileName(path)), path, true);
                File.Copy(Path.Combine(backup, Path.GetFileName(path) + ".meta"), path + ".meta", true);
                EditorJsonUtility.FromJsonOverwrite(previous, existing);
                EditorUtility.ClearDirty(existing);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            }
            throw;
        }
    }
}
