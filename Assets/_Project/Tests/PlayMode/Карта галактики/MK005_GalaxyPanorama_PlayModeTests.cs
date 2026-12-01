using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

/// <summary>Runtime integration fixture: actual galaxy components and Resources,
/// isolated from Bootstrapper, saves and live player data.</summary>
public sealed class MK005_GalaxyPanorama_PlayModeTests
{
    private GameObject _root;
    private Transform _nodesRoot;
    private Camera _camera;
    private GalaxyMapViewFitter _map;
    private GalaxySectorVisualFitter2A _art;
    private GalaxyMapBackgroundClickHandler _background;
    private readonly List<Object> _owned = new();
    private readonly GalaxySectorNodeView2A[] _nodes = new GalaxySectorNodeView2A[10];
    private readonly TMP_Text[] _titles = new TMP_Text[10];
    private readonly Vector3[] _nodePositions = new Vector3[10];
    private Sprite _legacy;
    private const float Epsilon = 0.002f;

    // Expected data copied from the 16 checked-in .device profiles, not derived
    // from GetPanoramaProfile or its private matcher.
    [TestCase(1,1440,2560,0,0)]
    [TestCase(2,1440,2960,0,0)]
    [TestCase(3,1440,2960,180,0)]
    [TestCase(4,720,1640,50,0)]
    [TestCase(5,1080,2400,75,0)]
    [TestCase(6,1080,2340,75,0)]
    [TestCase(7,1440,3120,100,0)]
    [TestCase(8,1440,3040,110,0)]
    [TestCase(9,1644,3840,0,0)]
    [TestCase(10,968,2376,70,0)]
    [TestCase(11,1856,2160,0,0)]
    [TestCase(12,1440,2200,0,0)]
    [TestCase(13,1080,2400,0,0)]
    [TestCase(14,1080,2400,72,0)]
    [TestCase(15,1080,2400,144,72)]
    [TestCase(16,1080,2400,0,120)]
    public void Profile_FitsTenBandsAndPreservesRuntimeState(int profile, int width, int height, int top, int bottom)
    {
        BuildFixture();
        Rect safe = new Rect(0, bottom, width, height - top - bottom);
        using (GalaxyMapScreenMetrics2A.OverrideForTests(width,height,safe))
        {
            _camera.aspect = (float)width / height;
            Assert.That(GalaxySectorVisualFitter2A.GetPanoramaProfile(safe,width,height), Is.EqualTo(profile));
            Assert.That(_map.GetUsableScreenRectForSectorArtwork(), Is.EqualTo(safe));
            Assert.That(_map.FitNow(), Is.GreaterThan(0));
            _art.FitNow();

            // Two open sectors are hidden; eight closed sectors are opaque.
            for (int i=0;i<10;i++)
            {
                Assert.That(_nodes[i].PanoramaEnabled, Is.True, $"SF{profile:00} sector {i+1}");
                Assert.That(_nodes[i].SectorImageRenderer.gameObject.activeSelf, Is.EqualTo(i>=2));
                Assert.That(_titles[i].gameObject.activeSelf, Is.EqualTo(i>=2));
            }

            Assert.That(GalaxySectorNodeView2A.TryTogglePanorama(_nodesRoot), Is.True);
            Vector3 first = _camera.ViewportToWorldPoint(new Vector3(0,safe.yMin/height,10));
            Vector3 last = _camera.ViewportToWorldPoint(new Vector3(1,safe.yMax/height,10));
            float bandHeight = (last.y-first.y)/10;
            var master = Resources.Load<Texture2D>("GalaxyPanorama/master");
            if (profile != 7) Assert.That(master, Is.Not.Null);
            var sprites = new Sprite[10];
            for (int i=0;i<10;i++)
            {
                var renderer = _nodes[i].SectorImageRenderer;
                Assert.That(renderer.gameObject.activeInHierarchy, Is.True);
                Assert.That(renderer.color, Is.EqualTo(Color.white));
                Assert.That(renderer.sprite, Is.Not.Null);
                Assert.That(renderer.bounds.min.x, Is.EqualTo(first.x).Within(Epsilon));
                Assert.That(renderer.bounds.max.x, Is.EqualTo(last.x).Within(Epsilon));
                Assert.That(renderer.bounds.min.y, Is.EqualTo(first.y+i*bandHeight).Within(Epsilon));
                Assert.That(renderer.bounds.max.y, Is.EqualTo(first.y+(i+1)*bandHeight).Within(Epsilon));
                Assert.That(_nodes[i].transform.position, Is.EqualTo(_nodePositions[i]));
                Assert.That(_titles[i].color, Is.EqualTo(i<2 ? Color.white : new Color(1f,0.6f,0.15f,1f)));
                Assert.That(_titles[i].transform.position.x, Is.EqualTo(renderer.bounds.center.x).Within(Epsilon));
                Assert.That(_titles[i].transform.position.y, Is.EqualTo(renderer.bounds.center.y).Within(Epsilon));
                var plate = _titles[i].transform.Find("SectorTitlePlate");
                Assert.That(plate, Is.Not.Null);
                Assert.That(plate.gameObject.activeSelf, Is.True);
                Assert.That(plate.GetComponent<SpriteRenderer>().sortingOrder, Is.GreaterThan(renderer.sortingOrder));
                Assert.That(_titles[i].GetComponent<Renderer>().sortingOrder, Is.GreaterThan(plate.GetComponent<SpriteRenderer>().sortingOrder));
                var colliders = renderer.GetComponents<BoxCollider2D>();
                Assert.That(colliders.Length, Is.EqualTo(1));
                Assert.That(colliders[0].enabled && colliders[0].isTrigger, Is.True);
                Assert.That(colliders[0].size.x, Is.EqualTo(renderer.sprite.bounds.size.x).Within(Epsilon));
                Assert.That(colliders[0].size.y, Is.EqualTo(renderer.sprite.bounds.size.y).Within(Epsilon));
                sprites[i] = renderer.sprite;

                if (profile == 7)
                    Assert.That(sprites[i], Is.SameAs(Resources.Load<Sprite>($"SF07GalaxyPanorama/sector_{i+1:00}")));
                else
                {
                    Assert.That(sprites[i].texture, Is.SameAs(master));
                    Rect crop = sprites[i].rect;
                    Assert.That(crop.width, Is.GreaterThan(0));
                    Assert.That(crop.height, Is.GreaterThan(0));
                    if (i>0)
                    {
                        Rect previous = sprites[i-1].rect;
                        Assert.That(crop.x, Is.EqualTo(previous.x));
                        Assert.That(crop.size, Is.EqualTo(previous.size));
                        Assert.That(crop.yMin, Is.EqualTo(previous.yMax));
                    }
                }
            }

            // Refit must neither drift nor allocate duplicate colliders/plates.
            _art.FitNow();
            for (int i=0;i<10;i++)
            {
                var renderer = _nodes[i].SectorImageRenderer;
                Assert.That(renderer.sprite, Is.SameAs(sprites[i]));
                Assert.That(renderer.bounds.min.y, Is.EqualTo(first.y+i*bandHeight).Within(Epsilon));
                Assert.That(renderer.GetComponents<BoxCollider2D>().Length, Is.EqualTo(1));
                Assert.That(_titles[i].transform.childCount, Is.EqualTo(1));
            }
            Assert.That(GalaxySectorNodeView2A.TryTogglePanorama(_nodesRoot), Is.True);
            Assert.That(_nodes[0].SectorImageRenderer.gameObject.activeSelf, Is.False);
            Assert.That(_nodes[0].SectorImageRenderer.GetComponent<BoxCollider2D>().enabled, Is.False);
            Assert.That(_nodes[9].SectorImageRenderer.gameObject.activeSelf, Is.True);
        }
    }

