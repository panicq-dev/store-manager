using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StoreManager.Infrastructure.Persistence;

/// <summary>Usado só pelo "dotnet ef" para gerar migrations. Não guarda credenciais:
/// lê a conexão da variável STOREMANAGER_CONNECTION, ou usa um Postgres local.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("STOREMANAGER_CONNECTION")
                 ?? "Host=localhost;Database=storemanager;Username=postgres;Password=postgres";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(cs).Options;
        return new AppDbContext(options);
    }
}
