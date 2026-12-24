using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Generator = BalanceBlockAssetGenerator;

internal sealed class BalanceBlockAssetWindow : EditorWindow
{
    const int LinesPerPage = 60;
    static readonly string[] BlockTabs = { "00", "01", "02", "03", "04", "05", "06", "07" };
    static readonly Generator.Operation[][] BlockCommands =
    {
        new[] { Generator.Operation.Block00_Validate },
        new[] { Generator.Operation.Block01_DryRun, Generator.Operation.Block01_Apply, Generator.Operation.Block01_Validate },
        new[] { Generator.Operation.Block02_DryRun, Generator.Operation.Block02_Apply, Generator.Operation.Block02_Validate },
        new[] { Generator.Operation.Block03_DryRun, Generator.Operation.Block03_Apply, Generator.Operation.Block03_Validate },
        new[] { Generator.Operation.Block04_DryRun, Generator.Operation.Block04_Apply, Generator.Operation.Block04_Validate },
        new[] { Generator.Operation.Block05_DryRun, Generator.Operation.Block05_Apply, Generator.Operation.Block05_Validate },
        new[] { Generator.Operation.Block06_DryRun, Generator.Operation.Block06_Apply, Generator.Operation.Block06_Validate },
        new[] { Generator.Operation.Block07_DryRun, Generator.Operation.Block07_Apply, Generator.Operation.Block07_Validate }
    };

    [SerializeField] int selectedBlock;
    Generator.Report report;
    string operationName;
    string reportPath;
    string saveError;
    string[] details = Array.Empty<string>();
    bool running;
    bool showAll;
    int page;
    Vector2 scroll;

    [MenuItem("STAR FRONTIER/Balance/Generator", false, 90)]
    static void Open()
    {
        GetWindow<BalanceBlockAssetWindow>("Генератор баланса").Focus();
    }

    void OnEnable() => minSize = new Vector2(460, 450);