    [Test]
    public void SupportedToUnsupportedAndBack_RestoresLegacyWithoutDuplicates()
    {
        BuildFixture();
        Fit(1080,2400,new Rect(0,0,1080,2400));
        Assert.That(_nodes[9].PanoramaEnabled, Is.True);
        Fit(1000,2000,new Rect(0,0,1000,2000));
        Assert.That(GalaxySectorVisualFitter2A.GetPanoramaProfile(new Rect(0,0,1000,2000),1000,2000), Is.Zero);
        for (int i=0;i<10;i++)
        {
            var renderer = _nodes[i].SectorImageRenderer;
            Assert.That(_nodes[i].PanoramaEnabled, Is.False);
            Assert.That(renderer.sprite, Is.SameAs(_legacy));
            Assert.That(renderer.gameObject.activeSelf, Is.EqualTo(i>=2));
            Assert.That(renderer.GetComponent<BoxCollider2D>().enabled, Is.False);
        }
        Fit(1080,2400,new Rect(0,120,1080,2280));
        Assert.That(_nodes[9].PanoramaEnabled, Is.True);
        Assert.That(_nodes[9].SectorImageRenderer.GetComponents<BoxCollider2D>().Length, Is.EqualTo(1));
    }

    [Test]
    public void SectorClick_TogglesButDragAndRightClickDoNot()
    {
        BuildFixture();
        Fit(1080,2400,new Rect(0,0,1080,2400));
        var locked = _nodes[9];
        var pointer = Pointer(locked.SectorImageRenderer.gameObject);
        locked.OnPointerClick(pointer);
        Assert.That(_nodes[0].SectorImageRenderer.gameObject.activeSelf, Is.True);
        pointer.position += Vector2.one*100;
        locked.OnPointerClick(pointer);
        Assert.That(_nodes[0].SectorImageRenderer.gameObject.activeSelf, Is.True);
        pointer.position = pointer.pressPosition;
        pointer.button = PointerEventData.InputButton.Right;
        locked.OnPointerClick(pointer);
        Assert.That(_nodes[0].SectorImageRenderer.gameObject.activeSelf, Is.True);
        pointer.button = PointerEventData.InputButton.Left;
        locked.OnPointerClick(pointer);
        Assert.That(_nodes[0].SectorImageRenderer.gameObject.activeSelf, Is.False);
    }

