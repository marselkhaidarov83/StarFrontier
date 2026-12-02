using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DefaultExecutionOrder(100)]
public class PlanetNodeView2 : CustomMonoBehaviour
{
    [SerializeField] private GameObject orbitImage;
    [SerializeField] private SpriteRenderer planetImage;
    [SerializeField] private GameObject planetImageObject;
    [SerializeField] private TMP_Text label;

    private PlanetConfig _planet;
    private static SystemCameraController2A _systemCamera;
    private float _baseLabelFontSize;
    private bool _combatLabelScaled;
    private const float CombatLabelReferenceZoom = 650f;

    public void Initialize(
        PlanetConfig planet,
        GameVisualConfig visualConfig = null)
    {
        _planet = planet;

        if (_baseLabelFontSize <= 0f) _baseLabelFontSize = label.fontSize;
        label.text = _planet.DisplayName;
        planetImage.sprite = _planet.Icon;

        SpriteRendererSizeUtility.SetWorldSize(
            planetImage,
            visualConfig != null
                ? visualConfig.GetPlanetWorldSize(_planet)
                : _planet.VisualSize
        );

        planetImageObject.GetComponent<PlanetSelectableView2>().Initialize(_planet);

        PlanetOrbitMotion2 motion = planetImage.GetComponent<PlanetOrbitMotion2>();
        motion.Initialize(planet);

        if (orbitImage != null)
        {
            PlanetOrbitLineView2 planetOrbitLineView = orbitImage.GetComponent<PlanetOrbitLineView2>();
            planetOrbitLineView.Initialize(_planet.PlanetOrbit);
        }
    }

    private void LateUpdate()
    {
        if (label == null || _baseLabelFontSize <= 0f) return;
        if (_systemCamera == null)
            _systemCamera = FindFirstObjectByType<SystemCameraController2A>();
        bool combat = _systemCamera != null && _systemCamera.IsCombatMode &&
            _systemCamera.TargetCamera != null;
        if (combat)
        {
            // Prevent the label from magnifying with the close combat camera.
            float size = _systemCamera.TargetCamera.orthographicSize;
            float font = Mathf.Max(.1f, _baseLabelFontSize * Mathf.Min(1f, size / CombatLabelReferenceZoom));
            if (!Mathf.Approximately(label.fontSize, font)) label.fontSize = font;
            _combatLabelScaled = true;
        }
        else RestoreLabelSize();
    }

    private void OnDisable() => RestoreLabelSize();

    private void RestoreLabelSize()
    {
        if (!_combatLabelScaled) return;
        if (label != null) label.fontSize = _baseLabelFontSize;
        _combatLabelScaled = false;
    }

}
