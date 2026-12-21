# Store Manager

Sistema simples para lojas de comida (açaiteria, pastelaria, lanchonete), que roda **só no computador da loja**, no Windows 10 ou 11. Não precisa de servidor. A internet só é usada se você ligar o Pix na tela ou a maquininha integrada.

## O que ele faz

- **Vender**: escolha Balcão, Mesa, Delivery ou Retirada, toque nos produtos (com foto) e receba em dinheiro (com troco), cartão ou Pix. Dá para **salvar o pedido para depois**, como uma comanda de mesa.
- **Clientes**: cadastro com telefone, endereço e observações. Na venda, digite o nome e escolha o cliente: a venda entra no **histórico** dele (quanto já gastou, o que mais pede).
- **Caixa**: abra com o troco da gaveta, anote quando colocar ou tirar dinheiro e feche contando a gaveta. O app mostra se bateu, sobrou ou faltou, e guarda os fechamentos anteriores.
- **Pedidos**: continue os pedidos guardados e veja as vendas do dia.
- **Produtos**: cadastre nome, foto, preço, descrição e categoria. Marque como "Popular" ou tire de venda.
- **Resumo**: quanto vendeu, ticket médio, mais vendidos, formas de pagamento e **gráficos** comparando com o período anterior (por hora ou por dia) e com os últimos 6 meses. Em **Comparar datas** dá para escolher quaisquer dois períodos e um horário (ex.: só a noite). Anote **despesas** para ver quanto sobrou.
- **Configurações** (engrenagem embaixo do menu, só para o administrador): nome da loja, **maquininha e Pix**, usuários (administrador ou funcionário) e cópia de segurança.

## Maquininha e Pix

Na **engrenagem → Maquininha e Pix**:
- **Pix com QR Code na tela** pelo **Mercado Pago** ou pelo **PagBank**. O app gera o QR Code com o valor certo e confirma sozinho quando o cliente paga.
- **Cartão na maquininha** pelo **Mercado Pago Point** (Point Smart, Point Pro). O valor vai sozinho para a maquininha, que precisa estar no **modo PDV**. Quando aprova, a venda fecha sozinha.
- O PagBank não libera a cobrança de cartão pelo computador para sistemas novos, então com PagBank o cartão continua sendo digitado na maquininha.

As chaves de acesso ficam só neste computador, cifradas pelo Windows.

Na primeira vez que abrir, o app pede o nome da loja e cria o administrador. Dá para começar com um cardápio de exemplo.

## Onde ficam os dados

Tudo fica em `%LocalAppData%\StoreManager`:
- `loja.db`: o banco (SQLite) com produtos, vendas, despesas e usuários.
- `fotos\`: as fotos dos produtos.

Para fazer backup, use **engrenagem → Fazer cópia de segurança** ou copie essa pasta.

## Para desenvolvedores

- .NET 10. `src/StoreManager.Core`: banco (EF Core + SQLite) e regras. `src/StoreManager.Desktop`: app WPF (MVVM).
- Rodar: `dotnet run --project src/StoreManager.Desktop` (Windows).
- Testes: `dotnet test --project tests/StoreManager.Tests`.
- Nova migração: `dotnet ef migrations add Nome --project src/StoreManager.Core --output-dir Data/Migrations`.
- Instalador: crie uma tag `v0.2.0` e o GitHub Actions gera o instalador (Velopack), ou rode `build/publish-desktop.ps1 -Version 0.2.0`.
