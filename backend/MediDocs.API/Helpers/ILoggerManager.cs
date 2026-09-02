namespace MediDocs.API.Helpers
{
    public interface ILoggerManager
    {
        void LogInfo(string message);
        void LogError(string message);
    }
}
