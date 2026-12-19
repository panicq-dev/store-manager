using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StoreManager.Infrastructure.Persistence;

namespace StoreManager.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString, npg =>
            npg.EnableRetryOnFailure(maxRetryCount: 5)));
        return services;
    }
}
