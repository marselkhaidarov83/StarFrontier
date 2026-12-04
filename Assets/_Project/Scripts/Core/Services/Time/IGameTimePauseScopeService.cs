public interface IGameTimePauseScopeService
{
    void BeginJournalPause();
    void EndJournalPause(bool restore);
}
