namespace StoreManager.Domain.Common;

/// <summary>Base de todas as entidades persistidas. Ids são Guid v7 (ordenáveis) gerados no cliente
/// ou no servidor, o que permite criar registros offline e sincronizar depois sem conflito.</summary>
public abstract class Entity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
}

public class DomainException(string message) : Exception(message);
