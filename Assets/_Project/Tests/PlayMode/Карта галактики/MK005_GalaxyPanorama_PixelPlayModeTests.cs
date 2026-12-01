#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using UnityEngine.UI;
using TMPro;
using Object = UnityEngine.Object;

/// <summary>Native-resolution GPU regression of the real sector prefab and
/// production galaxy assets, isolated from the live scene and save state.</summary>
public sealed class MK005_GalaxyPanorama_PixelPlayModeTests
{
    private const string PrefabPath = "Assets/_Project/Prefabs/Sector/GalaxySector_Prefab_02A.prefab";
    private const string GalaxyPath = "Assets/_Project/Content/Configs/Galaxy/galaxyConfig_01.asset";
    private const string ShaderPath = "Assets/_Project/Tests/PlayMode/Карта галактики/MK005PanoramaCoverage.shader";
    private const int TestLayer = 31; // Unassigned in the checked-in TagManager.
    private const int BackgroundTolerance = 4; // RGB byte difference, not pixel count.
    private const int CoverageStep = 16;
    private static readonly string RunDirectory = Path.GetFullPath(Path.Combine(Application.dataPath,
        "..", "Logs", "MK005_Panorama_Pixels", DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff")));

    public struct Profile
    {
        public readonly int Id, Width, Height, Top, Bottom;
        public Profile(int id,int width,int height,int top,int bottom)
        { Id=id; Width=width; Height=height; Top=top; Bottom=bottom; }
        public Rect Safe => new Rect(0,Bottom,Width,Height-Top-Bottom);
        public override string ToString() => $"SF{Id:00}_{Width}x{Height}";
    }

    // Independent expected values from the sixteen checked-in .device files.
    public static readonly Profile[] Profiles = {
        new Profile(1,1440,2560,0,0), new Profile(2,1440,2960,0,0),
        new Profile(3,1440,2960,180,0), new Profile(4,720,1640,50,0),
        new Profile(5,1080,2400,75,0), new Profile(6,1080,2340,75,0),
        new Profile(7,1440,3120,100,0), new Profile(8,1440,3040,110,0),
        new Profile(9,1644,3840,0,0), new Profile(10,968,2376,70,0),
        new Profile(11,1856,2160,0,0), new Profile(12,1440,2200,0,0),
        new Profile(13,1080,2400,0,0), new Profile(14,1080,2400,72,0),
        new Profile(15,1080,2400,144,72), new Profile(16,1080,2400,0,120)
    };

    [Serializable]
    private sealed class Defect
    {
        public int count;
        public int minX=-1,minY=-1,maxX=-1,maxY=-1;
        public List<Vector2Int> samples = new();
        public void Add(int x,int y)
        {
            if (count++==0) { minX=maxX=x; minY=maxY=y; }
            else { minX=Math.Min(minX,x); minY=Math.Min(minY,y);
                maxX=Math.Max(maxX,x); maxY=Math.Max(maxY,y); }
            if (samples.Count<32) samples.Add(new Vector2Int(x,y));
        }
    }

    [Serializable]
    private sealed class Report
    {
        public string profile, coordinateOrigin="bottom-left", scenario, status;
        public int width,height,safeBottom,safeTop,checkedPixels,defectivePixels;
        public int backgroundTolerance=BackgroundTolerance;
        public List<string> titleIssues=new();
        public List<string> layoutIssues=new();
        public Defect outerHudTransparency=new();
        public float seamProbeMinY,seamProbeMaxY;
        public Defect gap=new(), overlap=new(), overflow=new(), transparency=new(), invalidMask=new();
    }

    [UnityTest]
    public IEnumerator NativePixels_NoGapsOverlapsOverflowOrTransparency(
        [ValueSource(nameof(Profiles))] Profile profile)
    {
        yield return Run(profile,false);
    }

    [UnityTest]
    public IEnumerator Detector_RejectsDeliberateGapOverlapOverflowAndTransparency()
    {
        // Asymmetric safe area detects a vertical-coordinate inversion too.
        yield return Run(Profiles[14],true);
    }

    [UnityTest]
    public IEnumerator RealHud_NoVisibleGapOrClippedTitles([ValueSource(nameof(Profiles))] Profile profile)
    {
        yield return Run(profile,false,true);
    }


    // Separate from the 53 background/seam cases: real system prefab,
    // real 51-system config, actual HUD prefabs and production fitters.
    [UnityTest]
    public IEnumerator SystemLayoutAndHudTypography_MatchSF07([ValueSource(nameof(Profiles))] Profile p)
    {
        GameObject root=null;
        RenderTexture target=null;
        yield return null;
        try
        {
            target=new RenderTexture(p.Width,p.Height,24);
            root=new GameObject("MK005 Systems and HUD QA");
            root.SetActive(false);
            var cameraObject=new GameObject("Camera");
            cameraObject.transform.SetParent(root.transform,false);
            cameraObject.transform.position=new Vector3(0,0,-10);
            var camera=cameraObject.AddComponent<Camera>();
            camera.enabled=false;
            camera.orthographic=true;
            camera.targetTexture=target;
            camera.aspect=(float)p.Width/p.Height;
            var sectorRoot=new GameObject("Sectors").transform;
            sectorRoot.SetParent(root.transform,false);
            var systemRoot=new GameObject("Systems").transform;
            systemRoot.SetParent(root.transform,false);
            var routeRoot=new GameObject("Routes").transform;
            routeRoot.SetParent(root.transform,false);
            var map=cameraObject.AddComponent<GalaxyMapViewFitter>();
            Set(map,"mapCamera",camera);
            Set(map,"fitOnEnable",false);
            Set(map,"recalculateOnResolutionChange",false);
            Set(map,"contentPadding",0f);
            Set(map,"contentRoots",new[]{systemRoot,routeRoot});
            var art=cameraObject.AddComponent<GalaxySectorVisualFitter2A>();
            Set(art,"mapCamera",camera);
            Set(art,"sectorNodesRoot",sectorRoot);
            var builder=cameraObject.AddComponent<GalaxyMapSystemBuilder>();
            var routeBuilder=cameraObject.AddComponent<GalaxyMapRoutesBuilder2A>();
            Set(builder,"routesBuilder",routeBuilder);
            var canvas=BuildHud(root.transform,camera,p,out var topHud,out var bottomHud);
            Set(map,"topHudRoot",topHud);
            Set(map,"bottomHudRoot",bottomHud);

            var sectorPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var systemPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/System/SystemNodePrefab2A.prefab");
            var routePrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Route/GalaxyRouteLineView_prefab.prefab");
            var galaxy=AssetDatabase.LoadAssetAtPath<GalaxyConfig>(GalaxyPath);
            Assert.That(sectorPrefab,Is.Not.Null);
            Assert.That(systemPrefab,Is.Not.Null);
            Assert.That(routePrefab,Is.Not.Null);
            Assert.That(galaxy,Is.Not.Null);
            var sectors=galaxy.Sectors.OrderBy(s=>s.Order).ToArray();
            Assert.That(sectors.Length,Is.EqualTo(10));
            var nodes=new List<StarSystemNodeView2A>();
            foreach(var sector in sectors)
            {
                var sectorView=Object.Instantiate(sectorPrefab,sectorRoot,false).GetComponent<GalaxySectorNodeView2A>();
                sectorView.Initialize(sector,true);
                foreach(var config in sector.Systems)
                {
                    var node=Object.Instantiate(systemPrefab,systemRoot,false).GetComponent<StarSystemNodeView2A>();
                    node.enabled=false; // no gameplay service calls in this fixture
                    Set(node,"starSystemConfig",config);
                    node.transform.position=config.MapPosition;
                    Get<SpriteRenderer>(node,"starSystemImage").sprite=config.Icon;
                    Get<SpriteRenderer>(node,"starSystemCurrentIcon").gameObject.SetActive(config.IsStartSystem);
                    Get<SpriteRenderer>(node,"warStateIcon").gameObject.SetActive(false);
                    Get<SpriteRenderer>(node,"fuelImage").gameObject.SetActive(false);
                    Get<TMP_Text>(node,"fuelText").gameObject.SetActive(false);
                    Get<TMP_Text>(node,"titleText").text=config.DisplayName;
                    nodes.Add(node);
                }
            }
            Assert.That(nodes.Count,Is.EqualTo(51));
            Set(builder,"systemNodes",nodes.ToArray());
            var original=nodes.ToDictionary(n=>n.SystemId,n=>n.transform.localScale);
            var configs=nodes.ToDictionary(n=>n.SystemId,n=>n.Config);
            var routeConfig=configs.Values.SelectMany(c=>c.Routes).First(r=>r!=null &&
                r.FromSystem!=null && r.ToSystem!=null && configs.ContainsKey(r.FromSystem.Id) &&
                configs.ContainsKey(r.ToSystem.Id));
            var route=Object.Instantiate(routePrefab,routeRoot,false).GetComponent<GalaxyRouteLineView>();
            route.Initialize(routeConfig,routeConfig.FromSystem.Id,routeConfig.ToSystem.Id,
                routeConfig.FromSystem.MapPosition,routeConfig.ToSystem.MapPosition,0f,
                GalaxyMapRouteVisualState.SelectedPath);
            var routeConfigs=Get<Dictionary<string,StarSystemConfig>>(routeBuilder,"_systemConfigsById");
            foreach(var pair in configs) routeConfigs.Add(pair.Key,pair.Value);
            Get<Dictionary<string,GalaxyRouteLineView>>(routeBuilder,"_routeViewsByKey").Add(route.RouteKey,route);

            // Representative player-facing values from the accepted SF07 view.
            var samples=new Dictionary<string,string> {
                {"SystemText","Система: Солярия"},{"HealthText","278 / 278"},
                {"ShieldText","563 / 563"},{"FuelText","0 / 479"},
                {"CargoText","125 / 159"},{"CreditsText","99 999"},{"DiamondText","10 000"},
                {"TargetSystemText","Цель: не определена"},{"RouteSystemCountText","Прыжков:"},
                {"RoutePriceText","Топливо:"},{"StatusText","Статус:"},
                {"PlanetsText","Планеты:"},{"BaseText","Станция:"}
            };
            var hudTexts=topHud.GetComponentsInChildren<TMP_Text>(true)
                .Concat(bottomHud.GetComponentsInChildren<TMP_Text>(true))
                .Where(t=>samples.ContainsKey(t.name)).ToArray();
            Assert.That(hudTexts.Length,Is.EqualTo(samples.Count));
            var baseline=hudTexts.ToDictionary(t=>t.name,t=>new Vector2(t.fontSizeMin,t.fontSizeMax));
            foreach(var text in hudTexts) text.text=samples[text.name];

            using(GalaxyMapScreenMetrics2A.OverrideForTests(p.Width,p.Height,p.Safe))
            {
                root.SetActive(true);
                foreach(var adapter in canvas.GetComponentsInChildren<SystemHudSafeAreaAdapter2A>(true))
                    adapter.ApplySafeAreaNow();
                Canvas.ForceUpdateCanvases();
                Assert.That(map.FitNow(),Is.GreaterThan(0));
                art.FitNow();
                Rect area=ExpectedContent(p);
                float bottom=camera.ViewportToWorldPoint(new Vector3(0,area.yMin/p.Height,10)).y;
                float top=camera.ViewportToWorldPoint(new Vector3(0,area.yMax/p.Height,10)).y;
                float band=(top-bottom)/10f;
                bool wide=p.Id==11||p.Id==12;
                float left=camera.ViewportToWorldPoint(new Vector3(area.xMin/p.Width,0,10)).x;
                float right=camera.ViewportToWorldPoint(new Vector3(area.xMax/p.Width,0,10)).x;
                float sourceMin=configs.Values.Min(c=>c.MapPosition.x);
                float sourceMax=configs.Values.Max(c=>c.MapPosition.x);
                var projected=nodes.ToDictionary(n=>n.SystemId,n=>n.transform.position);
                if(wide)
                {
                    Assert.That(projected.Values.Min(v=>v.x),Is.EqualTo(left+(right-left)*0.12f).Within(0.002f));
                    Assert.That(projected.Values.Max(v=>v.x),Is.EqualTo(left+(right-left)*0.88f).Within(0.002f));
                }
                float expectedScale=p.Id==7?1f:Mathf.Min(1f,(top-bottom)/
                    Mathf.Max(map.ContentBounds.size.y,map.ContentBounds.size.x*2372.34f/1440f));
                foreach(var sector in sectors)
                {
                    float min=sector.Systems.Min(c=>c.MapPosition.y);
                    float max=sector.Systems.Max(c=>c.MapPosition.y);
                    foreach(var config in sector.Systems)
                    {
                        var node=nodes.Single(n=>n.SystemId==config.Id);
                        float t=max-min>0.0001f?(config.MapPosition.y-min)/(max-min):0.5f;
                        float fraction=sector.Order==1?0.46f+0.32f*t:0.35f+0.40f*t;
                        float y=bottom+(sector.Order-1+fraction)*band;
                        float x=wide?left+(right-left)*(0.12f+0.76f*
                            (config.MapPosition.x-sourceMin)/(sourceMax-sourceMin)):config.MapPosition.x;
                        Assert.That(node.transform.position.x,Is.EqualTo(x).Within(0.002f),p+" "+config.Id);
                        Assert.That(node.transform.position.y,Is.EqualTo(y).Within(0.002f),p+" "+config.Id);
                        Assert.That(Vector3.Distance(node.transform.localScale,original[node.SystemId]*expectedScale),
                            Is.LessThan(0.00001f),p+" "+config.Id+" scale");
                        var title=Get<TMP_Text>(node,"titleText");
                        title.ForceMeshUpdate(true,true);
                        foreach(var renderer in new[]{Get<SpriteRenderer>(node,"starSystemImage") as Renderer,
                            title.GetComponent<Renderer>()})
                        {
                            var bounds=renderer.bounds;
                            var lo=camera.WorldToViewportPoint(bounds.min);
                            var hi=camera.WorldToViewportPoint(bounds.max);
                            Assert.That(lo.x*p.Width,Is.GreaterThanOrEqualTo(area.xMin-1f),p+" "+config.Id+" left");
                            Assert.That(hi.x*p.Width,Is.LessThanOrEqualTo(area.xMax+1f),p+" "+config.Id+" right");
                            Assert.That(lo.y*p.Height,Is.GreaterThanOrEqualTo(area.yMin-1f),p+" "+config.Id+" bottom HUD");
                            Assert.That(hi.y*p.Height,Is.LessThanOrEqualTo(area.yMax+1f),p+" "+config.Id+" top HUD");
                        }
                    }
                }
                Assert.That(Vector2.Distance(Get<Vector2>(route,"_fromPosition"),projected[route.FromSystemId]),Is.LessThan(0.002f));
                Assert.That(Vector2.Distance(Get<Vector2>(route,"_toPosition"),projected[route.ToSystemId]),Is.LessThan(0.002f));
                Assert.That(Get<GalaxyMapRouteVisualState>(route,"_visualState"),Is.EqualTo(GalaxyMapRouteVisualState.SelectedPath));

                float fontFactor=Mathf.Min(1f,Mathf.Sqrt((float)p.Width*3120f/(p.Height*1440f)));
                foreach(var text in hudTexts)
                {
                    Assert.That(text.fontSizeMin,Is.EqualTo(baseline[text.name].x*fontFactor).Within(0.01f),p+" "+text.name);
                    Assert.That(text.fontSizeMax,Is.EqualTo(baseline[text.name].y*fontFactor).Within(0.01f),p+" "+text.name);
                    text.ForceMeshUpdate(true,true);
                    Assert.That(text.isTextOverflowing,Is.False,p+" "+text.name+" clipped: "+text.text);
                }

                // Repeated fit must neither compound scaling nor move the nodes.
                map.FitNow();
                foreach(var node in nodes)
                {
                    Assert.That(node.transform.position,Is.EqualTo(node.Config.MapPosition));
                    Assert.That(node.transform.localScale,Is.EqualTo(original[node.SystemId]));
                }
                art.FitNow();
                foreach(var node in nodes)
                    Assert.That(Vector3.Distance(node.transform.position,projected[node.SystemId]),Is.LessThan(0.002f));
            }

            // Unsupported display retains the original map positions/scales.
            using(GalaxyMapScreenMetrics2A.OverrideForTests(1000,2000,new Rect(0,0,1000,2000)))
            {
                camera.aspect=0.5f;
                map.FitNow();
                art.FitNow();
                foreach(var node in nodes)
                {
                    Assert.That(node.transform.position,Is.EqualTo(node.Config.MapPosition));
                    Assert.That(node.transform.localScale,Is.EqualTo(original[node.SystemId]));
                }
            }
        }
        finally
        {
            if(root!=null) Object.Destroy(root);
            if(target!=null) { target.Release(); Object.Destroy(target); }
        }
        yield return null;
    }

    private static T Get<T>(object target,string field)
    {
        var info=target.GetType().GetField(field,BindingFlags.Instance|BindingFlags.NonPublic);
        Assert.That(info,Is.Not.Null,field);
        return (T)info.GetValue(target);
    }

    private static IEnumerator Run(Profile p,bool inject,bool withHud=false)
    {
        Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null),
            "Pixel QA requires a graphics device; do not use -nographics.");
        Assert.That(SystemInfo.maxTextureSize, Is.GreaterThanOrEqualTo(Math.Max(p.Width,p.Height)));
        var sourcePipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        Assert.That(sourcePipeline, Is.Not.Null,"URP must be active.");

        var previousPipeline=QualitySettings.renderPipeline;
        UniversalRenderPipelineAsset pipeline=null;
        GameObject root=null;
        RenderTexture target=null;
        Texture2D readback=null;
        Material coverage=null;
        Camera camera=null;
        var previousActive=RenderTexture.active;
        var name=p+(inject ? "_INJECTED" : withHud ? "_HUD" : "");
        var directory=Path.Combine(RunDirectory,name);
        Directory.CreateDirectory(directory);
        try
        {
            // Clone only for the test. Quality presets remain untouched on disk.
            // A 1:1 target with no MSAA is necessary for exact pixel occupancy.
            pipeline=Object.Instantiate(sourcePipeline);
            pipeline.renderScale=1f;
            pipeline.msaaSampleCount=1;
            QualitySettings.renderPipeline=pipeline;
            yield return null;

            target=new RenderTexture(p.Width,p.Height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear)
            { antiAliasing=1, useMipMap=false, autoGenerateMips=false, filterMode=FilterMode.Point };
            Assert.That(target.Create(),Is.True,"Cannot create native-resolution target.");
            readback=new Texture2D(p.Width,p.Height,TextureFormat.RGBA32,false,true);

            root=new GameObject("MK005 Pixel QA");
            root.SetActive(false);
            var cameraObject=new GameObject("Pixel QA Camera");
            cameraObject.transform.SetParent(root.transform,false);
            cameraObject.transform.position=new Vector3(0,0,-10);
            camera=cameraObject.AddComponent<Camera>();
            camera.enabled=false;
            camera.orthographic=true;
            camera.targetTexture=target;
            camera.aspect=(float)p.Width/p.Height;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=Color.black;
            camera.cullingMask=1<<TestLayer;
            camera.allowHDR=false;
            camera.allowMSAA=false;
            camera.allowDynamicResolution=false;
            var extra=camera.GetUniversalAdditionalCameraData();
            extra.renderPostProcessing=false;
            extra.antialiasing=AntialiasingMode.None;
            extra.renderShadows=false;

            var nodesRoot=new GameObject("Sectors").transform;
            nodesRoot.SetParent(root.transform,false);
            var map=cameraObject.AddComponent<GalaxyMapViewFitter>();
            Set(map,"mapCamera",camera);
            Set(map,"fitOnEnable",false);
            Set(map,"recalculateOnResolutionChange",false);
            var art=cameraObject.AddComponent<GalaxySectorVisualFitter2A>();
            Set(art,"mapCamera",camera);
            Set(art,"sectorNodesRoot",nodesRoot);

            Canvas hudCanvas=null;
            RectTransform topHud=null, bottomHud=null;
            MapCameraController2A cameraController=null;
            if(withHud)
            {
                // The scene puts the camera controller on MainCamera, while the
                // two fitters live together on GalaxyMapRoot. Exercise the same
                // relationship; disable user input, explicitly test its clamp.
                cameraController=cameraObject.AddComponent<MapCameraController2A>();
                cameraController.enabled=false;
                hudCanvas=BuildHud(root.transform,camera,p,out topHud,out bottomHud);
                Set(map,"topHudRoot",topHud);
                Set(map,"bottomHudRoot",bottomHud);
            }
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var galaxy=AssetDatabase.LoadAssetAtPath<GalaxyConfig>(GalaxyPath);
            Assert.That(prefab,Is.Not.Null);
            Assert.That(galaxy,Is.Not.Null);
            var configs=galaxy.Sectors.OrderBy(c=>c.Order).ToArray();
            Assert.That(configs.Length,Is.EqualTo(10));
            var nodes=new GalaxySectorNodeView2A[10];
            for(int i=0;i<10;i++)
            {
                Assert.That(configs[i].Order,Is.EqualTo(i+1));
                var instance=Object.Instantiate(prefab,nodesRoot,false);
                var node=instance.GetComponent<GalaxySectorNodeView2A>();
                Assert.That(node,Is.Not.Null);
                node.Initialize(configs[i],i<2);
                nodes[i]=node;
            }
            root.SetActive(true);
            Rect expectedContent=p.Safe, expectedArt=p.Safe;
            var layoutIssues=new List<string>();
            float seamProbeMinY=p.Safe.yMin, seamProbeMaxY=p.Safe.yMax;
            using(GalaxyMapScreenMetrics2A.OverrideForTests(p.Width,p.Height,p.Safe))
            {
                Assert.That(GalaxySectorVisualFitter2A.GetPanoramaProfile(p.Safe,p.Width,p.Height),Is.EqualTo(p.Id));
                if(withHud)
                {
                    foreach(var adapter in hudCanvas.GetComponentsInChildren<SystemHudSafeAreaAdapter2A>(true))
                        adapter.ApplySafeAreaNow();
                    Canvas.ForceUpdateCanvases();
                }
                Assert.That(map.FitNow(),Is.GreaterThan(0));
                art.FitNow();
                if(withHud)
                {
                    Vector3 center=camera.transform.position;
                    typeof(MapCameraController2A).GetMethod("ClampCameraPosition",BindingFlags.Instance|BindingFlags.NonPublic)
                        .Invoke(cameraController,null);
                    Assert.That(Vector3.Distance(camera.transform.position,center),Is.LessThan(0.0001f),"Camera clamp moved fitted overview");
                    Canvas.ForceUpdateCanvases();
                    expectedContent=ExpectedContent(p);
                    float hudHeight=220f*Mathf.Sqrt(p.Width/1080f*p.Height/1920f);
                    expectedArt=Rect.MinMaxRect(expectedContent.xMin,
                        Mathf.Max(0f,expectedContent.yMin-hudHeight*0.20f),
                        expectedContent.xMax,Mathf.Min(p.Height,expectedContent.yMax+hudHeight*0.20f));
                    // Probe the inner half of each HUD panel, adjacent to the
                    // panorama. The outer half contains deliberate frame alpha
                    // and is not part of the HUD/panorama seam.
                    seamProbeMinY=Mathf.Max(0f,expectedContent.yMin-hudHeight*0.5f);
                    seamProbeMaxY=Mathf.Min(p.Height,expectedContent.yMax+hudHeight*0.5f);
                    Rect actual=map.GetUsableScreenRectForSectorArtwork();
                    TestContext.WriteLine($"Expected HUD area: {expectedContent}; actual: {actual}");
                    if(Mathf.Abs(actual.xMin-expectedContent.xMin)>1f ||
                        Mathf.Abs(actual.xMax-expectedContent.xMax)>1f ||
                        Mathf.Abs(actual.yMin-expectedContent.yMin)>1f ||
                        Mathf.Abs(actual.yMax-expectedContent.yMax)>1f)
                        layoutIssues.Add($"Expected HUD area: {expectedContent}; actual: {actual}");
                }
                Assert.That(GalaxySectorNodeView2A.TryTogglePanorama(nodesRoot),Is.True);
            }

            // Do not assume correct coverage to start with. Missing/disabled
            // renderers are left as-is and diagnosed by the pixel pass.
            var renderers=nodes.Select(n=>n.SectorImageRenderer).ToArray();
            Assert.That(renderers.All(r=>r!=null),Is.True,"Prefab renderer binding missing.");
            foreach(Transform child in root.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer=TestLayer;

            if(inject)
            {
                renderers[0].transform.position-=Vector3.up*renderers[0].bounds.size.y*0.25f;
                renderers[2].transform.position+=Vector3.up*renderers[2].bounds.size.y*0.25f;
                renderers[5].gameObject.SetActive(false);
                renderers[7].color=new Color(1,1,1,0.25f);
            }

            // Do not yield with simulated HUD metrics reverted: the real adapters
            // would reapply the host Game View on their next Update.
            if(!withHud) yield return null;
            Canvas.ForceUpdateCanvases();
            Capture(camera,target,readback,Color.black);
            // Convert linear RGB to display-space for the human PNG only.
            SavePreview(readback,directory,"panorama.png");

            Color32[] hudBlack=null,hudWhite=null;
            var titleIssues=new List<string>();
            if(withHud)
            {
                // Independent rendered HUD mask (actual prefab textures, not
                // RectTransform alone). A title must also stay in its nominal slot.
                foreach(var node in nodes)
                {
                    var title=node.GetComponentInChildren<TMP_Text>(true);
                    Assert.That(title,Is.Not.Null);
                    var plate=title.transform.Find("SectorTitlePlate");
                    Assert.That(plate,Is.Not.Null);
                    Bounds bounds=plate.GetComponent<SpriteRenderer>().bounds;
                    Vector3 lo=camera.WorldToViewportPoint(bounds.min),hi=camera.WorldToViewportPoint(bounds.max);
                    int slot=node.PanoramaOrder-1;
                    float slotHeight=expectedContent.height/10f;
                    float low=expectedContent.yMin+slot*slotHeight;
                    float high=low+slotHeight;
                    if(lo.y*p.Height<low-1f || hi.y*p.Height>high+1f ||
                        lo.x*p.Width<expectedContent.xMin-1f || hi.x*p.Width>expectedContent.xMax+1f)
                        titleIssues.Add($"{title.text}: plate [{lo.y*p.Height:F2}, {hi.y*p.Height:F2}], slot [{low:F2}, {high:F2}]");
                    node.gameObject.SetActive(false);
                }
                Capture(camera,target,readback,Color.black); hudBlack=readback.GetPixels32();
                Capture(camera,target,readback,Color.white); hudWhite=readback.GetPixels32();
                foreach(var node in nodes) node.gameObject.SetActive(true);
                hudCanvas.gameObject.SetActive(false);
            }

            // Titles must not hide a missing picture. Remove them for diagnostics.
            foreach(var title in root.GetComponentsInChildren<TMP_Text>(true))
                title.gameObject.SetActive(false);

            Capture(camera,target,readback,Color.black);
            Color32[] black=readback.GetPixels32();
            Capture(camera,target,readback,Color.white);
            Color32[] white=readback.GetPixels32();

            // Independent geometry coverage pass: actual sprite meshes and camera,
            // additive red intensity = number of rendered layers. Unlike a normal
            // screenshot, this reveals overlaps even when the upper layer is opaque.
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            Assert.That(shader,Is.Not.Null);
            Assert.That(shader.isSupported,Is.True,"Coverage shader not supported.");
            coverage=new Material(shader);
            foreach(var renderer in renderers) renderer.sharedMaterial=coverage;
            Capture(camera,target,readback,Color.black);
            Color32[] occupancy=readback.GetPixels32();

            var report=new Report { profile=p.ToString(), scenario=inject?"intentional defects":withHud?"real HUD prefabs and overview camera":"all ten sectors visible",
                width=p.Width,height=p.Height,safeBottom=p.Bottom,safeTop=p.Top,checkedPixels=p.Width*p.Height };
            var diagnostic=new Color32[occupancy.Length];
            for(int y=0;y<p.Height;y++)
            for(int x=0;x<p.Width;x++)
            {
                int i=y*p.Width+x;
                bool inside=withHud
                    ? y+0.5f>=expectedArt.yMin && y+0.5f<expectedArt.yMax
                    : y>=p.Bottom && y<p.Height-p.Top;
                Color32 pixel=occupancy[i];
                int count=Mathf.RoundToInt(pixel.r/(float)CoverageStep);
                bool badMask=Math.Abs(pixel.r-count*CoverageStep)>2 || pixel.g>2 || pixel.b>2;
                bool gap=inside && count==0;
                bool outerHudAlpha=false;
                if(withHud && !inside && count==0 && x>=p.Width/10 && x<p.Width-p.Width/10)
                {
                    float sampleY=y+0.5f;
                    bool nearSeam=sampleY>=seamProbeMinY && sampleY<seamProbeMaxY;
                    // Retain the previous, excessively broad diagnostic probe
                    // as non-blocking evidence of exterior frame transparency.
                    // It may reach the physical screen edge on tall displays.
                    bool legacyProbe=(sampleY>=expectedArt.yMin-expectedContent.height/10f && sampleY<expectedArt.yMin)
                        || (sampleY>=expectedArt.yMax && sampleY<expectedArt.yMax+expectedContent.height/10f);
                    if(nearSeam || legacyProbe)
                    {
                        int delta=Math.Max(Math.Abs(hudWhite[i].r-hudBlack[i].r),Math.Max(
                            Math.Abs(hudWhite[i].g-hudBlack[i].g),Math.Abs(hudWhite[i].b-hudBlack[i].b)));
                        gap=nearSeam && delta>BackgroundTolerance;
                        outerHudAlpha=!nearSeam && delta>BackgroundTolerance;
                        if(outerHudAlpha) report.outerHudTransparency.Add(x,y);
                    }
                }
                bool overlap=count>1;
                bool overflow=!inside && count>0;
                int contrast=Math.Max(Math.Abs(white[i].r-black[i].r),
                    Math.Max(Math.Abs(white[i].g-black[i].g),Math.Abs(white[i].b-black[i].b)));
                bool transparent=inside && count>0 && contrast>BackgroundTolerance;
                if(badMask) report.invalidMask.Add(x,y);
                if(gap) report.gap.Add(x,y);
                if(overlap) report.overlap.Add(x,y);
                if(overflow) report.overflow.Add(x,y);
                if(transparent) report.transparency.Add(x,y);
                bool bad=badMask||gap||overlap||overflow||transparent;
                if(bad) report.defectivePixels++;
                diagnostic[i]=bad?new Color32(255,0,0,255):
                    outerHudAlpha?new Color32(230,160,40,255):
                    inside?new Color32(24,105,63,255):new Color32(12,20,30,255);
            }

            readback.SetPixels32(diagnostic);
            readback.Apply(false,false);
            File.WriteAllBytes(Path.Combine(directory,"defects.png"),readback.EncodeToPNG());
            report.titleIssues=titleIssues;
            report.layoutIssues=layoutIssues;
            report.seamProbeMinY=seamProbeMinY;
            report.seamProbeMaxY=seamProbeMaxY;
            report.status=inject
                ? (report.gap.count>0 && report.overlap.count>0 && report.overflow.count>0
                    && report.transparency.count>0 && report.invalidMask.count==0 ? "DETECTOR_PASSED":"DETECTOR_FAILED")
                : (report.defectivePixels==0 && titleIssues.Count==0 && layoutIssues.Count==0?"PASSED":"FAILED");
            File.WriteAllText(Path.Combine(directory,"report.json"),JsonUtility.ToJson(report,true));
            TestContext.WriteLine(directory+" | "+report.status+" | defect pixels: "+report.defectivePixels+
                $" (gap={report.gap.count}, overlap={report.overlap.count}, overflow={report.overflow.count}, transparency={report.transparency.count}, invalidMask={report.invalidMask.count}, outerHudTransparency={report.outerHudTransparency.count})");
            if(inject)
                Assert.That(report.status,Is.EqualTo("DETECTOR_PASSED"),directory);
            else
            {
                Assert.That(report.defectivePixels,Is.Zero,
                    $"SF{p.Id:00}: gap={report.gap.count}, overlap={report.overlap.count}, overflow={report.overflow.count}, transparency={report.transparency.count}, invalidMask={report.invalidMask.count}. {directory}");
                Assert.That(titleIssues,Is.Empty,string.Join("\n",titleIssues)+"\n"+directory);
                Assert.That(layoutIssues,Is.Empty,string.Join("\n",layoutIssues)+"\n"+directory);
            }
            LogAssert.NoUnexpectedReceived();
        }
        finally
        {
            if(camera!=null) camera.targetTexture=null;
            RenderTexture.active=previousActive;
            if(root!=null) Object.Destroy(root);
            if(coverage!=null) Object.Destroy(coverage);
            if(readback!=null) Object.Destroy(readback);
            if(target!=null) { target.Release(); Object.Destroy(target); }
            QualitySettings.renderPipeline=previousPipeline;
            if(pipeline!=null) Object.Destroy(pipeline);
        }
        yield return null;
    }

    private static Rect ExpectedContent(Profile p)
    {
        // Independent oracle from the checked-in scene: both panels are 220
        // reference units, CanvasScaler match=0.5. Only reviewed sides apply
        // the safe-area anchors. No projection through the fitted camera.
        float scale=Mathf.Sqrt(p.Width/1080f*p.Height/1920f);
        bool safeTop=p.Id==3||p.Id==4||p.Id==5||p.Id==6||p.Id==7||
            p.Id==8||p.Id==10||p.Id==14||p.Id==15;
        bool safeBottom=p.Id==15||p.Id==16;
        float bottomEdge=(safeBottom?p.Bottom:0)+220f*scale;
        float topEdge=p.Height-(safeTop?p.Top:0)-220f*scale;
        return Rect.MinMaxRect(p.Safe.xMin,Mathf.Max(p.Safe.yMin,bottomEdge),
            p.Safe.xMax,Mathf.Min(p.Safe.yMax,topEdge));
    }

    private static Canvas BuildHud(Transform parent,Camera camera,Profile p,out RectTransform top,out RectTransform bottom)
    {
        var go=new GameObject("Galaxy HUD QA",typeof(RectTransform),typeof(Canvas));
        go.transform.SetParent(parent,false);
        var canvas=go.GetComponent<Canvas>();
        canvas.renderMode=RenderMode.ScreenSpaceCamera;
        canvas.worldCamera=camera;
        canvas.planeDistance=1f;
        canvas.sortingOrder=100;
        // Same 1080x1920, match=0.5 as the GalaxyScene CanvasScaler.
        canvas.scaleFactor=Mathf.Sqrt(p.Width/1080f*p.Height/1920f);
        top=BuildHudSide(go.transform,true);
        bottom=BuildHudSide(go.transform,false);
        return canvas;
    }

    private static RectTransform BuildHudSide(Transform parent,bool top)
    {
        var safe=new GameObject(top?"SafeAreaRoot_TopHud":"SafeAreaRoot_BottomHud",typeof(RectTransform));
        safe.transform.SetParent(parent,false);
        var safeRect=(RectTransform)safe.transform;
        safeRect.anchorMin=Vector2.zero; safeRect.anchorMax=Vector2.one;
        safeRect.offsetMin=safeRect.offsetMax=Vector2.zero;
        string name=top?"PF_HudTopRoot":"PF_GalaxyHudBottomRoot";
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Hud/"+name+".prefab");
        Assert.That(prefab,Is.Not.Null);
        var instance=Object.Instantiate(prefab,safe.transform,false);
        instance.name=name;
        // Layout/graphics are real; gameplay services are intentionally absent.
        foreach(var behaviour in instance.GetComponentsInChildren<MonoBehaviour>(true))
            if(behaviour.GetType().Assembly==typeof(GalaxyMapViewFitter).Assembly) behaviour.enabled=false;
        var rect=(RectTransform)instance.transform;
        float edge=top?1f:0f;
        rect.anchorMin=new Vector2(0,edge); rect.anchorMax=new Vector2(1,edge);
        rect.pivot=new Vector2(0.5f,edge);
        rect.sizeDelta=new Vector2(0,220); rect.anchoredPosition=Vector2.zero;
        var adapter=safe.AddComponent<SystemHudSafeAreaAdapter2A>();
        Set(adapter,"useGalaxyReferenceTypography",true);
        Sprite tall=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/HUD/hud_top_panel_02_sf03_tall.png");
        Sprite medium=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/HUD/hud_top_panel_02_sf04_tall.png");
        Assert.That(tall,Is.Not.Null); Assert.That(medium,Is.Not.Null);
        if(top)
        {
            Set(adapter,"reviewedTopProfilesOnly",true);
            Set(adapter,"sf03TallTopArtwork",tall); Set(adapter,"sf04TallTopArtwork",medium);
        }
        else
        {
            Set(adapter,"reviewedBottomProfilesOnly",true);
            Set(adapter,"sf15BottomArtwork",medium); Set(adapter,"sf16BottomArtwork",tall);
        }
        return rect;
    }

    private static void Capture(Camera camera,RenderTexture target,Texture2D readback,Color background)
    {
        camera.backgroundColor=background;
        var request=new UniversalRenderPipeline.SingleCameraRequest { destination=target };
        Assert.That(RenderPipeline.SupportsRenderRequest(camera,request),Is.True,
            "The active URP does not support a single-camera render request.");
        RenderPipeline.SubmitRenderRequest(camera,request);
        var old=RenderTexture.active;
        try
        {
            RenderTexture.active=target;
            readback.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);
            readback.Apply(false,false);
        }
        finally { RenderTexture.active=old; }
    }

    private static void SavePreview(Texture2D readback,string directory,string filename)
    {
        var pixels=readback.GetPixels32();
        // PNG encoding does not convert linear render-target RGB to sRGB.
        for(int i=0;i<pixels.Length;i++)
        {
            Color32 c=pixels[i];
            pixels[i]=new Color32(ToSrgb(c.r),ToSrgb(c.g),ToSrgb(c.b),255);
        }
        readback.SetPixels32(pixels);
        readback.Apply(false,false);
        File.WriteAllBytes(Path.Combine(directory,filename),readback.EncodeToPNG());
    }

    private static byte ToSrgb(byte v) => QualitySettings.activeColorSpace==ColorSpace.Linear
        ? (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.LinearToGammaSpace(v/255f)*255),0,255) : v;

    private static void Set(object target,string field,object value)
    {
        var info=target.GetType().GetField(field,BindingFlags.Instance|BindingFlags.NonPublic);
        Assert.That(info,Is.Not.Null,field);
        info.SetValue(target,value);
    }
}
#endif
