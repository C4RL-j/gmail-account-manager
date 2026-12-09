namespace GoogleAccountManager.Services;

public class AccountRepositoryException : Exception
{
    public AccountRepositoryException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
