namespace GoogleAccountManager.Services;

public sealed class DuplicateAccountException : AccountRepositoryException
{
    public DuplicateAccountException(Exception? innerException = null)
        : base("This Google account has already been added. Use a different email address.", innerException)
    {
    }
}
