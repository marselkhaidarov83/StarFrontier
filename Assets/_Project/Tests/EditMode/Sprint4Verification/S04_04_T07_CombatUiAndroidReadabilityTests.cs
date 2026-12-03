using NUnit.Framework;
using System.IO;
using UnityEditor;
using UnityEngine;

public sealed class S04_04_T07_CombatUiAndroidReadabilityTests
{
    [Test]
    public void SystemScene_UsesPortraitReferenceResolutionAndSafeArea()
    {
        string sceneText =
            ReadProjectFile(
                "Assets/_Project/Scenes/SystemScene.unity");

        Assert.IsTrue(
            sceneText.Contains("m_EditorClassIdentifier: UnityEngine.UI::UnityEngine.UI.CanvasScaler"),
            "SystemScene must have CanvasScaler.");

        Assert.IsTrue(
            sceneText.Contains("m_ReferenceResolution: {x: 1080, y: 1920}"),
            "SystemScene must use portrait 1080x1920 reference resolution.");

        Assert.IsTrue(
            sceneText.Contains("SystemHudSafeAreaAdapter2A"),
            "SystemScene must use safe area adapter for Android/touch screens.");
    }

    [Test]
    public void CombatHudPrefab_HasTouchReadablePanels()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/_Project/Prefabs/Hud/PF_SystemHudBottomRoot.prefab");
        var threats = new SerializedObject(prefab.GetComponent<SystemPlayerThreatListHud2A>());
        var weapons = new SerializedObject(prefab.GetComponent<SystemPlayerWeaponListHud2A>());

        Assert.That(threats.FindProperty("panelRoot").objectReferenceValue.name, Is.EqualTo("PlayerThreatListPanel"));
        Assert.That(weapons.FindProperty("panelRoot").objectReferenceValue.name, Is.EqualTo("PlayerWeaponListPanel"));
        Assert.That(threats.FindProperty("headerHeight").floatValue, Is.GreaterThanOrEqualTo(48f));
        Assert.That(weapons.FindProperty("headerHeight").floatValue, Is.GreaterThanOrEqualTo(48f));
        Assert.That(threats.FindProperty("rowHeight").floatValue, Is.GreaterThanOrEqualTo(40f));
        Assert.That(weapons.FindProperty("rowHeight").floatValue, Is.GreaterThanOrEqualTo(40f));
        Assert.That(threats.FindProperty("threatRowsText").objectReferenceValue, Is.Not.Null);
        Assert.That(weapons.FindProperty("rowsText").objectReferenceValue, Is.Not.Null);
        Assert.That(threats.FindProperty("rowsButton").objectReferenceValue, Is.Not.Null);
        Assert.That(weapons.FindProperty("rowsButton").objectReferenceValue, Is.Not.Null);
    }

    [Test]
    public void CameraActionButtons_MoveAboveThreatPanel()
    {
        string sceneText =
            ReadProjectFile(
                "Assets/_Project/Scenes/SystemScene.unity");

        Assert.IsTrue(
            sceneText.Contains("m_Name: ActionButtonsBlock"),
            "SystemScene must keep camera action buttons in a dedicated block.");

        Assert.IsTrue(
            sceneText.Contains("m_Name: ReturnToShipButton"),
            "SystemScene must have return-to-ship camera button.");

        Assert.IsTrue(
            sceneText.Contains("m_Name: CenterOnTargetButton"),
            "SystemScene must have center-on-target camera button.");

        Assert.IsTrue(
            sceneText.Contains("SystemCameraActionButtonsThreatPanelOffset2A"),
            "Camera action buttons must move above right threat panel.");
    }

    [Test]
    public void CombatMarkers_UseAndroidReadableSortingAndScaling()
    {
        string targetMarkerText =
            ReadProjectFile(
                "Assets/_Project/Scripts/Presentation/Npc/CombatWeaponTargetMarkerView2A.cs");

        string statusMarkerText =
            ReadProjectFile(
                "Assets/_Project/Scripts/Presentation/Npc/CombatEnemyStatusMarkerView2A.cs");

        string scalerText =
            ReadProjectFile(
                "Assets/_Project/Scripts/Presentation/Npc/CombatMarkerVisibilityScaler2A.cs");

        Assert.IsTrue(
            targetMarkerText.Contains("SystemShipFX"),
            "Target marker must render in SystemShipFX sorting layer.");

        Assert.IsTrue(
            statusMarkerText.Contains("SystemShipFX"),
            "Enemy HP/shield marker must render in SystemShipFX sorting layer.");

        Assert.IsTrue(
            targetMarkerText.Contains("WorldSize"),
            "Target marker size must depend on NPC ship world size.");

        Assert.IsTrue(
            scalerText.Contains("ResolvePlayerMaxWeaponRange"),
            "Marker visibility distance must depend on player weapon range.");

        Assert.IsFalse(
            scalerText.Contains("ApplyRootScale(targetMarkerRoot"),
            "Distance scaler must not override target marker size.");
    }

    private static string ReadProjectFile(string path)
    {
        Assert.IsTrue(
            File.Exists(path),
            "Missing project file: " + path);

        return File.ReadAllText(path);
    }
}
