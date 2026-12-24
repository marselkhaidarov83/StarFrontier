using System.Collections.Generic;

public interface IMissionService
{
    IReadOnlyList<MissionInstanceData> GetAvailableMissions();
    IReadOnlyList<MissionInstanceData> GetActiveMissions();
    IReadOnlyList<MissionInstanceData> GetCompletedMissions();
    IReadOnlyList<MissionInstanceData> GetArchivedMissions();
    void SetAvailableMissions(List<MissionInstanceData> missions);
    bool AcceptMission(string missionRuntimeId);
    bool CompleteMission(string missionRuntimeId);
    bool FailMission(string missionRuntimeId);
    bool CancelMission(string missionRuntimeId);
    bool ExpireMission(string missionRuntimeId);
    void ReevaluateActiveMissions(string reason);
    void RemoveUnacceptedOffersInSystem(string systemId);
    void ObserveReconTargets();
    void ObserveBattleParticipation(string systemId);
    void RecordBattleKill(string npcId, string systemId, int enemyLevel = 0);
    void ResolveBattle(string encounterId, string systemId, bool victory);
    void ObserveMissionTravel(TravelFinishedEvent travel);
    MissionInstanceData GetMissionById(string missionRuntimeId);
    void ClearAll();
}
