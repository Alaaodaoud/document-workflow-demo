namespace DocFlow.Domain;

/// <summary>Base type for rule violations. The API maps each subtype to an HTTP status.</summary>
public abstract class DomainException : Exception
{
    protected DomainException(string message) : base(message)
    {
    }
}

/// <summary>The request is well formed but breaks a business rule the caller can fix (HTTP 422).</summary>
public sealed class RuleViolationException : DomainException
{
    public RuleViolationException(string message) : base(message)
    {
    }
}

/// <summary>The request conflicts with the current state of the data (HTTP 409).</summary>
public abstract class ConflictException : DomainException
{
    protected ConflictException(string message) : base(message)
    {
    }
}

public sealed class InvalidStatusTransitionException : ConflictException
{
    public InvalidStatusTransitionException(DocumentStatus from, string action)
        : base($"A document that is {from} cannot be {action}.")
    {
    }
}

public sealed class ConcurrencyConflictException : ConflictException
{
    public ConcurrencyConflictException()
        : base("The document changed while the request was running. Reload and try again.")
    {
    }
}

/// <summary>The requested record or file does not exist (HTTP 404).</summary>
public sealed class NotFoundException : DomainException
{
    public NotFoundException(string what, object key) : base($"{what} {key} was not found.")
    {
    }
}

/// <summary>The upload is bigger than allowed (HTTP 413).</summary>
public sealed class FileTooLargeException : DomainException
{
    public FileTooLargeException(long limitBytes) : base($"The file is larger than the {limitBytes / 1024} KB limit.")
    {
    }
}

/// <summary>The upload is not an allowed type, or its content does not match its extension (HTTP 415).</summary>
public sealed class UnsupportedFileTypeException : DomainException
{
    public UnsupportedFileTypeException(string message) : base(message)
    {
    }
}
