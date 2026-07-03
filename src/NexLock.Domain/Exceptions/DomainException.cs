namespace NexLock.Domain.Exceptions;

/// <summary>
/// Thrown when domain invariants are violated.
/// Distinct from application and infrastructure exceptions so callers
/// can handle business rule failures separately from technical failures.
/// </summary>
public sealed class DomainException : Exception
{
    public DomainException(string message) : base(message) { }
    public DomainException(string message, Exception inner) : base(message, inner) { }
}
