namespace GoogleAccountManager.Services;

public sealed class DuplicateSocialProfileException : AccountRepositoryException
{
    public DuplicateSocialProfileException(Exception? innerException = null)
        : base("This platform and profile URL are already linked to the selected Google account.", innerException)
    {
    }
}
