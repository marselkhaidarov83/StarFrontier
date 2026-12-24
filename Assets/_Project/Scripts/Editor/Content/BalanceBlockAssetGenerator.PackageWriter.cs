using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static partial class BalanceBlockAssetGenerator
{
    static void ComparePackageSources(Dictionary<string, string> sources, string head, Report report)
    {
        if (sources.Any(source => !File.Exists(source.Key) || Hash(source.Key) != source.Value) ||
            head != GitCheck("rev-parse", "HEAD").Trim())
            report.Error("Источники или HEAD изменились. Повтори предпросмотр.");
    }
}
