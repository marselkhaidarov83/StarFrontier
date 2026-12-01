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
using TMPro;
using Object = UnityEngine.Object;

/// <summary>Native-resolution GPU regression of the real sector prefab and
/// production galaxy assets, isolated from the live scene and save state.</summary>
public sealed class MK005_GalaxyPanorama_PixelPlayModeTests
{
    private const string PrefabPath = "Assets/_Project/Prefabs/Sector/GalaxySector_Prefab_02A.prefab";
    private const string GalaxyPath = "Assets/_Project/Content/Configs/Galaxy/galaxyConfig_01.asset";
    private const string ShaderPath = "Assets/_Project/Tests/PlayMode/MK005PanoramaCoverage.shader";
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

    private static IEnumerator Run(Profile p,bool inject)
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
        var name=p+(inject ? "_INJECTED" : "");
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
            using(GalaxyMapScreenMetrics2A.OverrideForTests(p.Width,p.Height,p.Safe))
            {
                Assert.That(GalaxySectorVisualFitter2A.GetPanoramaProfile(p.Safe,p.Width,p.Height),Is.EqualTo(p.Id));
                Assert.That(map.FitNow(),Is.GreaterThan(0));
                art.FitNow();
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

            yield return null; // let SpriteRenderer/TMP finish their runtime updates
            Capture(camera,target,readback,Color.black);
            // Convert linear RGB to display-space for the human PNG only.
            SavePreview(readback,directory,"panorama.png");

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

            var report=new Report { profile=p.ToString(), scenario=inject?"intentional defects":"all ten sectors visible",
                width=p.Width,height=p.Height,safeBottom=p.Bottom,safeTop=p.Top,checkedPixels=p.Width*p.Height };
            var diagnostic=new Color32[occupancy.Length];
            for(int y=0;y<p.Height;y++)
            for(int x=0;x<p.Width;x++)
            {
                int i=y*p.Width+x;
                bool inside=y>=p.Bottom && y<p.Height-p.Top;
                Color32 pixel=occupancy[i];
                int count=Mathf.RoundToInt(pixel.r/(float)CoverageStep);
                bool badMask=Math.Abs(pixel.r-count*CoverageStep)>2 || pixel.g>2 || pixel.b>2;
                bool gap=inside && count==0;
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
                    inside?new Color32(24,105,63,255):new Color32(12,20,30,255);
            }

            readback.SetPixels32(diagnostic);
            readback.Apply(false,false);
            File.WriteAllBytes(Path.Combine(directory,"defects.png"),readback.EncodeToPNG());
            report.status=inject
                ? (report.gap.count>0 && report.overlap.count>0 && report.overflow.count>0
                    && report.transparency.count>0 && report.invalidMask.count==0 ? "DETECTOR_PASSED":"DETECTOR_FAILED")
                : (report.defectivePixels==0?"PASSED":"FAILED");
            File.WriteAllText(Path.Combine(directory,"report.json"),JsonUtility.ToJson(report,true));
            TestContext.WriteLine(directory+" | "+report.status+" | defect pixels: "+report.defectivePixels+
                $" (gap={report.gap.count}, overlap={report.overlap.count}, overflow={report.overflow.count}, transparency={report.transparency.count}, invalidMask={report.invalidMask.count})");
            if(inject)
                Assert.That(report.status,Is.EqualTo("DETECTOR_PASSED"),directory);
            else
                Assert.That(report.defectivePixels,Is.Zero,
                    $"SF{p.Id:00}: gap={report.gap.count}, overlap={report.overlap.count}, overflow={report.overflow.count}, transparency={report.transparency.count}, invalidMask={report.invalidMask.count}. {directory}");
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
