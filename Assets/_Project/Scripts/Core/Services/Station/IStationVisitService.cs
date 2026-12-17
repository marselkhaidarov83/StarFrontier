using System;

public interface IStationVisitService
{
    void InitializeSession();
    bool TryEnter(string systemId, out string reason);
    bool TryEnterForRecovery(string systemId, Action<StationConfig> prepareArrival);
    bool TryTakeOff(out string reason);
    void Leave(bool forced = false);
    void Tick();
}
