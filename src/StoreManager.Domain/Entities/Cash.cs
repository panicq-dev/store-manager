using StoreManager.Domain.Common;
using StoreManager.Domain.Enums;

namespace StoreManager.Domain.Entities;

/// <summary>Turno de caixa: abertura com fundo de troco, sangrias/suprimentos e fechamento com conferência.</summary>
public class CashSession : Entity
{
    public Guid OpenedByUserId { get; set; }
    public string? OpenedByName { get; set; }
    public DateTimeOffset OpenedAt { get; set; } = DateTimeOffset.UtcNow;
    public decimal OpeningAmount { get; set; }
    public CashSessionStatus Status { get; set; } = CashSessionStatus.Aberto;

    public Guid? ClosedByUserId { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    /// <summary>Dinheiro contado na gaveta no fechamento.</summary>
    public decimal? CountedAmount { get; set; }
    /// <summary>Dinheiro esperado na gaveta (calculado no fechamento).</summary>
    public decimal? ExpectedAmount { get; set; }
    public decimal? Difference { get; set; }
    public string? Notes { get; set; }

    public List<CashMovement> Movements { get; set; } = [];

    /// <summary>Esperado em dinheiro = fundo + vendas em dinheiro + suprimentos - sangrias.</summary>
    public decimal CalculateExpectedCash(decimal cashSales) =>
        OpeningAmount
        + cashSales
        + Movements.Where(m => m.Type == CashMovementType.Suprimento).Sum(m => m.Amount)
        - Movements.Where(m => m.Type == CashMovementType.Sangria).Sum(m => m.Amount);

    public void Close(Guid userId, decimal counted, decimal cashSales, string? notes)
    {
        if (Status == CashSessionStatus.Fechado)
            throw new DomainException("Este caixa já foi fechado.");
        ExpectedAmount = Math.Round(CalculateExpectedCash(cashSales), 2);
        CountedAmount = Math.Round(counted, 2);
        Difference = CountedAmount - ExpectedAmount;
        ClosedByUserId = userId;
        ClosedAt = DateTimeOffset.UtcNow;
        Notes = notes;
        Status = CashSessionStatus.Fechado;
    }
}

public class CashMovement : Entity
{
    public Guid CashSessionId { get; set; }
    public CashMovementType Type { get; set; }
    public decimal Amount { get; set; }
    public required string Reason { get; set; }
    public Guid? UserId { get; set; }
}
