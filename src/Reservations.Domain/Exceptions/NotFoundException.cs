namespace Reservations.Domain.Exceptions;

/// <summary>
/// Thrown when a referenced entity does not exist. The API maps it to 404 Not Found.
/// </summary>
public class NotFoundException(string entityName, object key)
    : Exception($"{entityName} with id '{key}' was not found.")
{
    public string EntityName { get; } = entityName;
    public object Key { get; } = key;
}
