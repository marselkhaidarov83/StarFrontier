using System;
using UnityEngine;

[DefaultExecutionOrder(100)]
public sealed class SystemFrameParallax2 : MonoBehaviour
{
    [Serializable]
    public sealed class ParallaxLayer
    {
        [Header("Layer")]
        public string debugName;
        public Transform layer;

        [Header("Manual Position Offset")]
        [Tooltip("Ручное смещение слоя по горизонтали в мировых единицах Unity.")]
        public float offsetX;

        [Tooltip("Ручное смещение слоя по вертикали в мировых единицах Unity.")]
        public float offsetY;

        [Header("Parallax")]
        [Tooltip("Сила параллакса отдельно по X и Y.")]
        public Vector2 factor = new Vector2(0.05f, 0.05f);

        [Tooltip("Общий множитель силы параллакса слоя.")]
        public float strength = 1f;

        [HideInInspector]
        public Vector3 baseLocalPosition;
        [NonSerialized] public Vector3 baseLocalScale;
        [NonSerialized] public SpriteRenderer spriteRenderer;
        [NonSerialized] public Color baseColor;
        [NonSerialized] public bool isNebula;
    }

    [Header("Target")]
    [SerializeField] private Transform target;

    [Header("Camera")]
    [SerializeField] private Camera targetCamera;

    [Header("Layers")]
    [SerializeField] private ParallaxLayer[] layers;

    [Header("Zoom Compensation")]
    [SerializeField] private float referenceCameraSize = 1200f;
    [SerializeField] private bool compensateZoom = true;

    [Header("Optional Clamp")]
    [SerializeField] private bool useMaxOffset;
    [SerializeField] private float maxOffsetByCameraSize = 0.12f;

    [Header("Debug")]
    [SerializeField] private bool debugLogs;

    private Vector3 _targetStartPosition;
    private bool _initialized;
    private SystemCameraController2A _combatCamera;
    private const float CombatBackgroundReferenceZoom = 650f;
    private const float CombatNebulaBrightness = .75f;
    private float _nebulaBrightness = 1f;

    private void Start()
    {
        Initialize();
    }

    private void LateUpdate()
    {
        double startedAt =
            Time.realtimeSinceStartupAsDouble;

        try
        {
            Initialize();
            ApplyParallax();
        }
        finally
        {
            LogSlowVisualUpdateIfNeeded(
                "SystemFrameParallax2.LateUpdate",
                startedAt,
                "Layers=" + (layers != null ? layers.Length : 0));
        }
    }

    private void LogSlowVisualUpdateIfNeeded(
        string marker,
        double startedAt,
        string details)
    {
        double elapsedMs =
            (Time.realtimeSinceStartupAsDouble - startedAt) * 1000.0;

        if (elapsedMs < 1.0)
            return;

        if (Bootstrapper.Instance == null ||
            !Bootstrapper.Instance.IsPerformanceLogEnabled(DebugLogPerformanceArea.GameTimeLoadAnalytics))
        {
            return;
        }

        Bootstrapper.Instance.LogPerformance(
            DebugLogPerformanceArea.GameTimeLoadAnalytics,
            "[VISUAL_UPDATE_SPIKE]" +
            " Marker=" + marker +
            " | UnityFrame=" + Time.frameCount +
            " | Ms=" + elapsedMs.ToString("F2") +
            " | " + details);
    }

    private void Initialize()
    {
        if (_initialized)
            return;

        if (targetCamera == null)
            targetCamera = Camera.main;

        if (target != null)
            _targetStartPosition = target.position;

        CacheBasePositions();

        _initialized = true;
    }

    private void CacheBasePositions()
    {
        if (layers == null)
            return;

        foreach (ParallaxLayer layer in layers)
        {
            if (layer == null || layer.layer == null)
                continue;

            layer.baseLocalPosition = layer.layer.localPosition;
            layer.baseLocalScale = layer.layer.localScale;
            layer.spriteRenderer = layer.layer.GetComponent<SpriteRenderer>();
            if (layer.spriteRenderer != null) layer.baseColor = layer.spriteRenderer.color;
            layer.isNebula = string.Equals(layer.debugName, "Nebula", StringComparison.OrdinalIgnoreCase);
        }
    }

