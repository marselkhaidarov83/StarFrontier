#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

/// <summary>SF07 integration of the production fitters, builders, real configs,
/// real system/sector/route/HUD prefabs. No bootstrap or save writes.</summary>
public sealed class MK005_SF07_SystemLayout_PlayModeTests
{
    private GameObject _root;
    private Camera _camera;
    private RenderTexture _target;
    private Canvas _hud;
    private GalaxyMapViewFitter _map;
    private GalaxySectorVisualFitter2A _art;
    private GalaxyMapSystemBuilder _systems;
    private GalaxyMapRoutesBuilder2A _routes;
    private SectorConfig[] _sectors;
    private StarSystemNodeView2A[] _nodes;
    private GalaxySectorNodeView2A[] _bands;
    private Dictionary<string,GalaxyRouteLineView> _views;
    private Dictionary<string,Vector3> _legacyPositions, _legacyScales;
    private static readonly MK005_GalaxyPanorama_PixelPlayModeTests.Profile Profile =
        MK005_GalaxyPanorama_PixelPlayModeTests.Profiles[6];
    private const float Eps=0.002f;
    private const int Layer=31;

    [Test]
    public void SF07_All51SystemsInsideOwnBand_NoOverlaps_AndFirstSectorStaggered()
    {
        Build();
        Fit07();
        AssertPlacement();
    }

    [Test]
    public void SF07_ActualRoutesFollowNodes_OptimizeCurves_AndPreserveSelectedState()
    {
        Build();
        var first=_views.Values.First();
        first.SetVisualState(GalaxyMapRouteVisualState.SelectedPath);
        Fit07();
        var layout=Field<GalaxySystemLayout2A>(_systems,"_sf07Layout");
        int residual=0, baseline=0, improved=0, curved=0;
        var unique=_sectors.SelectMany(s=>s.Systems).SelectMany(s=>s.Routes)
            .Where(r=>r!=null).GroupBy(r=>GalaxyRouteLineView.MakeRouteKey(r.FromSystem.Id,r.ToSystem.Id))
            .Select(g=>g.First()).ToArray();
        Assert.That(_views.Count,Is.EqualTo(unique.Length));
        foreach(var config in unique)
        {
            string key=GalaxyRouteLineView.MakeRouteKey(config.FromSystem.Id,config.ToSystem.Id);
            var view=_views[key];
            var dots=Field<List<SpriteRenderer>>(view,"_routePoints");
            Assert.That(dots.Count,Is.GreaterThanOrEqualTo(2),key);
            Assert.That(Vector2.Distance(dots[0].transform.position,layout.Positions[view.FromSystemId]),Is.LessThan(Eps),key);
            Assert.That(Vector2.Distance(dots[dots.Count-1].transform.position,layout.Positions[view.ToSystemId]),Is.LessThan(Eps),key);
            float curve=Field<float?>(view,"_mapCurveOverride").Value;
            if(Mathf.Abs(curve)>.0001f)
            {
                curved++;
                Vector2 a=layout.Positions[view.FromSystemId], b=layout.Positions[view.ToSystemId];
                Vector2 mid=GalaxyRouteLineView.EvaluateCurvePoint(a,b,.5f,curve);
                Assert.That(Vector2.Distance(mid,(a+b)*.5f),Is.GreaterThan(0f),key+" nonzero bend");
            }
            int old=layout.ScoreCurve(view.FromSystemId,view.ToSystemId,config.GalaxyMapCurveStrength,view.PointClearance);
            int now=layout.ScoreCurve(view.FromSystemId,view.ToSystemId,curve,view.PointClearance);
            Assert.That(now,Is.LessThanOrEqualTo(old),key);
            Assert.That(now,Is.LessThan(10000),key+" leaves usable area");
            // Independently check all candidate strengths, not just the chosen one.
            for(int i=-20;i<=20;i++)
                Assert.That(now,Is.LessThanOrEqualTo(layout.ScoreCurve(view.FromSystemId,view.ToSystemId,i*0.025f,view.PointClearance)),key);
            baseline+=old; residual+=now; if(now<old) improved++;
        }
        Assert.That(curved,Is.GreaterThan(0),"curved routes must remain");
        Assert.That(Field<GalaxyMapRouteVisualState>(first,"_visualState"),Is.EqualTo(GalaxyMapRouteVisualState.SelectedPath));
        Assert.That(Field<List<SpriteRenderer>>(first,"_routePoints").All(d=>d.gameObject.activeSelf),Is.True);
        Assert.That(_views.Values.Count(v=>Field<GalaxyMapRouteVisualState>(v,"_visualState")==GalaxyMapRouteVisualState.Hidden),
            Is.EqualTo(_views.Count-1));
        TestContext.WriteLine($"SF07 routes={unique.Length}, legacy-curve score={baseline}, optimized score={residual}, improved={improved}, curved={curved}; residual crossings are reported, not silently deleted.");
    }