    [UnityTest]
    public IEnumerator BackgroundLongPress_TogglesOnce_AndDragCancels()
    {
        BuildFixture();
        using (GalaxyMapScreenMetrics2A.OverrideForTests(1080,2400,new Rect(0,0,1080,2400)))
        {
            _camera.aspect = 1080f/2400;
            _map.FitNow();
            _art.FitNow();
            var pointer = Pointer(_background.gameObject);
            _background.OnPointerDown(pointer);
            yield return new WaitForSecondsRealtime(0.75f);
            Assert.That(_nodes[0].SectorImageRenderer.gameObject.activeSelf, Is.True);
            yield return new WaitForSecondsRealtime(0.75f);
            Assert.That(_nodes[0].SectorImageRenderer.gameObject.activeSelf, Is.True);
            _background.OnPointerUp(pointer);
            _background.OnPointerClick(pointer);

            pointer = Pointer(_background.gameObject);
            _background.OnPointerDown(pointer);
            pointer.dragging = true;
            yield return new WaitForSecondsRealtime(0.75f);
            _background.OnPointerUp(pointer);
            Assert.That(_nodes[0].SectorImageRenderer.gameObject.activeSelf, Is.True);

            pointer = Pointer(_background.gameObject);
            _background.OnPointerDown(pointer);
            _background.OnPointerUp(pointer);
            Assert.That(_nodes[0].SectorImageRenderer.gameObject.activeSelf, Is.True);

            pointer = Pointer(_background.gameObject);
            _background.OnPointerDown(pointer);
            yield return new WaitForSecondsRealtime(0.75f);
            _background.OnPointerUp(pointer);
            Assert.That(_nodes[0].SectorImageRenderer.gameObject.activeSelf, Is.False);
        }
    }

    [Test]
    public void ScreenOverride_RestoresRealScreenMetrics()
    {
        int width=Screen.width, height=Screen.height;
        Rect safe=Screen.safeArea;
        using (GalaxyMapScreenMetrics2A.OverrideForTests(1080,2400,new Rect(0,120,1080,2280)))
        {
            Assert.That(GalaxyMapScreenMetrics2A.Width, Is.EqualTo(1080));
            Assert.That(GalaxyMapScreenMetrics2A.SafeArea.yMin, Is.EqualTo(120));
        }
        Assert.That(GalaxyMapScreenMetrics2A.Width, Is.EqualTo(width));
        Assert.That(GalaxyMapScreenMetrics2A.Height, Is.EqualTo(height));
        Assert.That(GalaxyMapScreenMetrics2A.SafeArea, Is.EqualTo(safe));
    }