    private void ApplyParallax()
    {
        if (target == null)
            return;

        if (layers == null)
            return;

        float cameraSize = GetCameraSize();
        float zoomMultiplier = GetZoomMultiplier(cameraSize);
        if (_combatCamera == null) _combatCamera = FindFirstObjectByType<SystemCameraController2A>();
        bool combat = _combatCamera != null && _combatCamera.IsCombatMode && targetCamera != null;
        float combatScale = combat ? Mathf.Min(1f, cameraSize / CombatBackgroundReferenceZoom) : 1f;
        _nebulaBrightness = Mathf.MoveTowards(_nebulaBrightness, combat ? CombatNebulaBrightness : 1f,
            Time.unscaledDeltaTime * 2f);

        float maxOffset = Mathf.Max(
            1f,
            cameraSize * maxOffsetByCameraSize
        );

        Vector3 targetDelta =
            target.position - _targetStartPosition;

        foreach (ParallaxLayer layer in layers)
        {
            if (layer == null || layer.layer == null)
                continue;

            Vector3 parallaxOffset = new Vector3(
                -targetDelta.x *
                layer.factor.x *
                layer.strength *
                zoomMultiplier,

                -targetDelta.y *
                layer.factor.y *
                layer.strength *
                zoomMultiplier,

                0f
            );

            if (useMaxOffset)
            {
                parallaxOffset.x = Mathf.Clamp(
                    parallaxOffset.x,
                    -maxOffset,
                    maxOffset
                );

                parallaxOffset.y = Mathf.Clamp(
                    parallaxOffset.y,
                    -maxOffset,
                    maxOffset
                );
            }

            Vector3 manualOffset = new Vector3(
                layer.offsetX,
                layer.offsetY,
                0f
            );

            Vector3 position = layer.baseLocalPosition + manualOffset + parallaxOffset;
            Vector3 scale = layer.baseLocalScale;
            if (combatScale < 1f && layer.layer.parent != null)
            {
                // Zoom the background about the camera, not the map origin.
                // Keep the apparent texture density of the normal 650-unit
                // view when the combat camera is much closer.
                Vector3 cameraLocal = layer.layer.parent.InverseTransformPoint(targetCamera.transform.position);
                position.x = Mathf.Lerp(cameraLocal.x, position.x, combatScale);
                position.y = Mathf.Lerp(cameraLocal.y, position.y, combatScale);
                scale.x *= combatScale;
                scale.y *= combatScale;
            }
            layer.layer.localScale = scale;
            layer.layer.localPosition = position;
            if (layer.isNebula && layer.spriteRenderer != null)
            {
                Color color = layer.baseColor;
                color.r *= _nebulaBrightness; color.g *= _nebulaBrightness; color.b *= _nebulaBrightness;
                layer.spriteRenderer.color = color;
            }

            if (debugLogs)
            {
                AppLog.Info(DebugLogChannel.SystemMap,
                    typeof(SystemFrameParallax2),
                    layer.debugName +
                    " | targetDelta = " + targetDelta +
                    " | manualOffset = " + manualOffset +
                    " | parallaxOffset = " + parallaxOffset +
                    " | finalPosition = " + layer.layer.localPosition +
                    " | cameraSize = " + cameraSize +
                    " | useMaxOffset = " + useMaxOffset);
            }
        }
    }

    private void OnDisable()
    {
        _nebulaBrightness = 1f;
        if (!_initialized || layers == null) return;
        foreach (var layer in layers)
            if (layer != null && layer.isNebula && layer.spriteRenderer != null)
                layer.spriteRenderer.color = layer.baseColor;
    }

    private float GetCameraSize()
    {
        if (targetCamera == null)
            return referenceCameraSize;

        if (!targetCamera.orthographic)
            return referenceCameraSize;

        return Mathf.Max(
            1f,
            targetCamera.orthographicSize
        );
    }

    private float GetZoomMultiplier(float cameraSize)
    {
        if (!compensateZoom)
            return 1f;

        if (referenceCameraSize <= 0f)
            return 1f;

        return Mathf.Max(
            0.25f,
            cameraSize / referenceCameraSize
        );
    }

    public void SetTarget(Transform newTarget)
    {
        target = newTarget;

        if (target != null)
            _targetStartPosition = target.position;
    }

    public void Recenter()
    {
        if (target != null)
            _targetStartPosition = target.position;
    }
}