    [Test]
    public void SF07_CurveDetectorAvoidsAnArtificialObstacle()
    {
        Build();
        Fit07();
        var layout=Field<GalaxySystemLayout2A>(_systems,"_sf07Layout");
        // Independent, known avoidable case: a horizontal link with one obstacle
        // on its straight path. Use the same production scoring and curve search.
        layout.Positions["qa_a"]=new Vector2(layout.Area.center.x-2,layout.Area.center.y);
        layout.Positions["qa_b"]=new Vector2(layout.Area.center.x+2,layout.Area.center.y);
        layout.Obstacles.Clear();
        layout.Obstacles["qa_obstacle"]=new Rect(layout.Area.center-new Vector2(.2f,.2f),new Vector2(.4f,.4f));
        Assert.That(layout.ScoreCurve("qa_a","qa_b",0f,.03f),Is.EqualTo(1));
        float bend=layout.ChooseCurve("qa_a","qa_b",0f,.03f);
        Assert.That(Mathf.Abs(bend),Is.GreaterThan(0));
        Assert.That(layout.ScoreCurve("qa_a","qa_b",bend,.03f),Is.Zero);
    }

    [UnityTest]
    public IEnumerator SF07_RefitAndSwitchProfile_RestoresLegacyWithoutDriftOrDuplicateDots()
    {
        Build();
        Fit07();
        var positions=_nodes.ToDictionary(n=>n.SystemId,n=>n.transform.position);
        var scales=_nodes.ToDictionary(n=>n.SystemId,n=>n.transform.localScale);
        var counts=_views.ToDictionary(p=>p.Key,p=>Field<List<SpriteRenderer>>(p.Value,"_routePoints").Count);
        Fit07();
        foreach(var node in _nodes)
        {
            Assert.That(Vector3.Distance(node.transform.position,positions[node.SystemId]),Is.LessThan(Eps));
            Assert.That(Vector3.Distance(node.transform.localScale,scales[node.SystemId]),Is.LessThan(Eps));
        }
        foreach(var pair in _views)
            Assert.That(Field<List<SpriteRenderer>>(pair.Value,"_routePoints").Count,Is.EqualTo(counts[pair.Key]));
        using(GalaxyMapScreenMetrics2A.OverrideForTests(1440,3040,new Rect(0,0,1440,2930)))
        {
            _camera.aspect=1440f/3040;
            ApplyHud();
            _map.FitNow();
            _art.FitNow();
            Assert.That(Field<GalaxySystemLayout2A>(_systems,"_sf07Layout"),Is.Null);
            foreach(var node in _nodes)
            {
                Assert.That(node.transform.position,Is.EqualTo(_legacyPositions[node.SystemId]));
                Assert.That(node.transform.localScale,Is.EqualTo(_legacyScales[node.SystemId]));
            }
            foreach(var view in _views.Values)
                Assert.That(Field<float?>(view,"_mapCurveOverride"),Is.Null);
        }
        Fit07();
        AssertPlacement();
        foreach(var node in _nodes)
            Assert.That(Vector3.Distance(node.transform.position,positions[node.SystemId]),Is.LessThan(Eps));
        yield return null;
        foreach(var view in _views.Values)
        {
            var dots=Field<List<SpriteRenderer>>(view,"_routePoints");
            Assert.That(Field<Transform>(view,"pointsRoot").childCount,Is.EqualTo(dots.Count));
        }
    }