    void OnGUI()
    {
        bool playMode = EditorApplication.isPlayingOrWillChangePlaymode;
        using (new EditorGUI.DisabledScope(running))
        {
            int block = GUILayout.Toolbar(selectedBlock, BlockTabs);
            if (block != selectedBlock)
            {
                selectedBlock = block;
                report = null;
            }
        }

        using (new EditorGUI.DisabledScope(running || playMode))
        {
            EditorGUILayout.LabelField("Блок " + BlockTabs[selectedBlock], EditorStyles.boldLabel);
            var commands = BlockCommands[selectedBlock];
            if (commands.Length == 3)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    DrawButton(commands[0]);
                    DrawButton(commands[1]);
                }
            }
            DrawButton(commands[commands.Length - 1]);
            DrawButton(Generator.Operation.AllBlocks_Validate);
        }

        if (playMode)
            EditorGUILayout.HelpBox("Остановите Play Mode, чтобы запустить генератор.", MessageType.Info);

        EditorGUILayout.Space();
        if (running)
        {
            EditorGUILayout.HelpBox("Выполняется: " + operationName, MessageType.Info);
            return;
        }

        if (report != null)
            DrawReport();
    }

    void DrawButton(Generator.Operation operation)
    {
        if (GUILayout.Button(GetLabel(operation), GUILayout.Height(26)))
            QueueRun(operation);
    }

    void QueueRun(Generator.Operation operation)
    {
        if (running)
            return;

        running = true;
        operationName = GetLabel(operation);
        EditorApplication.delayCall += () =>
        {
            if (this != null)
                Run(operation);
        };
        Repaint();
    }

    void Run(Generator.Operation operation)
    {
        report = new Generator.Report();
        reportPath = null;
        saveError = null;
        try
        {
            Generator.Run(operation, report);
        }
        catch (Exception exception)
        {
            report.Error(exception.ToString());
        }
        finally
        {
            running = false;
        }

        try
        {
            reportPath = report.Save(operation.ToString());
        }
        catch (Exception exception)
        {
            saveError = "Не удалось сохранить файл отчёта. " + exception.Message;
        }

        showAll = false;
        RefreshDetails();
        Repaint();
    }

    void DrawReport()
    {
        bool applied = report.Lines.Any(line => line.StartsWith("APPLIED:", StringComparison.Ordinal));
        bool cancelled = report.Lines.Any(line => line.StartsWith("CANCELLED", StringComparison.Ordinal));
        bool failed = report.Errors > 0 || cancelled || saveError != null;
        var statusIcon = EditorGUIUtility.IconContent(failed ? "TestFailed" : "TestPassed").image;
        var status = new GUIContent(failed ? "Ошибка" : "Успешно", statusIcon);
        EditorGUILayout.LabelField(status, EditorStyles.boldLabel, GUILayout.Height(24));

        EditorGUILayout.LabelField(operationName, EditorStyles.boldLabel);
        if (cancelled)
            EditorGUILayout.LabelField("Операция отменена. Изменения не записаны.", EditorStyles.wordWrappedLabel);
        if (applied)
        {
            EditorGUILayout.LabelField($"Обновлено ассетов: {report.Updated + report.BindingUpdates}. " +
                $"Создано: {report.Created}. Из обновлённых — файлов игровых привязок: {report.BindingUpdates}. " +
                "Проверка после записи пройдена.",
                EditorStyles.wordWrappedLabel);
        }
        else
        {
            EditorGUILayout.LabelField($"Без изменений: {report.Same}. Отличий в конфигах: {report.Updated}. " +
                $"Файлов игровых привязок с отличиями: {report.BindingUpdates}." +
                (report.Created > 0 ? $" К созданию: {report.Created}." : ""), EditorStyles.wordWrappedLabel);
        }
        EditorGUILayout.LabelField($"Ошибок проверки: {report.Errors}. Отсутствуют: {report.Missing}. " +
            (report.Held > 0 ? $"Действующих ассетов оставлено по HOLD: {report.Held}." : $"Строк миграции: {report.Migration}."),
            EditorStyles.wordWrappedLabel);
        if (saveError != null)
            EditorGUILayout.LabelField(saveError, EditorStyles.wordWrappedLabel);

        using (new EditorGUILayout.HorizontalScope())
        {
            bool newShowAll = GUILayout.Toggle(showAll, "Все строки", GUILayout.ExpandWidth(false));
            if (newShowAll != showAll)
            {
                showAll = newShowAll;
                RefreshDetails();
            }

            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(reportPath)))
            {
                if (GUILayout.Button("Показать файл отчёта", GUILayout.ExpandWidth(false)))
                    EditorUtility.RevealInFinder(reportPath);
            }
        }

        if (details.Length == 0)
            return;

        int pageCount = (details.Length + LinesPerPage - 1) / LinesPerPage;
        if (pageCount > 1)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(page == 0))
                    if (GUILayout.Button("Назад")) SetPage(page - 1);
                GUILayout.Label($"{page + 1} / {pageCount}", GUILayout.ExpandWidth(false));
                using (new EditorGUI.DisabledScope(page + 1 >= pageCount))
                    if (GUILayout.Button("Далее")) SetPage(page + 1);
            }
        }

        scroll = EditorGUILayout.BeginScrollView(scroll);
        var style = EditorStyles.wordWrappedLabel;
        foreach (string line in details.Skip(page * LinesPerPage).Take(LinesPerPage))
        {
            var content = new GUIContent(line);
            var rect = GUILayoutUtility.GetRect(content, style, GUILayout.ExpandWidth(true));
            EditorGUI.SelectableLabel(rect, line, style);
        }
        EditorGUILayout.EndScrollView();
    }

    void SetPage(int value)
    {
        page = value;
        scroll = Vector2.zero;
    }

    void RefreshDetails()
    {
        details = report.Lines.Where(line => showAll || IsSummaryLine(line))
            .OrderByDescending(line => line.StartsWith("ERROR ", StringComparison.Ordinal))
            .ToArray();
        SetPage(0);
    }

    static bool IsSummaryLine(string line) =>
        line.StartsWith("ERROR ", StringComparison.Ordinal) ||
        line.StartsWith("СВОДКА ", StringComparison.Ordinal) ||
        line.StartsWith("ПАРАМЕТРЫ ", StringComparison.Ordinal) ||
        line.StartsWith("SOURCE ", StringComparison.Ordinal) ||
        line.StartsWith("SKIP SOURCE ", StringComparison.Ordinal) ||
        line.StartsWith("Block00 ", StringComparison.Ordinal) ||
        line.StartsWith("Migration candidates=", StringComparison.Ordinal) ||
        line.StartsWith("GAME BINDINGS:", StringComparison.Ordinal) ||
        line.StartsWith("BLOCK02:", StringComparison.Ordinal) ||
        line.StartsWith("BLOCK03:", StringComparison.Ordinal) ||
        line.StartsWith("BLOCK04:", StringComparison.Ordinal) ||
        line.StartsWith("BLOCK05:", StringComparison.Ordinal) ||
        line.StartsWith("BLOCK06:", StringComparison.Ordinal) ||
        line.StartsWith("BLOCK07:", StringComparison.Ordinal) ||
        line.StartsWith("PACKAGE ", StringComparison.Ordinal) ||
        line.StartsWith("SYSTEM BINDINGS:", StringComparison.Ordinal) ||
        line.StartsWith("HOLD", StringComparison.Ordinal) ||
        line.StartsWith("Recovery backup:", StringComparison.Ordinal) ||
        line.StartsWith("CANCELLED", StringComparison.Ordinal);

    static string GetLabel(Generator.Operation operation) => operation switch
    {
        Generator.Operation.AllBlocks_Validate => "Сверить все блоки 00–07",
        Generator.Operation.Block00_Validate => "Проверить защищённые ассеты",
        Generator.Operation.Block01_DryRun => "Предпросмотр изменений",
        Generator.Operation.Block01_Apply => "Применить изменения",
        Generator.Operation.Block01_Validate => "Сверить ассеты с Excel",
        Generator.Operation.Block02_DryRun => "Предпросмотр блока 02",
        Generator.Operation.Block02_Apply => "Применить блок 02",
        Generator.Operation.Block02_Validate => "Сверить блок 02 с Excel",
        Generator.Operation.Block03_DryRun => "Предпросмотр блока 03",
        Generator.Operation.Block03_Apply => "Сформировать ассеты блока 03",
        Generator.Operation.Block03_Validate => "Сверить блок 03 с Excel",
        Generator.Operation.Block04_DryRun or Generator.Operation.Block05_DryRun or
            Generator.Operation.Block06_DryRun or Generator.Operation.Block07_DryRun => "Предпросмотр",
        Generator.Operation.Block04_Apply or Generator.Operation.Block05_Apply or
            Generator.Operation.Block06_Apply or Generator.Operation.Block07_Apply => "Сформировать ассеты",
        Generator.Operation.Block04_Validate or Generator.Operation.Block05_Validate or
            Generator.Operation.Block06_Validate or Generator.Operation.Block07_Validate => "Сверить с Excel",
        _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };
}
