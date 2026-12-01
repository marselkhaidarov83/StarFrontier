using System;
using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("MK005GalaxyPanoramaPlayMode")]

/// <summary>Single source of screen metrics for the galaxy map. The normal
/// path uses Unity Screen and camera APIs unchanged. PlayMode tests can
/// temporarily supply deterministic simulator metrics without resizing a device.</summary>
internal static class GalaxyMapScreenMetrics2A
{
    private struct Metrics
    {
        public int Width, Height;
        public Rect SafeArea;
    }

    private static Metrics? _override;

    internal static int Width => _override?.Width ?? Screen.width;
    internal static int Height => _override?.Height ?? Screen.height;
    internal static Rect SafeArea => _override?.SafeArea ?? Screen.safeArea;

    internal static Vector3 ScreenToWorldPoint(Camera camera, Vector3 point)
    {
        // Screen metrics and viewport fractions must refer to the same
        // logical display, including Device Simulator and render targets.
        Rect rect = camera.rect;
        return camera.ViewportToWorldPoint(new Vector3(
            (point.x / Width - rect.x) / rect.width,
            (point.y / Height - rect.y) / rect.height, point.z));
    }

    internal static Vector2 WorldToScreenPoint(Camera camera, Vector3 point)
    {
        Vector2 pixels = RectTransformUtility.WorldToScreenPoint(camera, point);
        if (!_override.HasValue) return pixels;
        // Screen-space camera canvases rendered into a native-sized target
        // already return coordinates in that target's pixel space.
        if (camera != null && camera.targetTexture != null &&
            camera.targetTexture.width == Width && camera.targetTexture.height == Height)
            return pixels;
        return new Vector2(pixels.x * Width / Mathf.Max(1, Screen.width),
            pixels.y * Height / Mathf.Max(1, Screen.height));
    }

    internal static IDisposable OverrideForTests(int width, int height, Rect safeArea)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        var scope = new RestoreScope(_override);
        _override = new Metrics { Width = width, Height = height, SafeArea = safeArea };
        return scope;
    }

    private sealed class RestoreScope : IDisposable
    {
        private readonly Metrics? _previous;
        private bool _disposed;
        public RestoreScope(Metrics? previous) { _previous = previous; }
        public void Dispose()
        {
            if (_disposed) return;
            _override = _previous;
            _disposed = true;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() { _override = null; }
}
