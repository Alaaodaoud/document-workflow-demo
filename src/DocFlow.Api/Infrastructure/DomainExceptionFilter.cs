using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using DocFlow.Domain;

namespace DocFlow.Api.Infrastructure;

/// <summary>
/// Turns domain exceptions into RFC 7807 problem responses in one place, so controllers have no try/catch
/// and every error has the same shape. Expected business errors are handled here and are not logged as
/// "unhandled exceptions"; anything else still reaches the exception middleware and becomes a 500.
/// </summary>
public sealed class DomainExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not DomainException domain)
        {
            return;
        }

        var (status, title) = domain switch
        {
            NotFoundException => (StatusCodes.Status404NotFound, "Not found"),
            ConflictException => (StatusCodes.Status409Conflict, "Conflict"),
            FileTooLargeException => (StatusCodes.Status413PayloadTooLarge, "File too large"),
            UnsupportedFileTypeException => (StatusCodes.Status415UnsupportedMediaType, "Unsupported file type"),
            _ => (StatusCodes.Status422UnprocessableEntity, "Business rule violated")
        };

        context.Result = new ObjectResult(new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = domain.Message,
            Instance = context.HttpContext.Request.Path
        })
        {
            StatusCode = status,
            ContentTypes = { "application/problem+json" }
        };
        context.ExceptionHandled = true;
    }
}
