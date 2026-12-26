namespace Wasl.Application;

/// <summary>Le stockage local ne peut pas être lu ou écrit (indisponible, fermé par le navigateur, quota atteint...).</summary>
public class StorageUnavailableException : Exception
{
    public StorageUnavailableException(string message) : base(message)
    {
    }

    public StorageUnavailableException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
