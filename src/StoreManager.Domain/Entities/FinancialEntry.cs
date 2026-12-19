using StoreManager.Domain.Common;
using StoreManager.Domain.Enums;

namespace StoreManager.Domain.Entities;

/// <summary>Contas a pagar e a receber (aluguel, energia, fornecedores, salários, outras receitas).
/// As vendas do PDV entram nos relatórios direto dos pedidos, não precisam de lançamento.</summary>
public class FinancialEntry : Entity
{
    public FinancialEntryType Type { get; set; }
    public required string Description { get; set; }
    public string Category { get; set; } = "Outros";
    public decimal Amount { get; set; }
    public DateOnly DueDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateOnly? PaidDate { get; set; }
    public FinancialEntryStatus Status { get; set; } = FinancialEntryStatus.Pendente;
    public PaymentMethod? PaymentMethod { get; set; }
    public Guid? SupplierId { get; set; }
    public Guid? CustomerId { get; set; }
    public string? Notes { get; set; }
    public Guid? UserId { get; set; }

    public bool IsOverdue(DateOnly today) => Status == FinancialEntryStatus.Pendente && DueDate < today;

    public void MarkPaid(DateOnly date, PaymentMethod? method)
    {
        if (Status == FinancialEntryStatus.Cancelado)
            throw new DomainException("Lançamento cancelado não pode ser pago.");
        Status = FinancialEntryStatus.Pago;
        PaidDate = date;
        PaymentMethod = method ?? PaymentMethod;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
