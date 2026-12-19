# Store Manager

Sistema de gestão para lojas pequenas, com foco em **food service** (açaiteria, pastelaria, lanchonete, sorveteria), mas que serve para qualquer comércio de balcão.

- **App desktop para Windows 10 e 11** (WPF, .NET 10), instalável e com atualização automática.
- **API na nuvem** (ASP.NET Core, .NET 10) com login por JWT.
- **Banco PostgreSQL** no [Neon](https://neon.tech).
- **Funciona sem internet** para vendas de balcão: o caixa continua vendendo e o sistema envia tudo quando a conexão volta.

## Funcionalidades

**Vendas (PDV e comandas)**
- Pedidos de balcão, mesa, delivery e retirada, com número do dia, comanda/ficha ou nome do cliente.
- Cardápio em botões grandes (tela de toque), busca e leitor de código de barras.
- **Tamanhos** com preço próprio (açaí 300/500/700 ml, caldo de cana) e **produtos por peso** (açaí self-service por kg).
- **Complementos e adicionais** em grupos com mínimo, máximo e quantidade grátis ("3 acompanhamentos grátis, demais cobrados"). Os grátis entram nos mais caros, a favor do cliente.
- Observações por item ("sem leite condensado"), desconto em R$ ou %, taxa de serviço, taxa de entrega.
- Pagamento dividido em várias formas: dinheiro (com troco), **Pix com QR Code do valor**, débito, crédito, vale-refeição e **fiado**.
- Painel da **cozinha (KDS)** com atualização automática, setores Cozinha e Bar.

**Caixa**
- Abertura com fundo de troco, sangria, suprimento e fechamento com conferência (esperado x contado, diferença).
- Relatório de fechamento impresso, histórico de turnos.

**Estoque**
- Insumos e mercadorias com unidade, estoque mínimo, **custo médio ponderado** e alerta de reposição.
- **Ficha técnica**: cada venda baixa os insumos automaticamente (com fator por tamanho e insumos só de um tamanho, como o copo de 500 ml). Também baixa insumos dos complementos.
- Entrada de mercadoria (compras) com fornecedor e nota, que gera a conta a pagar.
- Inventário (contagem), perdas/desperdício e produção interna. Histórico de movimentações.

**Financeiro e relatórios**
- Contas a pagar e a receber por categoria (aluguel, energia, fornecedores, salários…), contas fixas repetidas por meses, alertas de vencimento.
- Relatórios por período com **comparação automática com o período anterior** (ou outro à escolha): faturamento, pedidos, ticket médio, CMV, lucro bruto e margem, despesas, resultado (entradas − saídas), formas de pagamento, tipos de pedido, mais vendidos, vendas por dia e horários de pico. Exporta CSV para o Excel.
- Painel do dia: vendas x ontem e x mesma dia da semana passada, mês x mês anterior, estoque baixo e contas a vencer.

**Clientes**
- Cadastro com endereço para delivery, histórico de pedidos, **pontos de fidelidade** e conta no fiado com recebimento.

**Impressão**
- Impressoras térmicas **ESC/POS** (Epson, Elgin, Bematech, Daruma, Knup…), 58 ou 80 mm, pelo spooler do Windows ou pela rede (ip:9100).
- Cupom do cliente (não fiscal), via da cozinha por setor, fechamento de caixa, QR Code Pix na conta e abertura de gaveta.

**Usuários e perfis**: Administrador, Gerente, Caixa, Atendente e Cozinha, cada um vendo só o que pode.

## Arquitetura

```
src/
  StoreManager.Domain          Entidades e regras (pedido, caixa, estoque, Pix, complementos)
  StoreManager.Contracts       DTOs compartilhados entre API e desktop
  StoreManager.Infrastructure  EF Core + Npgsql (PostgreSQL/Neon) e migrations
  StoreManager.Api             API ASP.NET Core (minimal APIs, JWT, relatórios)
  StoreManager.Printing        Geração de ESC/POS (cupom, cozinha, caixa)
  StoreManager.Desktop         App WPF (MVVM com CommunityToolkit.Mvvm, visual WPF-UI, cache SQLite, Velopack)
tests/
  StoreManager.Tests           Testes de domínio, impressão e API (contra PostgreSQL real)
```

## Como rodar

Pré-requisito: [SDK do .NET 10](https://dotnet.microsoft.com/download).

### 1. Banco (Neon)

Crie um projeto no Neon e copie a connection string. No formato do Npgsql:

```
Host=ep-xxxx.sa-east-1.aws.neon.tech;Database=neondb;Username=neondb_owner;Password=SUA_SENHA;SSL Mode=Require
```

As tabelas são criadas sozinhas na primeira vez que a API sobe (migrations automáticas).

### 2. API

Nunca coloque a senha do banco no código. Use *user-secrets* em desenvolvimento:

```bash
cd src/StoreManager.Api
dotnet user-secrets set "ConnectionStrings:Default" "Host=...;SSL Mode=Require"
dotnet user-secrets set "Jwt:Key" "uma-chave-aleatoria-com-pelo-menos-32-caracteres"
dotnet run
```

A API sobe em `http://localhost:5080`. Em desenvolvimento, a documentação interativa fica em `http://localhost:5080/scalar`.

Em produção, configure por variáveis de ambiente: `ConnectionStrings__Default`, `Jwt__Key` e, se quiser, `Store__TimeZone` (padrão `America/Sao_Paulo`). Veja [docs/configuracao.md](docs/configuracao.md) para opções de hospedagem.

### 3. App desktop (Windows)

```bash
dotnet run --project src/StoreManager.Desktop
```

Na tela de login, clique em **Configurar servidor** e informe o endereço da API. No primeiro acesso o sistema pede o nome da loja e cria o usuário administrador. Em **Configurações**, o botão **Criar cardápio de exemplo** monta um cardápio de açaiteria e pastelaria com insumos e fichas técnicas para testar.

### 4. Testes

```bash
dotnet test --project tests/StoreManager.Tests
```

Os testes de API usam um PostgreSQL real e só rodam com a variável `STOREMANAGER_TEST_DB` (ex.: `Host=localhost;Username=postgres;Password=postgres`). Cada execução cria e apaga um banco temporário.

## Instalador e atualizações

O app é publicado *self-contained* (não precisa instalar o .NET na máquina da loja) e empacotado com o [Velopack](https://velopack.io), que gera o `Setup.exe` e atualiza sozinho.

- **Automático:** crie uma tag `v0.1.0` e faça push. O workflow `Release desktop` gera o instalador e publica no GitHub Releases. O app instalado verifica novas versões ao abrir.
- **Manual (no Windows):** `./build/publish-desktop.ps1 -Version 0.1.0`.

## Próximos passos sugeridos

- Emissão de NFC-e/SAT (fiscal) via integração com um emissor.
- Integração com iFood e outros apps de delivery.
- Balança integrada para venda por peso.
- Multi-loja.
