namespace Reservations.Domain.Exceptions;

/// <summary>
/// Thrown when a referenced entity does not exist. The API maps it to 404 Not Found.
/// </summary>
public class NotFoundException : Exception
{
    public NotFoundException(string entityName, object key)
        : this(entityName, key, $"{entityName} with id '{key}' was not found.")
    {
    }

    /// <summary>A 404 with a custom message, for when "not found" needs more context than an id.</summary>
    public NotFoundException(string entityName, object key, string message)
        : base(message)
    {
        EntityName = entityName;
        Key = key;
    }

    public string EntityName { get; }
    public object Key { get; }
}
