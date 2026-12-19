using Microsoft.EntityFrameworkCore;
using StoreManager.Api.Auth;
using StoreManager.Api.Common;
using StoreManager.Contracts;
using StoreManager.Domain.Common;
using StoreManager.Domain.Entities;
using StoreManager.Domain.Services;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Api.Features;

public static class SettingsEndpoints
{
    public static void MapSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/settings").WithTags("Configurações").RequireAuthorization();

        g.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
            (await db.StoreSettings.AsNoTracking().OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(ct) ?? new StoreSettings()).ToDto());

        g.MapPut("/", async (StoreSettingsDto req, AppDbContext db, CancellationToken ct) =>
        {
            Guard.Required(req.StoreName, "nome da loja");
            Guard.NotNegative(req.ServiceFeePercent, "taxa de serviço");
            Guard.NotNegative(req.DefaultDeliveryFee, "taxa de entrega");
            Guard.NotNegative(req.LoyaltyPointsPerReal, "pontos por real");

            var s = await db.StoreSettings.OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(ct);
            if (s is null) db.StoreSettings.Add(s = new StoreSettings());
            s.StoreName = req.StoreName.Trim();
            s.LegalName = req.LegalName;
            s.Document = req.Document;
            s.Phone = req.Phone;
            s.Address = req.Address;
            s.City = req.City;
            s.ReceiptFooter = req.ReceiptFooter;
            s.PixKey = req.PixKey?.Trim();
            s.PixMerchantName = req.PixMerchantName;
            s.PixMerchantCity = req.PixMerchantCity;
            s.ServiceFeePercent = req.ServiceFeePercent;
            s.DefaultDeliveryFee = req.DefaultDeliveryFee;
            s.LoyaltyPointsPerReal = req.LoyaltyPointsPerReal;
            s.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return s.ToDto();
        }).RequireAuthorization(Policies.Management);

        // Cardápio de exemplo (açaiteria + pastelaria) para testar com o cardápio vazio.
        app.MapPost("/api/setup/demo", async (HttpContext http, StoreManager.Api.Services.DemoDataService demo, CancellationToken ct) =>
        {
            await demo.SeedAsync(http.User.UserId(), ct);
            return Results.NoContent();
        }).WithTags("Configurações").RequireAuthorization(Policies.Management);

        // Pix "copia e cola" com valor, para exibir QR Code no PDV.
        app.MapGet("/api/pix", async (decimal? amount, string? txid, AppDbContext db, CancellationToken ct) =>
        {
            var s = await db.StoreSettings.AsNoTracking().OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(ct);
            if (string.IsNullOrWhiteSpace(s?.PixKey))
                throw new DomainException("Cadastre a chave Pix nas configurações da loja.");
            var payload = PixPayload.Build(s.PixKey, s.PixMerchantName ?? s.StoreName, s.PixMerchantCity ?? s.City ?? "BRASIL", amount, txid);
            return new PixPayloadResponse(payload, amount);
        }).WithTags("Configurações").RequireAuthorization();
    }
}
