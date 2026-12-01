using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class PlanetNodeView2 : CustomMonoBehaviour
{
    [SerializeField] private GameObject orbitImage;
    [SerializeField] private SpriteRenderer planetImage;
    [SerializeField] private GameObject planetImageObject;
    [SerializeField] private TMP_Text label;

    private PlanetConfig _planet;

    // Rotate the planet image and its title together, not the orbit or world position.
    public Transform CombatCameraVisual => planetImage != null ? planetImage.transform : null;

    public void Initialize(
        PlanetConfig planet,
        GameVisualConfig visualConfig = null)
    {
        _planet = planet;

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
}
