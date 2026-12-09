namespace GoogleAccountManager.Services;

public sealed class BrowserProfileException(string message, Exception? innerException = null)
    : AccountRepositoryException(message, innerException);