    private void Fit(int width,int height,Rect safe)
    {
        using (GalaxyMapScreenMetrics2A.OverrideForTests(width,height,safe))
        {
            _camera.aspect=(float)width/height;
            _map.FitNow();
            _art.FitNow();
        }
    }

    private static PointerEventData Pointer(GameObject hit)
    {
        return new PointerEventData(EventSystem.current)
        {
            pointerId=0,
            button=PointerEventData.InputButton.Left,
            position=new Vector2(100,100),
            pressPosition=new Vector2(100,100),
            pointerCurrentRaycast=new RaycastResult { gameObject=hit }
        };
    }

    private void BuildFixture()
    {
        _root=new GameObject("MK005 Runtime Fixture");
        _root.SetActive(false);
        var cameraObject=new GameObject("Map Camera");
        cameraObject.transform.SetParent(_root.transform,false);
        cameraObject.transform.position=new Vector3(0,0,-10);
        _camera=cameraObject.AddComponent<Camera>();
        _camera.orthographic=true;
        _camera.enabled=false;
        _nodesRoot=new GameObject("Sectors").transform;
        _nodesRoot.SetParent(_root.transform,false);
        _map=cameraObject.AddComponent<GalaxyMapViewFitter>();
        Set(_map,"mapCamera",_camera);
        Set(_map,"fitOnEnable",false);
        Set(_map,"recalculateOnResolutionChange",false);
        _art=cameraObject.AddComponent<GalaxySectorVisualFitter2A>();
        Set(_art,"mapCamera",_camera);
        Set(_art,"sectorNodesRoot",_nodesRoot);
        var bg=new GameObject("Background");
        bg.transform.SetParent(_nodesRoot,false);
        _background=bg.AddComponent<GalaxyMapBackgroundClickHandler>();
        if (EventSystem.current==null)
        {
            var events=new GameObject("Test Event System");
            events.transform.SetParent(_root.transform,false);
            events.AddComponent<EventSystem>();
        }

        var texture=new Texture2D(16,16);
        _owned.Add(texture);
        _legacy=Sprite.Create(texture,new Rect(0,0,16,16),new Vector2(0.5f,0.5f));
        _owned.Add(_legacy);
        for (int i=0;i<10;i++)
        {
            var config=ScriptableObject.CreateInstance<SectorConfig>();
            _owned.Add(config);
            Set(config,"order",i+1);
            Set(config,"mapPosition",new Vector2(0,i-4.5f));
            typeof(BaseConfig).GetField("description",BindingFlags.Instance|BindingFlags.NonPublic)
                .SetValue(config,"Sector "+(i+1));
            config.SectorPreviewImage=_legacy;
            var nodeObject=new GameObject("Sector "+(i+1));
            nodeObject.transform.SetParent(_nodesRoot,false);
            var node=nodeObject.AddComponent<GalaxySectorNodeView2A>();
            var image=new GameObject("Artwork");
            image.transform.SetParent(nodeObject.transform,false);
            var renderer=image.AddComponent<SpriteRenderer>();
            var titleObject=new GameObject("Title");
            titleObject.transform.SetParent(nodeObject.transform,false);
            var title=titleObject.AddComponent<TextMeshPro>();
            title.font=TMP_Settings.defaultFontAsset;
            Assert.That(title.font, Is.Not.Null,"TMP default font required for actual title geometry");
            title.fontSize=2;
            Set(node,"sectorImage",renderer);
            Set(node,"sectorTitle",title);
            _nodes[i]=node;
            _titles[i]=title;
            node.Initialize(config,i<2);
            _nodePositions[i]=node.transform.position;
        }
        _root.SetActive(true);
    }

    private static void Set(object target,string field,object value)
    {
        var info=target.GetType().GetField(field,BindingFlags.Instance|BindingFlags.NonPublic);
        Assert.That(info, Is.Not.Null,field);
        info.SetValue(target,value);
    }

    [UnityTearDown]
    public IEnumerator Cleanup()
    {
        if (_root!=null) Object.Destroy(_root);
        foreach (var item in _owned) if (item!=null) Object.Destroy(item);
        _owned.Clear();
        yield return null;
        yield return null;
    }
}