    [Test]
    public void SF07_SaveRealPrefabMapPreview()
    {
        Build();
        Fit07();
        Assert.That(SystemInfo.graphicsDeviceType,Is.Not.EqualTo(GraphicsDeviceType.Null));
        var folder=Path.GetFullPath(Path.Combine(Application.dataPath,"..","Logs","MK005_SF07_SystemLayout",
            DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff")));
        Directory.CreateDirectory(folder);
        var readback=new Texture2D(Profile.Width,Profile.Height,TextureFormat.RGBA32,false,true);
        try
        {
            // First screenshot: first sector open, other images cover their systems.
            foreach(var view in _views.Values)
                view.SetVisualState(view.FromSystemId.StartsWith("s01_",StringComparison.Ordinal)
                    && view.ToSystemId.StartsWith("s01_",StringComparison.Ordinal)
                    ? GalaxyMapRouteVisualState.Normal : GalaxyMapRouteVisualState.Hidden);
            Canvas.ForceUpdateCanvases();
            MK005_GalaxyPanorama_PixelPlayModeTests.Capture(_camera,_target,readback,Color.black);
            MK005_GalaxyPanorama_PixelPlayModeTests.SavePreview(readback,folder,"sector_01_open.png");
            // Diagnostic view: expose all 51 systems and all configured routes,
            // regardless of current unlock state. No runtime game state is changed.
            foreach(var band in _bands)
            {
                band.SectorImageRenderer.gameObject.SetActive(false);
                foreach(var label in band.GetComponentsInChildren<TMP_Text>(true)) label.gameObject.SetActive(false);
            }
            foreach(var view in _views.Values) view.SetVisualState(GalaxyMapRouteVisualState.Normal);
            MK005_GalaxyPanorama_PixelPlayModeTests.Capture(_camera,_target,readback,Color.black);
            MK005_GalaxyPanorama_PixelPlayModeTests.SavePreview(readback,folder,"all_51_systems_and_routes.png");
            TestContext.WriteLine(folder);
        }
        finally { Object.Destroy(readback); }
        // Keep screenshots available even when a layout constraint fails.
        AssertPlacement();
    }

    [Test]
    public void SF07_RuntimeVisualStates_DoNotCollapseOrMoveSystems()
    {
        Build();
        Fit07();
        var originalScales=_nodes.ToDictionary(n=>n.SystemId,n=>n.transform.localScale);
        // Apply the real production visual method, including empty/disabled TMP
        // fuel labels, hidden systems, current system and invasion indicators.
        ApplyMixedRuntimeVisuals();
        Fit07();
        AssertPlacement();
        foreach(var n in _nodes)
        {
            Assert.That(Vector3.Distance(n.transform.localScale,originalScales[n.SystemId]),Is.LessThan(Eps),n.SystemId);
            // Compare placement within the actual fitted band rather than exact
            // world position: the camera's legacy content envelope can change.
            var sprite=Field<SpriteRenderer>(n,"starSystemImage");
            Assert.That(sprite.gameObject.activeInHierarchy && sprite.enabled,Is.True,n.SystemId);
            Assert.That(sprite.sprite,Is.Not.Null,n.SystemId);
            AssertVisibleSize(n,sprite);
        }
    }

    [Test]
    public void SF07_All51RuntimeSystemIconsProduceVisiblePixels()
    {
        Build();
        ApplyMixedRuntimeVisuals();
        Fit07();
        AssertPlacement();
        Assert.That(SystemInfo.graphicsDeviceType,Is.Not.EqualTo(GraphicsDeviceType.Null));
        var folder=Path.GetFullPath(Path.Combine(Application.dataPath,"..","Logs","MK005_SF07_SystemLayout",
            DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff")+"_RUNTIME"));
        Directory.CreateDirectory(folder);
        var readback=new Texture2D(Profile.Width,Profile.Height,TextureFormat.RGBA32,false,true);
        try
        {
            foreach(var band in _bands)
            {
                band.SectorImageRenderer.gameObject.SetActive(false);
                foreach(var label in band.GetComponentsInChildren<TMP_Text>(true)) label.gameObject.SetActive(false);
            }
            foreach(var view in _views.Values) view.SetVisualState(GalaxyMapRouteVisualState.Normal);
            Canvas.ForceUpdateCanvases();
            MK005_GalaxyPanorama_PixelPlayModeTests.Capture(_camera,_target,readback,Color.black);
            MK005_GalaxyPanorama_PixelPlayModeTests.SavePreview(readback,folder,"all_51_runtime_states.png");

            // Render actual system sprites only, without HUD, route markers,
            // text or state icons that could falsely satisfy a visibility check.
            _hud.gameObject.SetActive(false);
            foreach(var view in _views.Values) view.gameObject.SetActive(false);
            var mainSprites=new HashSet<SpriteRenderer>(_nodes.Select(n=>Field<SpriteRenderer>(n,"starSystemImage")));
            foreach(var renderer in _root.GetComponentsInChildren<Renderer>(true))
                if(!(renderer is SpriteRenderer sprite && mainSprites.Contains(sprite))) renderer.enabled=false;
            MK005_GalaxyPanorama_PixelPlayModeTests.Capture(_camera,_target,readback,Color.black);
            var pixels=readback.GetPixels32();
            var failures=new List<string>();
            var report=new List<string>{"systemId,widthPx,heightPx,visiblePixels"};
            foreach(var n in _nodes)
            {
                var sprite=Field<SpriteRenderer>(n,"starSystemImage");
                Rect rect=PixelRect(sprite.bounds);
                int x0=Mathf.Clamp(Mathf.FloorToInt(rect.xMin),0,Profile.Width);
                int x1=Mathf.Clamp(Mathf.CeilToInt(rect.xMax),0,Profile.Width);
                int y0=Mathf.Clamp(Mathf.FloorToInt(rect.yMin),0,Profile.Height);
                int y1=Mathf.Clamp(Mathf.CeilToInt(rect.yMax),0,Profile.Height);
                int count=0;
                for(int y=y0;y<y1;y++) for(int x=x0;x<x1;x++)
                {
                    Color32 c=pixels[y*Profile.Width+x];
                    if(c.r>8 || c.g>8 || c.b>8) count++;
                }
                report.Add(FormattableString.Invariant($"{n.SystemId},{rect.width:F2},{rect.height:F2},{count}"));
                if(Mathf.Max(rect.width,rect.height)<80 || Mathf.Min(rect.width,rect.height)<45 || count<150)
                    failures.Add($"{n.SystemId}: {rect.width:F2}x{rect.height:F2}px, visible={count}");
            }
            MK005_GalaxyPanorama_PixelPlayModeTests.SavePreview(readback,folder,"system_icons_only.png");
            File.WriteAllLines(Path.Combine(folder,"visibility.csv"),report);
            TestContext.WriteLine(folder);
            Assert.That(failures,Is.Empty,string.Join("\n",failures));
        }
        finally { Object.Destroy(readback); }
    }

    private Rect PixelRect(Bounds bounds)
    {
        Vector3 low=_camera.WorldToViewportPoint(bounds.min);
        Vector3 high=_camera.WorldToViewportPoint(bounds.max);
        return Rect.MinMaxRect(low.x*Profile.Width,low.y*Profile.Height,
            high.x*Profile.Width,high.y*Profile.Height);
    }

    private void AssertVisibleSize(StarSystemNodeView2A node,SpriteRenderer sprite)
    {
        Rect rect=PixelRect(sprite.bounds);
        Assert.That(Mathf.Max(rect.width,rect.height),Is.GreaterThanOrEqualTo(80f),node.SystemId+" primary icon native pixels");
        Assert.That(Mathf.Min(rect.width,rect.height),Is.GreaterThanOrEqualTo(45f),node.SystemId+" primary icon short side");
    }

    private void ApplyMixedRuntimeVisuals()
    {
        var method=typeof(StarSystemNodeView2A).GetMethod("ApplyVisual",BindingFlags.Instance|BindingFlags.NonPublic);
        Assert.That(method,Is.Not.Null);
        for(int i=0;i<_nodes.Length;i++)
        {
            var n=_nodes[i];
            var title=Field<TMP_Text>(n,"titleText");
            if(i%5==1)
            {
                // Real undiscovered branch: null runtime state and no travel call.
                n.SetState();
                continue;
            }
            title.text=n.Config.DisplayName;
            bool fuel=i%5==3 || i%5==4;
            var state=new StarSystemRuntimeState { SystemId=n.SystemId, IsDiscovered=true,
                SystemStatus=i%5==3?StarSystemStatus.Threat:i%5==4?StarSystemStatus.Invasion:StarSystemStatus.Stable };
            Sprite system=i%5==2?Field<Sprite>(n,"disabledSystemSprite"):n.Config.Icon;
            Sprite fuelSprite=Field<Sprite>(n,i%5==4?"fuelNotEnoughSprite":"fuelNormalSprite");
            method.Invoke(n,new object[]{system,Color.white,fuelSprite,Color.white,fuel,
                fuel?"125":string.Empty,i==0,state});
        }
    }

    [Test]
    public void SF07_CompactLayout_UsesReadableIconsAndTitles_AndRestoresPrefab()
    {
        Build();
        var legacy=_nodes.ToDictionary(n=>n.SystemId,n=>(n.LayoutMainIcon.transform.localScale,
            n.LayoutTitle.rectTransform.sizeDelta,n.LayoutTitle.transform.localPosition));
        Fit07();
        AssertPlacement();
        float fontScale=_nodes[0].LayoutTitle.transform.lossyScale.y*_nodes[0].LayoutTitle.fontSize;
        var hudFont=_map.GetSf07HudFontReference();
        Assert.That(hudFont,Is.Not.Null);
        hudFont.ForceMeshUpdate(true,false);
        var root=(RectTransform)hudFont.GetComponentInParent<Canvas>().rootCanvas.transform;
        float hudUnits=root.InverseTransformVector(hudFont.transform.TransformVector(Vector3.up)).magnitude;
        float hudPixels=hudFont.fontSize*hudUnits*Profile.Height/root.rect.height;
        float worldPixels=Profile.Height/(2f*_camera.orthographicSize);
        Assert.That(fontScale*.1f*worldPixels,Is.EqualTo(hudPixels).Within(1f),"screen font size equals PlanetsText");
        foreach(var n in _nodes)
        {
            AssertVisibleSize(n,n.LayoutMainIcon);
            n.LayoutTitle.ForceMeshUpdate(true,true);
            var title=PixelRect(n.LayoutTitle.GetComponent<Renderer>().bounds);
            var icon=PixelRect(VisibleBounds(n.LayoutMainIcon));
            Assert.That(title.height,Is.GreaterThanOrEqualTo(16f),n.SystemId+" actual title height");
            Assert.That(n.LayoutTitle.textInfo.lineCount,Is.EqualTo(1),n.SystemId+" title line count");
            Assert.That(n.LayoutTitle.transform.lossyScale.y*n.LayoutTitle.fontSize,
                Is.EqualTo(fontScale).Within(0.0001f),n.SystemId+" common font scale");
            Assert.That(title.center.x,Is.EqualTo(icon.center.x).Within(3f),n.SystemId+" centered title");
            Assert.That(title.yMax,Is.LessThanOrEqualTo(icon.yMin-1f),n.SystemId+" title below visible icon");
        }
        _systems.RestoreLegacyMapLayout();
        foreach(var n in _nodes)
        {
            var old=legacy[n.SystemId];
            Assert.That(n.LayoutMainIcon.transform.localScale,Is.EqualTo(old.Item1));
            Assert.That(n.LayoutTitle.rectTransform.sizeDelta,Is.EqualTo(old.Item2));
            Assert.That(n.LayoutTitle.transform.localPosition,Is.EqualTo(old.Item3));
            Assert.That(n.RefreshCompactLayout,Is.Null);
        }
    }

    [Test]
    public void SF07_SystemArtwork_IsExactlyTwicePreviousLayoutSize()
    {
        Build();
        Fit07();
        var layout=Field<GalaxySystemLayout2A>(_systems,"_sf07Layout");
        Assert.That(layout,Is.Not.Null);
        float h=layout.Area.height/10f;
        foreach(var sector in _sectors)
        {
            var members=sector.Systems.Select(c=>_nodes.Single(n=>n.SystemId==c.Id)).ToArray();
            var ordered=members.OrderBy(n=>n.Config.MapPosition.x).ThenBy(n=>n.SystemId,StringComparer.Ordinal).ToArray();
            float minY=ordered.Min(n=>n.Config.MapPosition.y),maxY=ordered.Max(n=>n.Config.MapPosition.y);
            bool[] rows=ordered.Select((n,j)=>maxY-minY>.001f?n.Config.MapPosition.y>(minY+maxY)*.5f:j%2==1).ToArray();
            int lowCount=rows.Count(v=>!v),highCount=rows.Count(v=>v);
            float pitch=layout.Area.width/Mathf.Max(lowCount,highCount);
            int lowRank=0,highRank=0;
            for(int j=0;j<ordered.Length;j++)
            {
                var n=ordered[j];
                bool upper=rows[j];
                int count=upper?highCount:lowCount;
                int rank=upper?highRank++:lowRank++;
                float offset=lowCount==highCount&&count>1?(upper ? .10f : -.10f)*pitch:0f;
                float x=layout.Area.center.x+(rank-(count-1)*.5f)*pitch+offset;
                float half=Mathf.Min(pitch*0.5f,Mathf.Min(x-layout.Area.xMin,layout.Area.xMax-x));
                float oldWidth=Mathf.Min(h*0.94f,2f*half*0.88f);
                float oldHeight=h*0.35f;
                var sprite=n.LayoutMainIcon;
                Assert.That(sprite.sprite,Is.Not.Null,n.SystemId);
                Vector3 original=sprite.sprite.bounds.size;
                float baseline=Mathf.Min(oldWidth/original.x,oldHeight/original.y);
                Assert.That(sprite.bounds.size.x,Is.EqualTo(original.x*baseline*2f).Within(Eps),n.SystemId+" width");
                Assert.That(sprite.bounds.size.y,Is.EqualTo(original.y*baseline*2f).Within(Eps),n.SystemId+" height");
                Assert.That(Vector2.Distance(sprite.bounds.center,n.transform.position),Is.LessThan(Eps),n.SystemId+" unchanged center");
            }
        }
    }

    [Test]
    public void SF07_TitleGlyphHeight_MatchesBottomHudAtNativeResolution()
    {
        Build();
        Fit07();
        var hud=_map.GetSf07HudFontReference();
        Assert.That(hud,Is.Not.Null);
        hud.ForceMeshUpdate(true,false);
        float size=hud.fontSize;
        string original=hud.text;
        bool auto=hud.enableAutoSizing;
        var title=_nodes[0].LayoutTitle;
        string oldTitle=title.text;
        try
        {
            // Compare the same rendered glyph, rather than raw Inspector values.
            hud.enableAutoSizing=false;
            hud.fontSize=size;
            hud.text="М";
            title.text="М";
            hud.ForceMeshUpdate(true,true);
            title.ForceMeshUpdate(true,true);
            var root=(RectTransform)hud.GetComponentInParent<Canvas>().rootCanvas.transform;
            var hc=hud.textInfo.characterInfo[0];
            float h1=root.InverseTransformPoint(hud.transform.TransformPoint(hc.topLeft)).y;
            float h0=root.InverseTransformPoint(hud.transform.TransformPoint(hc.bottomLeft)).y;
            float hp=Mathf.Abs(h1-h0)*Profile.Height/root.rect.height;
            var tc=title.textInfo.characterInfo[0];
            float t1=_camera.WorldToViewportPoint(title.transform.TransformPoint(tc.topLeft)).y;
            float t0=_camera.WorldToViewportPoint(title.transform.TransformPoint(tc.bottomLeft)).y;
            float tp=Mathf.Abs(t1-t0)*Profile.Height;
            Assert.That(hp,Is.GreaterThan(0f));
            Assert.That(tp,Is.EqualTo(hp).Within(1.5f),"actual rendered glyph height");
        }
        finally
        {
            hud.text=original; hud.fontSize=size; hud.enableAutoSizing=auto;
            title.text=oldTitle;
        }
    }

    [Test]
    public void SF07_OnlyRequestedEdgesMove_StaggerMatchesAcceptedLayout()
    {
        Build();
        Fit07();
        var layout=Field<GalaxySystemLayout2A>(_systems,"_sf07Layout");
        Assert.That(layout,Is.Not.Null);
        float h=layout.Area.height/10f;
        for(int i=0;i<10;i++)
        {
            var nodes=_sectors[i].Systems.Select(c=>_nodes.Single(n=>n.SystemId==c.Id))
                .OrderBy(n=>n.Config.MapPosition.x).ThenBy(n=>n.SystemId,StringComparer.Ordinal).ToArray();
            float min=nodes.Min(n=>n.Config.MapPosition.y),max=nodes.Max(n=>n.Config.MapPosition.y);
            bool[] upper=nodes.Select((n,j)=>max-min>.001f?n.Config.MapPosition.y>(min+max)*.5f:j%2==1).ToArray();
            int lc=upper.Count(v=>!v),uc=upper.Count(v=>v),lr=0,ur=0;
            float pitch=layout.Area.width/Mathf.Max(lc,uc);
            var baseline=new Dictionary<StarSystemNodeView2A,Vector2>();
            for(int j=0;j<nodes.Length;j++)
            {
                bool u=upper[j];int count=u?uc:lc,rank=u?ur++:lr++;
                float offset=lc==uc&&count>1?(u ? .10f : -.10f)*pitch:0f;
                baseline[nodes[j]]=new Vector2(layout.Area.center.x+(rank-(count-1)*.5f)*pitch+offset,
                    layout.Area.yMin+(i+(u ? .815f : .315f))*h);
            }
            var ordered=nodes.OrderBy(n=>baseline[n].x).ToArray();
            for(int j=0;j<ordered.Length;j++)
            {
                var n=ordered[j];var old=baseline[n];Vector2 pos=n.transform.position;
                if(j==0) Assert.That(pos.x,Is.LessThanOrEqualTo(old.x+Eps),n.SystemId);
                else if(j==ordered.Length-1) Assert.That(pos.x,Is.GreaterThanOrEqualTo(old.x-Eps),n.SystemId);
                else Assert.That(pos.x,Is.EqualTo(old.x).Within(Eps),n.SystemId+" interior X");
                bool top=i==9&&old.y>layout.Area.yMin+(i+.5f)*h;
                bool bottom=i==0&&old.y<layout.Area.yMin+(i+.5f)*h;
                if(top) Assert.That(pos.y,Is.InRange(old.y-.23f*h-Eps,old.y+Eps));
                else if(bottom) Assert.That(pos.y,Is.InRange(old.y-Eps,old.y+.23f*h+Eps));
                else Assert.That(pos.y,Is.EqualTo(old.y).Within(Eps),n.SystemId+" interior Y");
            }
            var lower=nodes.Where((n,j)=>!upper[j]).ToArray();
            var high=nodes.Where((n,j)=>upper[j]).ToArray();
            if(lower.Length>0&&high.Length>0)
            {
                Assert.That(high.Min(n=>n.transform.position.y)-lower.Max(n=>n.transform.position.y),
                    Is.GreaterThanOrEqualTo(h*.27f-Eps),"sector "+(i+1)+" stagger");
                Assert.That(lower.Max(n=>n.transform.position.y)-lower.Min(n=>n.transform.position.y),Is.LessThan(Eps));
                Assert.That(high.Max(n=>n.transform.position.y)-high.Min(n=>n.transform.position.y),Is.LessThan(Eps));
            }
        }
    }

    private static Bounds VisibleBounds(SpriteRenderer renderer)
    {
        Bounds full=renderer.bounds;
        Rect alpha=GalaxySystemLayout2A.VisibleSpriteRect(renderer.sprite);
        Vector3 min=new Vector3(full.center.x+alpha.xMin*full.size.x,
            full.center.y+alpha.yMin*full.size.y,full.min.z);
        Vector3 max=new Vector3(full.center.x+alpha.xMax*full.size.x,
            full.center.y+alpha.yMax*full.size.y,full.max.z);
        var result=new Bounds(); result.SetMinMax(min,max); return result;
    }

    private void AssertPlacement()
    {
        Assert.That(_nodes.Length,Is.EqualTo(51));
        var layout=Field<GalaxySystemLayout2A>(_systems,"_sf07Layout");
        Assert.That(layout,Is.Not.Null);
        Assert.That(layout.Positions.Count,Is.EqualTo(51));
        var errors=new List<string>();
        var all=new List<(string id,Rect rect)>();
        for(int i=0;i<10;i++)
        {
            float low=layout.Area.yMin+i*layout.Area.height/10f;
            float high=layout.Area.yMin+(i+1)*layout.Area.height/10f;
            var sectorBoxes=new List<Rect>();
            foreach(var config in _sectors[i].Systems)
            {
                var node=_nodes.Single(n=>n.SystemId==config.Id);
                var actual=new List<Rect>();
                foreach(var renderer in node.GetComponentsInChildren<SpriteRenderer>(false))
                {
                    if(renderer.sprite==null || !renderer.enabled) continue;
                    Bounds visual=VisibleBounds(renderer);
                    actual.Add(Rect.MinMaxRect(visual.min.x,visual.min.y,visual.max.x,visual.max.y));
                }
                var corners=new Vector3[4];
                foreach(var label in node.GetComponentsInChildren<TMP_Text>(false))
                {
                    if(string.IsNullOrEmpty(label.text)) continue;
                    label.rectTransform.GetWorldCorners(corners);
                    actual.Add(Rect.MinMaxRect(corners.Min(c=>c.x),corners.Min(c=>c.y),
                        corners.Max(c=>c.x),corners.Max(c=>c.y)));
                }
                // Validate both actual state and reserved variant envelopes.
                foreach(var box in actual.Concat(layout.VisualParts[node.SystemId]))
                {
                    if(box.yMin<low-Eps||box.yMax>high+Eps||box.xMin<layout.Area.xMin-Eps||box.xMax>layout.Area.xMax+Eps)
                        errors.Add(config.Id+" outside sector/HUD-safe area: "+box);
                }
                foreach(var box in layout.VisualParts[node.SystemId])
                {
                    foreach(var previous in all)
                        if(previous.id!=config.Id&&box.Overlaps(previous.rect))
                            errors.Add(config.Id+" overlaps "+previous.id);
                    all.Add((config.Id,box));
                    sectorBoxes.Add(box);
                }
                var main=VisibleBounds(node.LayoutMainIcon);
                if(node.LayoutTitle!=null&&!string.IsNullOrEmpty(node.LayoutTitle.text))
                {
                    node.LayoutTitle.rectTransform.GetWorldCorners(corners);
                    if(corners.Max(c=>c.y)>=main.min.y-Eps)
                        errors.Add(config.Id+" title touches artwork");
                }
            }
            if(sectorBoxes.Count>0)
            {
                if(sectorBoxes.Min(r=>r.xMin)>layout.Area.xMin+layout.Area.width*.10f)
                    errors.Add("sector "+(i+1)+" left margin");
                if(sectorBoxes.Max(r=>r.xMax)<layout.Area.xMax-layout.Area.width*.10f)
                    errors.Add("sector "+(i+1)+" right margin");
            }
        }
        errors.AddRange(layout.PlacementIssues);
        Assert.That(errors,Is.Empty,string.Join("\n",errors.Distinct()));
        string[] ids={"s01_system_frontier_point_02","s01_system_helios_gate_02",
            "s01_system_solaria_02","s01_system_new_horizon_02","s01_system_vega_reach_02"};
        var first=ids.Select(id=>layout.Positions[id]).ToArray();
        for(int i=1;i<first.Length;i++)
            Assert.That(first[i].x,Is.GreaterThan(first[i-1].x));
        Assert.That(first[0].y,Is.EqualTo(first[2].y).Within(Eps));
        Assert.That(first[0].y,Is.EqualTo(first[4].y).Within(Eps));
        Assert.That(first[1].y,Is.EqualTo(first[3].y).Within(Eps));
        Assert.That(first[1].y,Is.GreaterThan(first[0].y));
    }

    private void Fit07()
    {
        using(GalaxyMapScreenMetrics2A.OverrideForTests(Profile.Width,Profile.Height,Profile.Safe))
        {
            _camera.aspect=(float)Profile.Width/Profile.Height;
            ApplyHud();
            Assert.That(_map.FitNow(),Is.GreaterThan(0));
            _art.FitNow();
        }
    }

    private void ApplyHud()
    {
        foreach(var adapter in _hud.GetComponentsInChildren<SystemHudSafeAreaAdapter2A>(true))
            adapter.ApplySafeAreaNow();
        Canvas.ForceUpdateCanvases();
    }

    private void Build()
    {
        _root=new GameObject("SF07 system integration fixture");
        _root.SetActive(false);
        var go=new GameObject("Camera");
        go.transform.SetParent(_root.transform,false);
        go.transform.position=new Vector3(0,0,-10);
        _camera=go.AddComponent<Camera>();
        _camera.orthographic=true; _camera.enabled=false; _camera.cullingMask=1<<Layer;
        _camera.allowHDR=false; _camera.allowMSAA=false;
        _camera.clearFlags=CameraClearFlags.SolidColor;
        _target=new RenderTexture(Profile.Width,Profile.Height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
        _target.Create();
        _camera.targetTexture=_target;
        _camera.aspect=(float)Profile.Width/Profile.Height;
        Transform nodesRoot=Child("Systems"), bandsRoot=Child("Sectors"), routesRoot=Child("Routes");
        _map=_root.AddComponent<GalaxyMapViewFitter>();
        _art=_root.AddComponent<GalaxySectorVisualFitter2A>();
        _systems=_root.AddComponent<GalaxyMapSystemBuilder>();
        _routes=_root.AddComponent<GalaxyMapRoutesBuilder2A>();
        Set(_map,"mapCamera",_camera);
        Set(_map,"fitOnEnable",false);
        Set(_map,"recalculateOnResolutionChange",false);
        Set(_map,"contentRoots",new[]{nodesRoot,routesRoot});
        Set(_map,"contentPadding",0f);
        Set(_art,"mapCamera",_camera);
        Set(_art,"sectorNodesRoot",bandsRoot);
        _hud=MK005_GalaxyPanorama_PixelPlayModeTests.BuildHud(_root.transform,_camera,Profile,out var top,out var bottom);
        Set(_map,"topHudRoot",top); Set(_map,"bottomHudRoot",bottom);

        var galaxy=AssetDatabase.LoadAssetAtPath<GalaxyConfig>("Assets/_Project/Content/Configs/Galaxy/galaxyConfig_01.asset");
        Assert.That(galaxy,Is.Not.Null);
        _sectors=galaxy.Sectors.OrderBy(s=>s.Order).ToArray();
        var systemPrefab=Load("Assets/_Project/Prefabs/System/SystemNodePrefab2A.prefab");
        var sectorPrefab=Load("Assets/_Project/Prefabs/Sector/GalaxySector_Prefab_02A.prefab");
        var routePrefab=Load("Assets/_Project/Prefabs/Route/GalaxyRouteLineView_prefab.prefab").GetComponent<GalaxyRouteLineView>();
        _bands=_sectors.Select(s=>{
            var n=Object.Instantiate(sectorPrefab,bandsRoot,false).GetComponent<GalaxySectorNodeView2A>();
            n.Initialize(s,s.Order==1); return n;
        }).ToArray();
        _nodes=_sectors.SelectMany(s=>s.Systems).Select(config=>{
            var node=Object.Instantiate(systemPrefab,nodesRoot,false).GetComponent<StarSystemNodeView2A>();
            // Bind the real presentation without requiring services or player save.
            Set(node,"starSystemConfig",config);
            node.transform.position=config.MapPosition;
            var sprite=Field<SpriteRenderer>(node,"starSystemImage");
            sprite.sprite=config.Icon;
            var title=Field<TMP_Text>(node,"titleText");
            title.text=config.DisplayName;
            Field<TMP_Text>(node,"fuelText").text="999";
            Invoke(node,"ApplySorting");
            return node;
        }).ToArray();
        _legacyPositions=_nodes.ToDictionary(n=>n.SystemId,n=>n.transform.position);
        _legacyScales=_nodes.ToDictionary(n=>n.SystemId,n=>n.transform.localScale);
        Set(_systems,"systemNodes",_nodes);
        Set(_systems,"routesBuilder",_routes);
        Set(_routes,"routesRoot",routesRoot);
        Set(_routes,"routeLinePrefab",routePrefab);
        Set(_routes,"_galaxyConfig",galaxy);
        Invoke(_routes,"CacheConfigs");
        Invoke(_routes,"BuildRoutes");
        _views=Field<Dictionary<string,GalaxyRouteLineView>>(_routes,"_routeViewsByKey");
        foreach(Transform child in _root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer=Layer;
        _root.SetActive(true);
    }

    private Transform Child(string name)
    {
        var go=new GameObject(name); go.transform.SetParent(_root.transform,false); return go.transform;
    }

    private static GameObject Load(string path)
    {
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        Assert.That(asset,Is.Not.Null,path); return asset;
    }

    private static FieldInfo Info(object target,string name)
    {
        var info=target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic);
        Assert.That(info,Is.Not.Null,name); return info;
    }
    private static T Field<T>(object target,string name)=>(T)Info(target,name).GetValue(target);
    private static void Set(object target,string name,object value)=>Info(target,name).SetValue(target,value);
    private static void Invoke(object target,string name)
    {
        var method=target.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic);
        Assert.That(method,Is.Not.Null,name); method.Invoke(target,null);
    }

    [UnityTearDown]
    public IEnumerator Cleanup()
    {
        if(_camera!=null) _camera.targetTexture=null;
        if(_root!=null) Object.Destroy(_root);
        if(_target!=null){_target.Release();Object.Destroy(_target);}
        yield return null;
        yield return null;
    }
}
#endif
