using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

/// <summary>Presentation-only SF07 projection. Original coordinates remain the
/// ordering and fallback source; no ScriptableObject or travel graph is mutated.</summary>
internal sealed class GalaxySystemLayout2A
{
    private sealed class Entry
    {
        internal StarSystemNodeView2A Node;
        internal Vector3 Position, Scale;
        internal Vector2 Center, Extents;
        internal float Factor;
    }

    private readonly List<Entry> _entries = new();
    internal readonly Dictionary<string, Vector2> Positions = new();
    internal readonly Dictionary<string, Rect> Obstacles = new();
    internal readonly Rect Area;

    private GalaxySystemLayout2A(Rect area) { Area = area; }

    internal static GalaxySystemLayout2A TryApply(
        IReadOnlyList<StarSystemNodeView2A> nodes, IReadOnlyList<SectorConfig> sectors, Rect area)
    {
        if (nodes == null || sectors == null || sectors.Count != 10 ||
            area.width <= 0f || area.height <= 0f) return null;
        var byId = new Dictionary<string, StarSystemNodeView2A>();
        foreach (var node in nodes)
        {
            if (node == null || node.Config == null || string.IsNullOrEmpty(node.SystemId) ||
                byId.ContainsKey(node.SystemId)) return null;
            byId.Add(node.SystemId, node);
        }
        var result = new GalaxySystemLayout2A(area);
        var used = new HashSet<string>();
        float bandHeight = area.height / 10f;
        for (int i = 0; i < sectors.Count; i++)
        {
            var sector = sectors[i];
            if (sector == null || sector.Order != i + 1 || sector.Systems == null ||
                sector.Systems.Length == 0 || sector.Systems.Any(c => c == null)) return null;
            var ordered = sector.Systems.OrderBy(c => c.MapPosition.x)
                .ThenBy(c => c.Id, StringComparer.Ordinal).ToArray();
            float minY = ordered.Min(c => c.MapPosition.y);
            float maxY = ordered.Max(c => c.MapPosition.y);
            float middleY = (minY + maxY) * 0.5f;
            float cellWidth = area.width / ordered.Length;
            for (int j = 0; j < ordered.Length; j++)
            {
                var config = ordered[j];
                if (!used.Add(config.Id) || !byId.TryGetValue(config.Id, out var node)) return null;
                // Preserve the existing upper/lower row and left-to-right order.
                // Equal-Y sectors receive a deterministic stagger instead.
                bool upper = maxY - minY > 0.001f ? config.MapPosition.y > middleY : j % 2 == 1;
                Vector2 center = new Vector2(area.xMin + (j + 0.5f) * cellWidth,
                    area.yMin + (i + (upper ? 0.70f : 0.30f)) * bandHeight);
                Vector2 extents = MeasureExtents(node);
                float factor = Mathf.Min(1f, Mathf.Min(
                    cellWidth * 0.44f / Mathf.Max(extents.x, 0.001f),
                    bandHeight * 0.26f / Mathf.Max(extents.y, 0.001f)));
                result._entries.Add(new Entry { Node = node, Position = node.transform.position,
                    Scale = node.transform.localScale, Center = center, Extents = extents, Factor = factor });
            }
        }
        if (used.Count != byId.Count) return null; // no partial projection

        // Keep all icons at the same relative scale; never resize one system
        // differently just because its name is longer.
        float commonScale = result._entries.Min(e => e.Factor);
        foreach (var e in result._entries)
        {
            e.Node.transform.localScale = e.Scale * commonScale;
            e.Node.transform.position = new Vector3(e.Center.x, e.Center.y, e.Position.z);
            result.Positions.Add(e.Node.SystemId, e.Center);
            Vector2 half = e.Extents * commonScale;
            result.Obstacles.Add(e.Node.SystemId, new Rect(e.Center-half, half*2f));
        }
        return result;
    }

    internal void Restore()
    {
        foreach (var e in _entries)
        {
            if (e.Node == null) continue;
            e.Node.transform.position = e.Position;
            e.Node.transform.localScale = e.Scale;
        }
    }

