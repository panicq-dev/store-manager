# Store Manager

Sistema simples para lojas de comida (açaiteria, pastelaria, lanchonete), que roda **só no computador da loja**, no Windows 10 ou 11. Não precisa de internet nem de servidor.

## O que ele faz

- **Vender**: escolha Balcão, Mesa, Delivery ou Retirada, toque nos produtos (com foto) e receba em dinheiro (com troco), cartão ou Pix. Dá para **salvar o pedido para depois**, como uma comanda de mesa.
- **Pedidos**: continue os pedidos guardados e veja as vendas do dia.
- **Produtos**: cadastre nome, foto, preço, descrição e categoria. Marque como "Popular" ou tire de venda.
- **Resumo**: quanto vendeu, ticket médio, mais vendidos, formas de pagamento e comparação com o período anterior. Anote **despesas** para ver quanto sobrou.
- **Ajustes**: nome da loja, modo escuro, usuários (administrador ou funcionário) e cópia de segurança.

Na primeira vez que abrir, o app pede o nome da loja e cria o administrador. Dá para começar com um cardápio de exemplo.

## Onde ficam os dados

Tudo fica em `%LocalAppData%\StoreManager`:
- `loja.db`: o banco (SQLite) com produtos, vendas, despesas e usuários.
- `fotos\`: as fotos dos produtos.

Para fazer backup, use **Ajustes → Fazer cópia de segurança** ou copie essa pasta.

## Para desenvolvedores

- .NET 10. `src/StoreManager.Core`: banco (EF Core + SQLite) e regras. `src/StoreManager.Desktop`: app WPF (MVVM).
- Rodar: `dotnet run --project src/StoreManager.Desktop` (Windows).
- Testes: `dotnet test --project tests/StoreManager.Tests`.
- Nova migração: `dotnet ef migrations add Nome --project src/StoreManager.Core --output-dir Data/Migrations`.
- Instalador: crie uma tag `v0.2.0` e o GitHub Actions gera o instalador (Velopack), ou rode `build/publish-desktop.ps1 -Version 0.2.0`.
