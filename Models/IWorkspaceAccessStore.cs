namespace SpeakUp.Models;

public interface IWorkspaceAccessStore
{
    AdminSettings Settings(string scope);
    string? DisabledPage(string normalizedPath);
}
