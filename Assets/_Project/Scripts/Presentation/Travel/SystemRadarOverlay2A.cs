using UnityEngine;
using UnityEngine.UI;

public sealed class SystemRadarOverlay2A : MaskableGraphic
{
    private const int Segments = 64;
    private const float ShadeOpacity = 0.80f;
    private readonly Vector2[] _boundary = new Vector2[Segments];
    private IGameSessionService _session;
    private IConfigService _configs;
    private SystemCameraController2A _systemCamera;
    private Camera _camera;
    private Vector3 _center;
    private float _range;

    private bool _visible;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private bool _loggedVisible;
#endif

    public static SystemRadarOverlay2A Attach(Canvas systemCanvas, SystemCameraController2A systemCamera,
        IGameSessionService session, IConfigService configs)
    {
        if (systemCanvas == null || systemCamera == null)
        {
            Debug.LogWarning("[SystemRadarShade] System canvas or camera controller is missing.");
            return null;
        }

        // Draw before existing HUD children on the same canvas that the Simulator already displays.
        var overlay = new GameObject("System Radar Shade", typeof(RectTransform), typeof(CanvasRenderer))
            .AddComponent<SystemRadarOverlay2A>();
        overlay.transform.SetParent(systemCanvas.transform, false);
        overlay.transform.SetAsFirstSibling();
        overlay.rectTransform.anchorMin = Vector2.zero;
        overlay.rectTransform.anchorMax = Vector2.one;
        overlay.rectTransform.offsetMin = Vector2.zero;
        overlay.rectTransform.offsetMax = Vector2.zero;
        overlay.raycastTarget = false;
        overlay._systemCamera = systemCamera;
        overlay._session = session;
        overlay._configs = configs;
        return overlay;
    }

    private void LateUpdate()
    {
        var player = _session?.State?.Player;
        _camera = _systemCamera != null && _systemCamera.IsSystemCameraActive
            ? _systemCamera.TargetCamera
            : null;
        bool visible = _camera != null && !string.IsNullOrEmpty(player?.CurrentSystemId) &&
            !player.IsOnPlanet() && string.IsNullOrEmpty(player.CurrentStationId);
        if (!visible && !_visible) return;

        _visible = visible;
        if (visible)
        {
            _center = player.SystemMapShipPosition;
            _range = PlayerRadarRules.Range(player, _configs);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!_loggedVisible && rectTransform.rect.width > 0f)
            {
                _loggedVisible = true;
                Debug.Log($"[SystemRadarShade] Active | System={player.CurrentSystemId} | " +
                    $"Range={_range:0.##} | Canvas={rectTransform.rect.size} | Camera={_camera.name}");
            }
#endif
        }

        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (!_visible || _camera == null) return;

        Rect bounds = rectTransform.rect;
        Color32 shade = new Color(0f, 0f, 0f, ShadeOpacity);
        if (_range <= 0f)
        {
            AddSolidShade(mesh, bounds, shade);
            return;
        }

        Vector2 center = ToCanvasPoint(_center, bounds);
        float shortestRadius = float.PositiveInfinity;
        for (int i = 0; i < Segments; i++)
        {
            float angle = 2f * Mathf.PI * i / Segments;
            var edge = _center + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * _range;
            Vector2 offset = ToCanvasPoint(edge, bounds) - center;
            _boundary[i] = offset;
            shortestRadius = Mathf.Min(shortestRadius, offset.magnitude);
        }

        if (shortestRadius < 0.01f)
        {
            AddSolidShade(mesh, bounds, shade);
            return;
        }

        // Extend the dark ring past all four screen corners, including when the camera is panned.
        float outerRadius = (center - bounds.center).magnitude + bounds.size.magnitude;
        float outerScale = Mathf.Max(1f, outerRadius / shortestRadius);
        for (int i = 0; i < Segments; i++)
        {
            mesh.AddVert(center + _boundary[i], shade, Vector2.zero);
            mesh.AddVert(center + _boundary[i] * outerScale, shade, Vector2.zero);
        }

        for (int i = 0; i < Segments; i++)
        {
            int inner = i * 2;
            int next = (i + 1) % Segments * 2;
            mesh.AddTriangle(inner, next, inner + 1);
            mesh.AddTriangle(inner + 1, next, next + 1);
        }
    }

    private Vector2 ToCanvasPoint(Vector3 worldPosition, Rect bounds)
    {
        Vector3 viewport = _camera.WorldToViewportPoint(worldPosition);
        Rect cameraRect = _camera.rect;
        return new Vector2(
            bounds.xMin + (cameraRect.xMin + viewport.x * cameraRect.width) * bounds.width,
            bounds.yMin + (cameraRect.yMin + viewport.y * cameraRect.height) * bounds.height);
    }

    private static void AddSolidShade(VertexHelper mesh, Rect bounds, Color32 shade)
    {
        mesh.AddVert(new Vector2(bounds.xMin, bounds.yMin), shade, Vector2.zero);
        mesh.AddVert(new Vector2(bounds.xMin, bounds.yMax), shade, Vector2.zero);
        mesh.AddVert(new Vector2(bounds.xMax, bounds.yMax), shade, Vector2.zero);
        mesh.AddVert(new Vector2(bounds.xMax, bounds.yMin), shade, Vector2.zero);
        mesh.AddTriangle(0, 1, 2);
        mesh.AddTriangle(2, 3, 0);
    }
}
