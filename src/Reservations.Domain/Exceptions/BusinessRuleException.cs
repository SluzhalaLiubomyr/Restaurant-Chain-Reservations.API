namespace Reservations.Domain.Exceptions;

/// <summary>
/// Thrown when an operation would break a business rule. The API maps it to 422 Unprocessable Entity.
/// </summary>
public class BusinessRuleException(string message) : Exception(message);
