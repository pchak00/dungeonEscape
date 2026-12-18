namespace UniversityEscape.Core.Persistence;

public sealed class GamePersistenceException(string message, Exception innerException)
    : IOException(message, innerException);
