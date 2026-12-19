using StoreManager.Domain.Common;

namespace StoreManager.Domain.Entities;

public class Customer : Entity
{
    public required string Name { get; set; }
    public string? Phone { get; set; }
    public string? Document { get; set; }
    public string? Address { get; set; }
    public string? Neighborhood { get; set; }
    public string? AddressReference { get; set; }
    public string? Notes { get; set; }
    public DateOnly? BirthDate { get; set; }
    public decimal LoyaltyPoints { get; set; }
    /// <summary>Saldo devedor de vendas no fiado.</summary>
    public decimal Balance { get; set; }
    public bool Active { get; set; } = true;
}
