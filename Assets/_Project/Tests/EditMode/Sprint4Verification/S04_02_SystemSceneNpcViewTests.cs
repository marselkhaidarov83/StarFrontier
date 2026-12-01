using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class S04_02_SystemSceneNpcViewTests
{
    private const string SystemScenePath =
        "Assets/_Project/Scenes/SystemScene.unity";

    [Test]
    public void SystemScene_HasNpcViewBinderWithPrefab()
    {
        Scene scene =
            EditorSceneManager.OpenScene(
                SystemScenePath,
                OpenSceneMode.Single);

        Assert.IsTrue(
            scene.IsValid(),
            "SystemScene could not be opened: " + SystemScenePath);

        SystemNpcViewBinder binder =
            Object.FindFirstObjectByType<SystemNpcViewBinder>();

        Assert.NotNull(
            binder,
            "SystemScene must contain SystemNpcViewBinder.");

        SerializedObject serializedBinder =
            new SerializedObject(binder);

        SerializedProperty enemyRoot =
            serializedBinder.FindProperty("enemyRoot");

        SerializedProperty allyRoot =
            serializedBinder.FindProperty("allyRoot");

        SerializedProperty npcViewPrefab =
            serializedBinder.FindProperty("npcViewPrefab");

        Assert.NotNull(
            enemyRoot,
            "SystemNpcViewBinder must have serialized field enemyRoot.");

        Assert.NotNull(
            allyRoot,
            "SystemNpcViewBinder must have serialized field allyRoot.");

        Assert.NotNull(
            npcViewPrefab,
            "SystemNpcViewBinder must have serialized field npcViewPrefab.");

        Assert.NotNull( 
            enemyRoot.objectReferenceValue,
            "SystemNpcViewBinder Enemy Root must be assigned.");

        Assert.NotNull(
            allyRoot.objectReferenceValue,
            "SystemNpcViewBinder Ally Root must be assigned.");

        Assert.NotNull(
            npcViewPrefab.objectReferenceValue,
            "SystemNpcViewBinder Npc View Prefab must be assigned.");
    }
}
public sealed class Mk005CombatCameraRulesTests
{
    private static SystemNpcRuntimeState MakeAttacker() => new SystemNpcRuntimeState
    {
        NpcType = SystemNpcType.Enemy, IsAlive = true, LifeState = SystemNpcLifeState.Alive,
        CurrentSystemId = "system", IsFighting = true, CombatState = SystemNpcCombatState.Attacking,
        CurrentBehavior = SystemNpcBehaviorType.EngageEnemies
    };

    [Test]
    public void GroupCamera_OnlyLivingHostileNpcTargetingPlayer()
    {
        var npc = MakeAttacker();
        Assert.IsTrue(SystemCameraController2A.IsPlayerAttackerForCamera(npc, "system"));
        npc.CurrentTargetRuntimeNpcId = "ally";
        Assert.IsFalse(SystemCameraController2A.IsPlayerAttackerForCamera(npc, "system"));
        npc.CurrentTargetRuntimeNpcId = null;
        npc.CurrentBehavior = SystemNpcBehaviorType.AttackMilitaryStation;
        Assert.IsFalse(SystemCameraController2A.IsPlayerAttackerForCamera(npc, "system"));
        npc.CurrentBehavior = SystemNpcBehaviorType.EngageEnemies;
        npc.IsFighting = false;
        Assert.IsFalse(SystemCameraController2A.IsPlayerAttackerForCamera(npc, "system"));
        npc.IsFighting = true;
        Assert.IsFalse(SystemCameraController2A.IsPlayerAttackerForCamera(npc, "other"));
        npc.IsAlive = false;
        Assert.IsFalse(SystemCameraController2A.IsPlayerAttackerForCamera(npc, "system"));
    }

    [Test]
    public void DuelCamera_PlayerFlees_PlayerAbove()
    {
        Assert.IsTrue(SystemCameraController2A.ResolveDuelPlayerAbove(
            Vector2.up, Vector2.up * 10f, Vector2.up * 8f, false, false));
    }

    [Test]
    public void DuelCamera_EnemyFlees_EnemyAbove()
    {
        Assert.IsFalse(SystemCameraController2A.ResolveDuelPlayerAbove(
            Vector2.up, Vector2.down * 8f, Vector2.down * 10f, false, true));
    }

    [Test]
    public void DuelCamera_NeitherMoves_RetainsDirection()
    {
        Assert.IsTrue(SystemCameraController2A.ResolveDuelPlayerAbove(
            Vector2.up, Vector2.zero, Vector2.zero, false, true));
        Assert.IsFalse(SystemCameraController2A.ResolveDuelPlayerAbove(
            Vector2.up, Vector2.zero, Vector2.zero, true, true));
    }
}
