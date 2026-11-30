using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// VIS-14. Local presentation preference; never changes gameplay or camera.
public sealed class UiReadability2A : MonoBehaviour
{
    private const string Key = "starfrontier.ui.textScale.v1";
    public static int Percent
    {
        get
        {
            int value = PlayerPrefs.GetInt(Key, 100);
            return value == 110 || value == 120 ? value : 100;
        }
    }
    private static event Action Changed;
    [SerializeField] private bool captured;
    [SerializeField] private float baseSize, baseMin, baseMax;
    [SerializeField] private bool baseAuto;
    private TMP_Text text;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        Changed = null;
        SceneManager.sceneLoaded -= RegisterScene;
        SceneManager.sceneLoaded += RegisterScene;
    }

    private static void RegisterScene(Scene scene, LoadSceneMode mode)
    {
        foreach (var root in scene.GetRootGameObjects())
            foreach (var label in root.GetComponentsInChildren<TextMeshProUGUI>(true))
                Register(label);
    }

    public static void Register(TMP_Text label)
    {
        if (label == null || !(label is TextMeshProUGUI)) return;
        var canvas = label.GetComponentInParent<Canvas>(true);
        if (canvas == null || canvas.renderMode == RenderMode.WorldSpace) return;
        if (label.GetComponent<UiReadability2A>() == null)
            label.gameObject.AddComponent<UiReadability2A>();
    }

    public static void SetPercent(int percent)
    {
        if (percent != 100 && percent != 110 && percent != 120) return;
        PlayerPrefs.SetInt(Key, percent);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    private void OnEnable()
    {
        Changed += Apply;
        if (captured) Apply();
    }
    private void OnDisable() => Changed -= Apply;

    private void Start()
    {
        text = GetComponent<TMP_Text>();
        if (text == null) return;
        if (!captured)
        {
            baseSize = text.fontSize;
            baseMin = text.fontSizeMin;
            baseMax = text.fontSizeMax;
            baseAuto = text.enableAutoSizing;
            captured = true;
        }
        Apply();
    }

    private void Apply()
    {
        if (!captured) return;
        if (text == null) text = GetComponent<TMP_Text>();
        if (text == null) return;
        float scale = Percent / 100f;
        // Keep authored minimums as a fit fallback for constrained labels.
        // Do not scale the canvas or alter gameplay hit testing.
        text.fontSizeMin = baseAuto ? baseMin : baseSize;
        text.fontSizeMax = (baseAuto ? baseMax : baseSize) * scale;
        text.fontSize = baseSize * scale;
        text.enableAutoSizing = baseAuto || scale > 1f;
        if (scale == 1f)
        {
            text.fontSizeMin = baseMin;
            text.fontSizeMax = baseMax;
        }
        LayoutRebuilder.MarkLayoutForRebuild(text.rectTransform);
    }
}
