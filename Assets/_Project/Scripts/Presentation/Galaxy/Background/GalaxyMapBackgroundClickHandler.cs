using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.EnhancedTouch;

public class GalaxyMapBackgroundClickHandler : CustomMonoBehaviour,
    IPointerClickHandler, IPointerDownHandler, IPointerUpHandler
{
    [SerializeField, Min(0.1f)] private float panoramaLongPressSeconds = 0.55f;

    private SimpleEventBus _eventBus;
    private PointerEventData _heldPointer;
    private Vector2 _pressPosition;
    private float _pressTime;
    private int? _consumedPointerId;

    public void Initialize()
    {
        _eventBus = Bootstrapper.Instance.ServiceRegistry.Get<SimpleEventBus>();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        if (_heldPointer != null)
        {
            _heldPointer = null; // More than one press is not a long press.
            return;
        }
        _consumedPointerId = null;
        if (!HasPanorama()) return;
        if (HasMultipleTouches()) return;
        _heldPointer = eventData;
        _pressPosition = eventData.position;
        _pressTime = Time.unscaledTime;
    }

    private void Update()
    {
        if (_heldPointer == null) return;
        CheckLongPress(_heldPointer);
    }

    private void CheckLongPress(PointerEventData pointer)
    {
        float threshold = EventSystem.current != null
            ? Mathf.Max(12f, EventSystem.current.pixelDragThreshold) : 12f;
        if (HasMultipleTouches() || pointer.dragging ||
            (pointer.position - _pressPosition).sqrMagnitude > threshold * threshold ||
            pointer.pointerCurrentRaycast.gameObject != gameObject)
        {
            _heldPointer = null;
            return;
        }

        if (Time.unscaledTime - _pressTime < panoramaLongPressSeconds) return;
        int id = pointer.pointerId;
        _heldPointer = null; // Only one toggle per hold.
        if (GalaxySectorNodeView2A.TryTogglePanorama(transform.parent))
            _consumedPointerId = id;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (_heldPointer == null || _heldPointer.pointerId != eventData.pointerId)
            return;
        CheckLongPress(eventData);
        _heldPointer = null;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (_consumedPointerId == eventData.pointerId)
        {
            _consumedPointerId = null;
            return;
        }
        _eventBus?.Publish(new GalaxyMapSelectionClearedEvent());
    }

    private bool HasPanorama()
    {
        if (GalaxySectorVisualFitter2A.GetPanoramaProfile(
                GalaxyMapScreenMetrics2A.SafeArea, GalaxyMapScreenMetrics2A.Width, GalaxyMapScreenMetrics2A.Height) == 0 ||
            transform.parent == null) return false;
        foreach (var node in transform.parent.GetComponentsInChildren<GalaxySectorNodeView2A>(true))
        {
            if (node.PanoramaEnabled && node.isActiveAndEnabled) return true;
        }
        return false;
    }

    private static bool HasMultipleTouches()
    {
        return EnhancedTouchSupport.enabled && UnityEngine.InputSystem.EnhancedTouch.Touch.activeTouches.Count > 1;
    }

    private void OnDisable()
    {
        _heldPointer = null;
        _consumedPointerId = null;
    }
}