    // Include inactive state icons, both TMP rectangles and actual text mesh.
    // The full-size rectangle reserves room even when undiscovered text is "???".
    internal static Vector2 MeasureExtents(StarSystemNodeView2A node)
    {
        Vector3 origin = node.transform.position;
        Vector2 e = Vector2.zero;
        void Include(Vector3 point)
        {
            Vector3 d = point-origin;
            e.x = Mathf.Max(e.x, Mathf.Abs(d.x));
            e.y = Mathf.Max(e.y, Mathf.Abs(d.y));
        }
        void IncludeBounds(Transform transform, Bounds bounds)
        {
            for (int x = 0; x < 2; x++)
                for (int y = 0; y < 2; y++)
                    Include(transform.TransformPoint(new Vector3(x == 0 ? bounds.min.x : bounds.max.x,
                        y == 0 ? bounds.min.y : bounds.max.y, bounds.center.z)));
        }
        foreach (var sprite in node.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (sprite.sprite != null) IncludeBounds(sprite.transform, sprite.sprite.bounds);
            // Reserve the discovered system sprite even in the hidden state.
            if (sprite.name == "StarSystemImage" && node.Config.Icon != null)
                IncludeBounds(sprite.transform, node.Config.Icon.bounds);
        }
        var corners = new Vector3[4];
        foreach (var label in node.GetComponentsInChildren<TMP_Text>(true))
        {
            label.rectTransform.GetWorldCorners(corners);
            foreach (var corner in corners) Include(corner);
            if (label.font != null)
            {
                label.ForceMeshUpdate(true, true);
                IncludeBounds(label.transform, label.textBounds);
            }
        }
        // Reserve a small minimum envelope for unassigned artwork, too.
        return Vector2.Max(e, new Vector2(0.10f, 0.10f));
    }

    internal float ChooseCurve(string from, string to, float preferred, float clearance)
    {
        preferred = Mathf.Clamp(preferred, -0.5f, 0.5f);
        float best = preferred;
        int bestScore = ScoreCurve(from, to, preferred, clearance);
        if (bestScore == 0) return best;
        var candidates = Enumerable.Range(-20,41).Select(i => i * 0.025f)
            .OrderBy(c => Mathf.Abs(c-preferred)).ThenBy(c => c);
        foreach (float candidate in candidates)
        {
            int score = ScoreCurve(from, to, candidate, clearance);
            if (score < bestScore)
            { best = candidate; bestScore = score; }
            if (bestScore == 0) break;
        }
        return best;
    }

    // Score the continuous route approximation, not just the rendered dots.
    // Leaving the map is much more costly than an unavoidable object crossing.
    // Each third-party system is counted once; route endpoints are intentional.
    internal int ScoreCurve(string from, string to, float curve, float clearance)
    {
        Vector2 a = Positions[from], b = Positions[to];
        const int steps = 96;
        var points = new Vector2[steps+1];
        bool outside = false;
        Vector2 min = a, max = a;
        Rect inner = Rect.MinMaxRect(Area.xMin+clearance, Area.yMin+clearance,
            Area.xMax-clearance, Area.yMax-clearance);
        for (int i=0; i<=steps; i++)
        {
            points[i] = GalaxyRouteLineView.EvaluateCurvePoint(a,b,i/(float)steps,curve);
            outside |= !inner.Contains(points[i]);
            min=Vector2.Min(min,points[i]); max=Vector2.Max(max,points[i]);
        }
        int hits = 0;
        foreach (var pair in Obstacles)
        {
            if (pair.Key == from || pair.Key == to) continue;
            Rect r = pair.Value;
            r = Rect.MinMaxRect(r.xMin-clearance,r.yMin-clearance,r.xMax+clearance,r.yMax+clearance);
            if (r.xMin>max.x || r.xMax<min.x || r.yMin>max.y || r.yMax<min.y) continue;
            for (int i=1;i<=steps;i++)
            {
                if (!Intersects(points[i-1],points[i],r)) continue;
                hits++; break;
            }
        }
        return (outside ? 10000 : 0)+hits;
    }

    private static bool Intersects(Vector2 a, Vector2 b, Rect r)
    {
        Vector2 d = b-a;
        float lo=0f, hi=1f;
        return Clip(-d.x,a.x-r.xMin,ref lo,ref hi) &&
            Clip(d.x,r.xMax-a.x,ref lo,ref hi) &&
            Clip(-d.y,a.y-r.yMin,ref lo,ref hi) &&
            Clip(d.y,r.yMax-a.y,ref lo,ref hi);
    }

    private static bool Clip(float p,float q,ref float lo,ref float hi)
    {
        if (Mathf.Abs(p)<0.000001f) return q>=0f;
        float t=q/p;
        if (p<0f) { if(t>hi)return false; lo=Mathf.Max(lo,t); }
        else { if(t<lo)return false; hi=Mathf.Min(hi,t); }
        return true;
    }
}
