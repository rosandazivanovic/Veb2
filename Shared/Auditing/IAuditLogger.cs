namespace TravelPlanner.Auditing
{
    public interface IAuditLogger
    {
        void Log(string action, string outcome, string? subject = null, string? detail = null);
    }
}
