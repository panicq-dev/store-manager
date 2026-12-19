# Imagem da API. Construa a partir da raiz do repositório:
#   docker build -f src/StoreManager.Api/Dockerfile -t storemanager-api .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/StoreManager.Domain/StoreManager.Domain.csproj src/StoreManager.Domain/
COPY src/StoreManager.Contracts/StoreManager.Contracts.csproj src/StoreManager.Contracts/
COPY src/StoreManager.Infrastructure/StoreManager.Infrastructure.csproj src/StoreManager.Infrastructure/
COPY src/StoreManager.Api/StoreManager.Api.csproj src/StoreManager.Api/
RUN dotnet restore src/StoreManager.Api/StoreManager.Api.csproj
COPY src/ src/
RUN dotnet publish src/StoreManager.Api -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "StoreManager.Api.dll"]
