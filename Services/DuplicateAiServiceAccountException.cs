namespace GoogleAccountManager.Services;

public sealed class DuplicateAiServiceAccountException : AccountRepositoryException
{
    public DuplicateAiServiceAccountException(Exception? innerException = null)
        : base("This AI service is already linked to the selected Google account.", innerException)
    {
    }
}
