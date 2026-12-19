using StoreManager.Domain.Enums;

namespace StoreManager.Contracts;

public sealed record FinancialEntryDto(
    Guid Id,
    FinancialEntryType Type,
    string Description,
    string Category,
    decimal Amount,
    DateOnly DueDate,
    DateOnly? PaidDate,
    FinancialEntryStatus Status,
    PaymentMethod? PaymentMethod,
    Guid? SupplierId,
    string? Notes,
    bool Overdue);

public sealed record FinancialEntryUpsertRequest(
    FinancialEntryType Type,
    string Description,
    string Category,
    decimal Amount,
    DateOnly DueDate,
    Guid? SupplierId,
    string? Notes,
    bool Paid = false,
    DateOnly? PaidDate = null,
    PaymentMethod? PaymentMethod = null,
    /// <summary>Repete o lançamento por N meses (contas fixas como aluguel).</summary>
    int RepeatMonths = 1);

public sealed record FinancialPayRequest(DateOnly? PaidDate, PaymentMethod? Method);

public static class FinancialCategories
{
    public static readonly IReadOnlyList<string> Expense =
    [
        "Fornecedores", "Aluguel", "Energia", "Água", "Gás", "Internet/Telefone", "Salários",
        "Impostos", "Embalagens", "Marketing", "Manutenção", "Taxas de cartão", "Delivery/Apps", "Outros"
    ];

    public static readonly IReadOnlyList<string> Income =
    [
        "Vendas externas", "Eventos/Encomendas", "Recebimento de fiado", "Outros"
    ];
}
