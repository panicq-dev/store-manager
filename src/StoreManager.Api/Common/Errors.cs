using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using StoreManager.Domain.Common;

namespace StoreManager.Api.Common;

public sealed class NotFoundException(string message) : Exception(message);

/// <summary>Converte erros de regra de negócio em respostas 400/404 com ProblemDetails em português.</summary>
public sealed class DomainExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, title) = exception switch
        {
            DomainException => (StatusCodes.Status400BadRequest, "Operação não permitida"),
            NotFoundException => (StatusCodes.Status404NotFound, "Não encontrado"),
            _ => (0, string.Empty)
        };
        if (status == 0) return false;

        context.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails = new ProblemDetails { Status = status, Title = title, Detail = exception.Message }
        });
    }
}

public static class Guard
{
    public static void Required(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new DomainException($"O campo {field} é obrigatório.");
    }

    public static void NotNegative(decimal value, string field)
    {
        if (value < 0)
            throw new DomainException($"O campo {field} não pode ser negativo.");
    }

    public static void Positive(decimal value, string field)
    {
        if (value <= 0)
            throw new DomainException($"O campo {field} deve ser maior que zero.");
    }

    public static T Found<T>(T? entity, string what) where T : class =>
        entity ?? throw new NotFoundException($"{what} não encontrado(a).");
}
