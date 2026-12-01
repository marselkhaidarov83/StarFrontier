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
        internal Vector2 Center;
        internal float BandHeight, CellLeft, CellRight;
        internal readonly List<VisualSnapshot> Visuals = new();
        internal CircleCollider2D Collider;
        internal float ColliderRadius;
    }

    private sealed class VisualSnapshot
    {
        internal Transform Transform;
        internal Vector3 Position, Scale;
        internal Vector2 Size;
        internal void Restore()
        {
            if (Transform == null) return;
            Transform.localPosition=Position;
            Transform.localScale=Scale;
            if (Transform is RectTransform rect) rect.sizeDelta=Size;
        }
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
                    area.yMin + (i + (upper ? 0.75f : 0.25f)) * bandHeight);
                // Each staggered row has its own horizontal cells. Their edges
                // lie halfway between consecutive systems in that same row.
                float left=area.xMin, right=area.xMax;
                for (int k=0;k<ordered.Length;k++)
                {
                    if (k==j) continue;
                    bool otherUpper=maxY-minY>0.001f?ordered[k].MapPosition.y>middleY:k%2==1;
                    if (upper!=otherUpper) continue;
                    float midpoint=area.xMin+(j+k+1)*cellWidth*0.5f;
                    if(k<j) left=Mathf.Max(left,midpoint);
                    else right=Mathf.Min(right,midpoint);
                }
                result._entries.Add(new Entry { Node = node, Position = node.transform.position,
                    Scale = node.transform.localScale, Center = center, BandHeight=bandHeight,
                    CellLeft=left, CellRight=right });
            }
        }
        if (used.Count != byId.Count) return null; // no partial projection

        foreach (var e in result._entries)
        {
            e.Node.transform.position = new Vector3(e.Center.x, e.Center.y, e.Position.z);
            result.ApplyCompactVisuals(e);
            result.Positions.Add(e.Node.SystemId, e.Center);
        }
        return result;
    }

    // SF07 has two half-height rows per sector. Allocate independent slots
    // instead of letting the largest legacy text rectangle shrink every icon.
    private void ApplyCompactVisuals(Entry e)
    {
        var n=e.Node;
        float h=e.BandHeight;
        var transforms=new HashSet<Transform>();
        n.VisitLayoutSprites((r,s)=>{if(r!=null) transforms.Add(r.transform);});
        if(n.LayoutTitle!=null) transforms.Add(n.LayoutTitle.transform);
        if(n.LayoutFuelText!=null) transforms.Add(n.LayoutFuelText.transform);
        foreach(var t in transforms)
            e.Visuals.Add(new VisualSnapshot { Transform=t, Position=t.localPosition,
                Scale=t.localScale, Size=t is RectTransform rect?rect.sizeDelta:Vector2.zero });
        e.Collider=n.GetComponent<CircleCollider2D>();
        if(e.Collider!=null)
        {
            e.ColliderRadius=e.Collider.radius;
            e.Collider.radius=h*0.235f/Mathf.Max(Mathf.Abs(n.transform.lossyScale.x),0.000001f);
        }

        // Use the entire half-row height for the artwork, and put the title
        // beside it rather than spending that height on stacked text.
        float margin=h*0.018f;
        float leftSpace=e.Center.x-e.CellLeft;
        float rightSpace=e.CellRight-e.Center.x;
        float iconWidth=Mathf.Min(h*0.64f,2f*(Mathf.Min(leftSpace,rightSpace)-margin));
        float iconHeight=h*0.44f;
        bool titleRight=rightSpace>=leftSpace;
        float titleLeft=titleRight?e.Center.x+iconWidth*0.5f+margin:e.CellLeft+margin;
        float titleRightEdge=titleRight?e.CellRight-margin:e.Center.x-iconWidth*0.5f-margin;
        float titleCapacity=Mathf.Max(0.001f,titleRightEdge-titleLeft);
        var titleCenter=new Vector2((titleLeft+titleRightEdge)*0.5f,e.Center.y);
        // Keep small status badges over the edge of the icon, on the side
        // away from the title, so they cannot reduce the available text width.
        float badgeDirection=titleRight?-1f:1f;
        float badgeWidth=Mathf.Min(h*0.21f,iconWidth*0.40f);
        float badgeHeight=h*0.12f;
        float badgeX=badgeDirection*(iconWidth*0.5f-badgeWidth*0.5f);
        var warCenter=e.Center+new Vector2(badgeX,h*0.15f);
        var fuelCenter=e.Center+new Vector2(badgeX,-h*0.15f);
        n.RefreshCompactLayout=()=>
        {
            FitSprite(n.LayoutMainIcon,e.Center,iconWidth,iconHeight);
            FitSprite(n.LayoutCurrentIcon,e.Center,iconWidth,h*0.46f);
            FitSprite(n.LayoutWarIcon,warCenter,badgeWidth,badgeHeight);
            FitSprite(n.LayoutFuelIcon,fuelCenter,badgeWidth,badgeHeight);
        };
        n.RefreshCompactLayout();
        float titleWidth=FitLabel(n.LayoutTitle,n.Config.DisplayName,titleCenter,titleCapacity,h*0.42f,true);
        FitLabel(n.LayoutFuelText,"9999",fuelCenter,badgeWidth*0.88f,h*0.10f,false);

        // Reserve only the actual compact row. The neighboring row is
        // disjoint even when its label is horizontally staggered.
        float left=Mathf.Min(e.Center.x-iconWidth*0.5f,titleCenter.x-titleWidth*0.5f);
        float right=Mathf.Max(e.Center.x+iconWidth*0.5f,titleCenter.x+titleWidth*0.5f);
        Obstacles.Add(n.SystemId,Rect.MinMaxRect(left,e.Center.y-h*0.23f,right,e.Center.y+h*0.23f));
    }

    private static void FitSprite(SpriteRenderer r,Vector2 center,float width,float height)
    {
        if(r==null || r.sprite==null) return;
        var t=r.transform;
        var bounds=r.sprite.bounds;
        float k=Mathf.Min(width/Mathf.Max(bounds.size.x,0.000001f),
            height/Mathf.Max(bounds.size.y,0.000001f));
        Vector3 parentScale=t.parent.lossyScale;
        Vector3 scale=t.localScale;
        scale.x=k/Mathf.Max(Mathf.Abs(parentScale.x),0.000001f);
        scale.y=k/Mathf.Max(Mathf.Abs(parentScale.y),0.000001f);
        t.localScale=scale;
        Vector3 world=new Vector3(center.x,center.y,t.position.z);
        t.position=world-t.TransformVector(new Vector3(bounds.center.x,bounds.center.y,0f));
    }

    private static float FitLabel(TMP_Text label,string sample,Vector2 center,float width,float height,bool allowTwoLines)
    {
        if(label==null) return 0f;
        var rect=label.rectTransform;
        Vector2 preferred=label.GetPreferredValues(sample,float.PositiveInfinity,float.PositiveInfinity);
        float w=Mathf.Max(preferred.x,0.01f)*1.025f;
        float h=Mathf.Max(preferred.y,0.01f)*1.025f;
        float k=Mathf.Min(width/w,height/h);
        float boxW=w, boxH=h;
        // Try the largest useful scale within a two-line box. TMP does the
        // normal word wrapping; the label's runtime content is not changed.
        if(allowTwoLines)
        {
            float lo=k, hi=Mathf.Max(k,height/h);
            for(int i=0;i<16;i++)
            {
                float candidate=(lo+hi)*0.5f;
                float availableWidth=width/Mathf.Max(candidate,0.000001f);
                Vector2 wrapped=label.GetPreferredValues(sample,availableWidth,float.PositiveInfinity);
                if(wrapped.x*candidate<=width && wrapped.y*candidate*1.025f<=height &&
                    wrapped.y<=h*2.15f)
                    lo=candidate;
                else hi=candidate;
            }
            if(lo>k*1.001f)
            {
                k=lo;
                boxW=width/k;
                boxH=height/k;
            }
        }
        rect.sizeDelta=new Vector2(boxW,boxH);
        Vector3 parentScale=rect.parent.lossyScale;
        rect.localScale=new Vector3(k/Mathf.Max(Mathf.Abs(parentScale.x),0.000001f),
            k/Mathf.Max(Mathf.Abs(parentScale.y),0.000001f),rect.localScale.z);
        rect.position=new Vector3(center.x,center.y,rect.position.z);
        return boxW*k;
    }

    internal void Restore()
    {
        foreach (var e in _entries)
        {
            if (e.Node == null) continue;
            e.Node.RefreshCompactLayout=null;
            foreach(var visual in e.Visuals) visual.Restore();
            if(e.Collider!=null) e.Collider.radius=e.ColliderRadius;
            e.Node.transform.position = e.Position;
            e.Node.transform.localScale = e.Scale;
        }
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
