using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Передаёт планету и точку на карте под указателем контроллеру назначения.
/// </summary>
public sealed class PlanetSelectableView2 :
    CustomMonoBehaviour,
    IPointerClickHandler
{
    [SerializeField]
    private PlanetConfig _planet;

    [SerializeField]
    private TargetMarkerView2A
        targetMarkerView;

    public PlanetConfig Planet =>
        _planet;

    private SimpleEventBus
        _simpleEventBus;

    private StartingPathService _startingPath;

    public void Initialize(
        PlanetConfig planet)
    {
        _simpleEventBus =
            Bootstrapper.Instance
                .ServiceRegistry
                .Get<SimpleEventBus>();


        Bootstrapper.Instance.ServiceRegistry.TryGet(out _startingPath);

        _planet =
            planet;

        if (targetMarkerView == null)
        {
            targetMarkerView =
                GetComponent<
                    TargetMarkerView2A>();
        }

        if (targetMarkerView != null &&
            _planet != null)
        {
            targetMarkerView.Initialize(
                _planet.Id,
                true,
                true);
        }
    }

    public void OnPointerClick(PointerEventData eventData) =>
        SelectPlanet(SystemMapClickArea2.GetMapClickPosition(eventData));

    public void SelectForMission() => SelectPlanet(null);

    private void SelectPlanet(Vector3? mapClickPosition)
    {
        if (_startingPath?.AreSystemObjectsLocked == true) return;

        if (_planet == null)
        {
            AppLog.Warning(DebugLogChannel.PlanetUi,
                typeof(PlanetSelectableView2),
                "PlanetConfig is null.");

            return;
        }

        _simpleEventBus?.Publish(new SystemObjectsPanelCloseRequestedEvent2A());

        _simpleEventBus?.Publish(new PlanetSelectedEvent(_planet, mapClickPosition));
    }
}
