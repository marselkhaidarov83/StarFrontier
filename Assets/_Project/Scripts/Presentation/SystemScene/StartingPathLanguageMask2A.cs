using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

[DefaultExecutionOrder(10000)]
public sealed class StartingPathLanguageMask2A : MonoBehaviour
{
    private sealed class Label
    {
        public readonly TMP_Text Text;
        public string Original;
        public string Masked;

        public Label(TMP_Text text) => Text = text;
    }

    private readonly List<GameObject> _roots = new();
    private readonly List<TMP_Text> _found = new();
    private readonly Dictionary<TMP_Text, Label> _labels = new();
    private readonly List<TMP_Text> _destroyed = new();
    private readonly StringBuilder _builder = new();
    private StartingPathService _path;
    private float _nextScan;

    public void Initialize(StartingPathService path) => _path = path;

    private void LateUpdate()
    {
        if (_path == null || !StartingPathState.IsLanguageUnadapted(_path.Step))
        {
            if (_labels.Count > 0) RestoreLabels();
            return;
        }

        if (Time.unscaledTime >= _nextScan)
        {
            FindLabels();
            _nextScan = Time.unscaledTime + .12f;
        }

        foreach (var label in _labels.Values)
        {
            if (label.Text == null)
            {
                _destroyed.Add(label.Text);
                continue;
            }
            if (!label.Text.isActiveAndEnabled) continue;

            string value = label.Text.text;
            if (value == label.Masked) continue;
            if (value != label.Original)
            {
                label.Original = value;
                label.Masked = Mask(value, label.Text.richText);
            }
            if (value != label.Masked)
                label.Text.text = label.Masked;
        }

        foreach (var label in _destroyed)
            _labels.Remove(label);
        _destroyed.Clear();
    }

    private void FindLabels()
    {
        gameObject.scene.GetRootGameObjects(_roots);
        foreach (var root in _roots)
        {
            if (!root.activeInHierarchy) continue;
            root.GetComponentsInChildren(false, _found);
            foreach (var text in _found)
                if (!_labels.ContainsKey(text) && IsGameText(text))
                    _labels.Add(text, new Label(text));
        }
    }

    private static bool IsGameText(TMP_Text text)
    {
        if (text.GetComponentInParent<SystemTravelHudController>(true)?.ModeText == text)
            return false;

        for (var parent = text.transform; parent != null; parent = parent.parent)
        {
            if (parent.name is "StartingPathStory" or "StartingPathFlight" or "StartingPathStation" or
                "TutorialHint" or "SystemFlightJournalOverlay")
                return false;
        }
        return true;
    }

    private string Mask(string text, bool richText)
    {
        if (string.IsNullOrEmpty(text)) return text;
        _builder.Clear();
        bool changed = false;
        for (int i = 0; i < text.Length; i++)
        {
            char character = text[i];
            if (richText && character == '<' && i + 1 < text.Length &&
                (char.IsLetter(text[i + 1]) || text[i + 1] is '/' or '#'))
            {
                int end = text.IndexOf('>', i + 2);
                if (end >= 0)
                {
                    _builder.Append(text, i, end - i + 1);
                    i = end;
                    continue;
                }
            }
            bool mask = char.IsLetterOrDigit(character);
            _builder.Append(mask ? '*' : character);
            changed |= mask;
        }
        return changed ? _builder.ToString() : text;
    }

    private void RestoreLabels()
    {
        foreach (var label in _labels.Values)
            if (label.Text != null && label.Text.text == label.Masked)
                label.Text.text = label.Original;
        _labels.Clear();
        _roots.Clear();
        _found.Clear();
        _nextScan = 0f;
    }

    private void OnDisable() => RestoreLabels();
}
