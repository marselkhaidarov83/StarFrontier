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
        internal Vector2 Center, BaselineCenter;
        internal float BandHeight, CellLeft, CellRight;
        internal bool Upper;
        internal int Sector;
        internal float IconWidth, MarkerWidth, TitleScale, LegacyTitleWidth;
        internal Rect ArtBox, TitleBox, MarkerBox;
        internal Vector2 TitleSize;
        internal readonly List<Rect> Parts = new();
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

    private const float Sf07ArtworkScale = 2f;
    private readonly List<Entry> _entries = new();
    internal readonly Dictionary<string, Vector2> Positions = new();
    internal readonly Dictionary<string, Rect> Obstacles = new();
    internal readonly Dictionary<string, List<Rect>> VisualParts = new();
    private static readonly Dictionary<Sprite, Rect> AlphaRects = new();
    internal readonly List<string> PlacementIssues = new();
    internal readonly Rect Area;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ClearAlphaCache() => AlphaRects.Clear();

    private GalaxySystemLayout2A(Rect area) { Area = area; }

    internal static GalaxySystemLayout2A TryApply(
        IReadOnlyList<StarSystemNodeView2A> nodes, IReadOnlyList<SectorConfig> sectors, Rect area, float hudFontWorld)
    {
        if (nodes == null || sectors == null || sectors.Count != 10 ||
            area.width <= 0f || area.height <= 0f || hudFontWorld <= 0f) return null;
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
            // Fit each row into equal cells, with the original stagger/order.
            // For a 3+2 sector the two-node row occupies the gaps of the
            // three-node row. The three-node row no longer wastes its edges.
            bool[] upperRows=ordered.Select((c,j)=>maxY-minY>0.001f?
                c.MapPosition.y>middleY:j%2==1).ToArray();
            int lowerCount=upperRows.Count(v=>!v);
            int upperCount=ordered.Length-lowerCount;
            int lowerRank=0,upperRank=0;
            for (int j=0;j<ordered.Length;j++)
            {
                var config=ordered[j];
                if (!used.Add(config.Id)||!byId.TryGetValue(config.Id,out var node)) return null;
                bool upper=upperRows[j];
                int count=upper?upperCount:lowerCount;
                int rank=upper?upperRank++:lowerRank++;
                int maxCount=Mathf.Max(lowerCount,upperCount);
                float pitch=area.width/Mathf.Max(1,maxCount);
                // Equal-length rows retain a small opposite offset.
                float offset=lowerCount==upperCount && count>1?
                    (upper?0.10f:-0.10f)*pitch:0f;
                float x=area.center.x+(rank-(count-1)*0.5f)*pitch+offset;
                float half=Mathf.Min(pitch*0.5f,Mathf.Min(x-area.xMin,area.xMax-x));
                Vector2 center=new Vector2(x,area.yMin+(i+(upper?0.815f:0.315f))*bandHeight);
                result._entries.Add(new Entry { Node=node, Position=node.transform.position,
                    Scale=node.transform.localScale, Center=center, BandHeight=bandHeight,
                    CellLeft=x-half, CellRight=x+half, Upper=upper, Sector=i, BaselineCenter=center });
            }
        }
        if (used.Count != byId.Count) return null; // no partial projection

        // Preserve the old route obstacle sizes as well as the old curve
        // search. This computes the historical title width without rendering it.
        float legacyTitleScale=result._entries.Min(e=>
        {
            var label=e.Node.LayoutTitle;
            if(label==null) return float.PositiveInfinity;
            Vector2 size=label.GetPreferredValues(e.Node.Config.DisplayName,
                float.PositiveInfinity,float.PositiveInfinity);
            return Mathf.Min((e.CellRight-e.CellLeft)*.95f/Mathf.Max(.01f,size.x*1.04f),
                bandHeight*.135f/Mathf.Max(.01f,size.y*1.04f));
        });
        foreach (var e in result._entries)
        {
            result.PrepareEntry(e,hudFontWorld);
            var pref=e.Node.LayoutTitle.GetPreferredValues(e.Node.Config.DisplayName,
                float.PositiveInfinity,float.PositiveInfinity);
            e.LegacyTitleWidth=Mathf.Max(.01f,pref.x*1.04f)*legacyTitleScale;
        }
        result.AdjustOnlyRequestedEdges();
        result.PlaceTitles();
        foreach (var e in result._entries)
        {
            e.Node.transform.position = new Vector3(e.Center.x, e.Center.y, e.Position.z);
            result.ApplyCompactVisuals(e,e.TitleScale);
            result.Positions.Add(e.Node.SystemId, e.Center);
        }
        if(result.PlacementIssues.Count>0)
            Debug.LogWarning("SF07 layout constraints: "+string.Join("; ",result.PlacementIssues));
        return result;
    }

    // Sprite assets are non-readable. Read a small GPU copy once per distinct
    // sprite; reserve alpha-visible pixels plus a one-texel safety margin.
    // The full sprite size and scale remain exactly as accepted by the owner.
    internal static Rect VisibleSpriteRect(Sprite sprite)
    {
        if(sprite==null) return new Rect(-.5f,-.5f,1f,1f);
        if(AlphaRects.TryGetValue(sprite,out var cached)) return cached;
        Rect result=new Rect(-.5f,-.5f,1f,1f);
        if(!sprite.packed && sprite.texture!=null &&
            SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            const int n=256;
            var target=RenderTexture.GetTemporary(n,n,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var prior=RenderTexture.active;
            Texture2D copy=null;
            try
            {
                Rect r=sprite.rect;
                var tex=sprite.texture;
                Graphics.Blit(tex,target,new Vector2(r.width/tex.width,r.height/tex.height),
                    new Vector2(r.x/tex.width,r.y/tex.height));
                RenderTexture.active=target;
                copy=new Texture2D(n,n,TextureFormat.RGBA32,false,true);
                copy.ReadPixels(new Rect(0,0,n,n),0,0,false);
                var pixels=copy.GetPixels32();
                int x0=n,y0=n,x1=-1,y1=-1;
                for(int y=0;y<n;y++) for(int x=0;x<n;x++)
                {
                    if(pixels[y*n+x].a<8) continue;
                    x0=Mathf.Min(x0,x); x1=Mathf.Max(x1,x);
                    y0=Mathf.Min(y0,y); y1=Mathf.Max(y1,y);
                }
                if(x1>=x0 && y1>=y0)
                    result=Rect.MinMaxRect(Mathf.Max(0,x0-1)/(float)n-.5f,
                        Mathf.Max(0,y0-1)/(float)n-.5f,
                        Mathf.Min(n,x1+2)/(float)n-.5f,Mathf.Min(n,y1+2)/(float)n-.5f);
            }
            finally
            {
                RenderTexture.active=prior;
                RenderTexture.ReleaseTemporary(target);
                if(copy!=null) UnityEngine.Object.Destroy(copy);
            }
        }
        AlphaRects[sprite]=result;
        return result;
    }

    private static Rect Union(Rect a,Rect b)=>Rect.MinMaxRect(Mathf.Min(a.xMin,b.xMin),
        Mathf.Min(a.yMin,b.yMin),Mathf.Max(a.xMax,b.xMax),Mathf.Max(a.yMax,b.yMax));
    private static Rect Translate(Rect r,Vector2 v)=>new Rect(r.position+v,r.size);
    private static Rect Centered(Vector2 c,float w,float h)=>new Rect(c-new Vector2(w,h)*.5f,new Vector2(w,h));

    internal static Rect VisibleFittedRect(Sprite sprite,float width,float height)
    {
        if(sprite==null) return Centered(Vector2.zero,width,height);
        Vector3 size=sprite.bounds.size;
        float k=Mathf.Min(width/Mathf.Max(size.x,.000001f),height/Mathf.Max(size.y,.000001f));
        Rect a=VisibleSpriteRect(sprite);
        return Rect.MinMaxRect(a.xMin*size.x*k,a.yMin*size.y*k,a.xMax*size.x*k,a.yMax*size.y*k);
    }

    private void PrepareEntry(Entry e,float hudFontWorld)
    {
        float h=e.BandHeight;
        float cellWidth=e.CellRight-e.CellLeft;
        e.IconWidth=Mathf.Min(h*.94f,cellWidth*.88f);
        e.MarkerWidth=Mathf.Min(h*.96f,cellWidth*.90f);
        bool hasArt=false;
        e.Node.VisitLayoutSprites((r,s)=>
        {
            if(r==null||s==null) return;
            if(r!=e.Node.LayoutMainIcon && r!=e.Node.LayoutCurrentIcon) return;
            float w=r==e.Node.LayoutMainIcon?e.IconWidth:e.MarkerWidth;
            Rect box=VisibleFittedRect(s,w*Sf07ArtworkScale,h*.35f*Sf07ArtworkScale);
            if(r==e.Node.LayoutCurrentIcon)
            {
                e.MarkerBox=box;
                return;
            }
            e.ArtBox=hasArt?Union(e.ArtBox,box):box;
            hasArt=true;
        });
        if(!hasArt) e.ArtBox=Centered(Vector2.zero,e.IconWidth*2f,h*.70f);
        float badgeWidth=Mathf.Min(h*.20f,e.IconWidth*.35f);
        float badgeX=e.IconWidth*.5f-badgeWidth*.5f;
        e.ArtBox=Union(e.ArtBox,Centered(new Vector2(badgeX,0f),badgeWidth,h*.35f));
        var title=e.Node.LayoutTitle;
        // TextMeshPro (3D) font units are 0.1 of TextMeshProUGUI units.
        // Match effective font size to the live HUD reference, not a per-name fit.
        e.TitleScale=hudFontWorld/Mathf.Max(.001f,title.fontSize*(title is TextMeshProUGUI?1f:.1f));
        Vector2 pref=title.GetPreferredValues(e.Node.Config.DisplayName,float.PositiveInfinity,float.PositiveInfinity);
        e.TitleSize=Vector2.Max(pref*1.04f,new Vector2(.01f,.01f))*e.TitleScale;
        float gap=h*.025f;
        e.TitleBox=Centered(new Vector2(0,e.ArtBox.yMin-gap-e.TitleSize.y*.5f),e.TitleSize.x,e.TitleSize.y);
        e.Parts.Add(e.ArtBox);
        e.Parts.Add(e.TitleBox);
    }

    // Restore b70025e's stagger: no optimizer may move interior systems,
    // merge rows, change row membership, or change the accepted sprite scale.
    private void AdjustOnlyRequestedEdges()
    {
        float h=Area.height/10f;
        float margin=h*.025f;
        foreach(var group in _entries.GroupBy(e=>e.Sector))
        {
            var ordered=group.OrderBy(e=>e.BaselineCenter.x).ToArray();
            if(ordered.Length>1)
            {
                var left=ordered[0];
                var right=ordered[ordered.Length-1];
                Rect a=Union(Union(left.ArtBox,left.MarkerBox),left.TitleBox);
                Rect b=Union(Union(right.ArtBox,right.MarkerBox),right.TitleBox);
                // Only move the two outside systems, never the inner columns.
                float xLeft=Mathf.Max(Area.xMin+margin-a.xMin,
                    left.BaselineCenter.x-Area.width*.07f);
                float xRight=Mathf.Min(Area.xMax-margin-b.xMax,
                    right.BaselineCenter.x+Area.width*.07f);
                left.Center=new Vector2(Mathf.Min(left.BaselineCenter.x,xLeft),left.Center.y);
                right.Center=new Vector2(Mathf.Max(right.BaselineCenter.x,xRight),right.Center.y);
            }
        }
        // Only the two HUD-facing rows may move vertically. All members
        // move together, so the existing horizontal row remains intact.
        var top=_entries.Where(e=>e.Sector==9&&e.Upper).ToArray();
        var bottom=_entries.Where(e=>e.Sector==0&&!e.Upper).ToArray();
        if(top.Length>0)
        {
            float dy=top.Min(e=>Area.yMax-margin-e.Center.y-
                Mathf.Max(e.ArtBox.yMax,e.MarkerBox.yMax));
            dy=Mathf.Clamp(dy,-h*.23f,0f);
            foreach(var e in top) e.Center+=Vector2.up*dy;
        }
        if(bottom.Length>0)
        {
            float dy=bottom.Max(e=>Area.yMin+margin-e.Center.y-
                Mathf.Min(e.TitleBox.yMin,Mathf.Min(e.ArtBox.yMin,e.MarkerBox.yMin)));
            dy=Mathf.Clamp(dy,0f,h*.23f);
            foreach(var e in bottom) e.Center+=Vector2.up*dy;
        }
    }

    private Rect CurrentArt(Entry e)
    {
        // Only the real current-system marker is drawn. Do not reserve a
        // current-system marker at all 51 nodes when laying out captions.
        var marker=e.Node.LayoutCurrentIcon;
        return marker!=null&&marker.gameObject.activeSelf&&marker.enabled
            ?Union(e.ArtBox,e.MarkerBox):e.ArtBox;
    }

    // Only captions may be adjusted after the requested edge corrections.
    // Keep the text centered and on one line, with the HUD font unchanged.
    // Find the closest free vertical slot below its own visible artwork;
    // if none exists, retain a diagnostic instead of moving a system.
    private void PlaceTitles()
    {
        float h=Area.height/10f, gap=h*.025f;
        var placed=new List<Rect>();
        var art=_entries.ToDictionary(e=>e,e=>Translate(CurrentArt(e),e.Center));
        foreach(var e in _entries.OrderBy(e=>e.Center.y).ThenBy(e=>e.Center.x))
        {
            Rect own=art[e];
            float bandBottom=Area.yMin+e.Sector*h;
            float maxY=own.yMin-gap-e.TitleSize.y*.5f;
            float minY=bandBottom+gap+e.TitleSize.y*.5f;
            float bestY=maxY, best=float.PositiveInfinity;
            // Keep name directly underneath. A bounded downward search can
            // avoid another caption or sprite without moving any system.
            for(int i=0;i<=24;i++)
            {
                float y=Mathf.Lerp(maxY,Mathf.Min(maxY,minY),i/24f);
                Rect box=Centered(new Vector2(e.Center.x,y),e.TitleSize.x,e.TitleSize.y);
                float score=0f;
                if(box.yMin<bandBottom+gap) score+=10000f;
                if(box.xMin<Area.xMin+gap||box.xMax>Area.xMax-gap) score+=10000f;
                foreach(var pair in art)
                    if(pair.Key!=e&&box.Overlaps(pair.Value)) score+=1000f;
                foreach(var other in placed)
                    if(box.Overlaps(other)) score+=1000f;
                score+=(maxY-y)/h;
                if(score<best){best=score;bestY=y;}
                if(score<1f) break;
            }
            e.TitleBox=Centered(new Vector2(0,bestY-e.Center.y),e.TitleSize.x,e.TitleSize.y);
            e.Parts.Clear();
            e.Parts.Add(CurrentArt(e));
            e.Parts.Add(e.TitleBox);
            placed.Add(Translate(e.TitleBox,e.Center));
            if(best>=1000f) PlacementIssues.Add(e.Node.SystemId+": caption has insufficient free space at HUD font size");
        }
        // Record geometry conflicts rather than change the approved layout.
        for(int i=0;i<_entries.Count;i++)
        {
            var e=_entries[i];
            Rect band=Rect.MinMaxRect(Area.xMin,Area.yMin+e.Sector*h,
                Area.xMax,Area.yMin+(e.Sector+1)*h);
            foreach(var part in e.Parts)
            {
                Rect r=Translate(part,e.Center);
                if(r.xMin<band.xMin-.0001f||r.xMax>band.xMax+.0001f||
                    r.yMin<band.yMin-.0001f||r.yMax>band.yMax+.0001f)
                    PlacementIssues.Add(e.Node.SystemId+": visible element outside own sector");
                for(int j=0;j<i;j++)
                    foreach(var q in _entries[j].Parts)
                        if(r.Overlaps(Translate(q,_entries[j].Center)))
                            PlacementIssues.Add(e.Node.SystemId+": overlap with "+_entries[j].Node.SystemId);
            }
        }
    }

    // SF07 has two half-height rows per sector. Allocate independent slots
    // instead of letting the largest legacy text rectangle shrink every icon.
    private void ApplyCompactVisuals(Entry e,float titleScale)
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
            e.Collider.radius=h*0.23f/Mathf.Max(Mathf.Abs(n.transform.lossyScale.x),0.000001f);
        }

        // Consistent vertical composition: wide artwork, centered name
        // underneath, small status badges on the side. No lateral titles,
        // word splitting, or per-name font-size variation.
        float iconWidth=e.IconWidth;
        float iconHeight=h*0.35f;
        float markerWidth=e.MarkerWidth;
        float badgeWidth=Mathf.Min(h*0.20f,iconWidth*0.35f);
        float badgeX=iconWidth*0.5f-badgeWidth*0.5f;
        var warCenter=e.Center+new Vector2(badgeX,h*0.115f);
        var fuelCenter=e.Center+new Vector2(badgeX,-h*0.115f);
        n.RefreshCompactLayout=()=>
        {
            // Owner accepted the exact 2x artwork size.
            // Preserve accepted artwork size while the layout moves the centers.
            FitSprite(n.LayoutMainIcon,e.Center,iconWidth*Sf07ArtworkScale,iconHeight*Sf07ArtworkScale);
            FitSprite(n.LayoutCurrentIcon,e.Center,markerWidth*Sf07ArtworkScale,h*0.35f*Sf07ArtworkScale);
            FitSprite(n.LayoutWarIcon,warCenter,badgeWidth,h*0.12f);
            FitSprite(n.LayoutFuelIcon,fuelCenter,badgeWidth,h*0.12f);
        };
        var refreshSprites=n.RefreshCompactLayout;
        n.RefreshCompactLayout=()=>
        {
            refreshSprites();
            float titleY=Mathf.Min(e.TitleBox.center.y,CurrentArt(e).yMin-h*.025f-e.TitleSize.y*.5f);
            FitUniformTitle(n.LayoutTitle,n.Config.DisplayName,
                e.Center+new Vector2(0,titleY),titleScale);
        };
        n.RefreshCompactLayout();
        FitLabel(n.LayoutFuelText,"9999",fuelCenter,badgeWidth*.88f,h*.10f);

        var parts=e.Parts.Select(r=>Translate(r,e.Center)).ToList();
        VisualParts.Add(n.SystemId,parts);
        // Original b70025e obstacle geometry and route scoring. The enlarged
        // marker bounds dominate the former small title width.
        float oldHalf=Mathf.Max(markerWidth*Sf07ArtworkScale,e.LegacyTitleWidth)*.5f;
        float verticalHalf=h*.175f*Sf07ArtworkScale;
        Obstacles.Add(n.SystemId,Rect.MinMaxRect(e.Center.x-oldHalf,e.Center.y-Mathf.Max(h*.3125f,verticalHalf),
            e.Center.x+oldHalf,e.Center.y+verticalHalf));
    }

    private static float FitUniformTitle(TMP_Text label,string sample,Vector2 center,float scale)
    {
        if(label==null) return 0f;
        Vector2 preferred=label.GetPreferredValues(sample,float.PositiveInfinity,float.PositiveInfinity);
        Vector2 size=new Vector2(Mathf.Max(0.01f,preferred.x*1.04f),Mathf.Max(0.01f,preferred.y*1.04f));
        var rect=label.rectTransform;
        rect.sizeDelta=size;
        Vector3 parentScale=rect.parent.lossyScale;
        rect.localScale=new Vector3(scale/Mathf.Max(Mathf.Abs(parentScale.x),0.000001f),
            scale/Mathf.Max(Mathf.Abs(parentScale.y),0.000001f),rect.localScale.z);
        rect.position=new Vector3(center.x,center.y,rect.position.z);
        return size.x*scale;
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

    private static float FitLabel(TMP_Text label,string sample,Vector2 center,float width,float height)
    {
        if(label==null) return 0f;
        Vector2 preferred=label.GetPreferredValues(sample,float.PositiveInfinity,float.PositiveInfinity);
        float w=Mathf.Max(preferred.x,0.01f)*1.025f;
        float h=Mathf.Max(preferred.y,0.01f)*1.025f;
        float k=Mathf.Min(width/w,height/h);
        var rect=label.rectTransform;
        rect.sizeDelta=new Vector2(w,h);
        Vector3 parentScale=rect.parent.lossyScale;
        rect.localScale=new Vector3(k/Mathf.Max(Mathf.Abs(parentScale.x),0.000001f),
            k/Mathf.Max(Mathf.Abs(parentScale.y),0.000001f),rect.localScale.z);
        rect.position=new Vector3(center.x,center.y,rect.position.z);
        return w*k;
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
