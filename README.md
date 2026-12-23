<div align="center">

<img src="src/StoreManager.Desktop/Assets/logo.png" alt="Logo do Vendaí" width="110" />

# Vendaí

**O caixa, os pedidos e o cardápio da loja num lugar só. E um robô que anota pedidos no WhatsApp. 💜**

[![CI](https://github.com/panicq-dev/vendai/actions/workflows/ci.yml/badge.svg)](https://github.com/panicq-dev/vendai/actions/workflows/ci.yml)
![C#](https://img.shields.io/badge/C%23-.NET%2010-512BD4)
![WPF](https://img.shields.io/badge/WPF-Windows%2010%20e%2011-0078D4)
![SQLite](https://img.shields.io/badge/SQLite-EF%20Core-003B57)
![Node.js](https://img.shields.io/badge/Node.js-26-5FA04E)

<img src="docs/prints/vender.webp" alt="Tela de venda, com os produtos à esquerda e o pedido à direita" width="900" />

</div>

## Oi! 👋

O Vendaí nasceu para a loja pequena: a açaiteria, a pastelaria, a lanchonete do bairro. Aquela em que a mesma pessoa atende, cobra e ainda responde o WhatsApp.

Ele roda **direto no computador da loja**, sem servidor e sem depender da internet para vender. É instalar, colocar o cardápio e começar.

## O que dá para fazer

| | |
|---|---|
| 🛒 **Vender** | Balcão, mesa, delivery ou retirada. Dinheiro com troco, cartão ou Pix. |
| 🍧 **Montar o produto** | Tamanho, complementos grátis e adicionais pagos, com o preço mudando na hora. |
| 🧾 **Cuidar dos pedidos** | Fila da cozinha, comandas abertas e impressão. |
| 💰 **Fechar o caixa** | Conte a gaveta e o Vendaí diz se bateu, sobrou ou faltou. |
| 💜 **Conhecer os clientes** | Histórico de compras, quanto já gastou e o pedido favorito. |
| 📊 **Entender a loja** | Vendas, despesas e gráficos comparando períodos. |
| 🤖 **Atender no WhatsApp** | O robô anota o pedido e a loja só aceita. |

## Um passeio pelas telas

<table>
  <tr>
    <td width="50%"><img src="docs/prints/pedidos.webp" alt="Fila da cozinha, comandas abertas e vendas do dia" /><br /><b>Pedidos</b>: o que está na cozinha e as comandas abertas.</td>
    <td width="50%"><img src="docs/prints/caixa.webp" alt="Caixa aberto, com o dinheiro na gaveta e as formas de pagamento" /><br /><b>Caixa</b>: quanto tem na gaveta, sem sustos no fim do dia.</td>
  </tr>
  <tr>
    <td><img src="docs/prints/resumo.webp" alt="Resumo do mês, com gráficos de vendas e despesas" /><br /><b>Resumo</b>: como a loja está indo, em números e gráficos.</td>
    <td><img src="docs/prints/clientes.webp" alt="Cadastro de um cliente com o histórico de compras" /><br /><b>Clientes</b>: quem compra, quanto gasta e do que mais gosta.</td>
  </tr>
  <tr>
    <td><img src="docs/prints/montar.webp" alt="Montagem de um açaí com tamanho e complementos" /><br /><b>Montagem</b>: o açaí do jeito que o cliente quer.</td>
    <td><img src="docs/prints/escuro.webp" alt="Tela de venda no tema escuro" /><br /><b>Tema escuro</b>: para quem trabalha à noite. 🌙</td>
  </tr>
</table>

<sub>As imagens usam uma loja de exemplo. Nomes, telefones e valores são inventados.</sub>

## O robô do WhatsApp 🤖

A loja lê um QR Code com o celular e pronto. O cliente manda "oi", escolhe pelos números e confirma. O pedido aparece no Vendaí com som, para aceitar ou recusar.

<table>
  <tr>
    <td width="58%"><img src="docs/prints/conversa.webp" alt="Conversa do robô com um cliente, com o botão para assumir" /></td>
    <td width="42%"><img src="docs/prints/pedido.webp" alt="Pedido novo do WhatsApp, com os botões Aceitar e Recusar" /></td>
  </tr>
</table>

- **Uma pessoa assume quando quiser.** Basta responder, e o robô fica quieto.
- **Sempre em dia com a loja.** Mudou o preço no meio do pedido? O cliente vê antes de confirmar.
- **Sem servidor e sem mensalidade de API.** Roda no mesmo computador, junto com o programa.

> Essa ligação não é oficial do WhatsApp, e o número pode ser bloqueado. Os cuidados estão em [whatsapp/LEIA-ME.md](whatsapp/LEIA-ME.md).

## Por dentro 🔧

| Parte | Feita com |
|---|---|
| Programa | C#, .NET 10, WPF, MVVM (CommunityToolkit) e WPF-UI |
| Dados | SQLite com EF Core e migrações |
| Robô | Node.js, com a biblioteca Baileys |
| Pagamentos | Pix e maquininha pelo Mercado Pago, Pix pelo PagBank |
| Instalador | Inno Setup |
| Testes | xUnit no programa, conferido pelo GitHub Actions a cada envio para a `main`, e `node:test` no robô |

```mermaid
flowchart LR
    cliente([Cliente]) <-->|WhatsApp| robo[Robô em Node.js]
    robo <-->|mensagens JSON| app[Vendaí em WPF]
    app <--> regras[Regras da loja em C#]
    regras <--> banco[(SQLite)]
```

Algumas decisões de que eu gosto:

- **O robô é um processo separado e preso.** Ele só acessa a própria pasta e a internet. Se cair, a loja continua vendendo.
- **As conversas ficam cifradas** com AES-256-GCM, e a chave é protegida pelo Windows.
- **O preço nunca vem da conversa.** O robô sempre recalcula a partir do cardápio.
- **O mesmo pedido não entra duas vezes**, mesmo se a internet ou o programa cair no meio.

## Rodar no seu computador

Você precisa do Windows 10 ou 11, do [.NET 10](https://dotnet.microsoft.com/download) e, para o robô, do [Node.js 26](https://nodejs.org).

```powershell
git clone https://github.com/panicq-dev/vendai.git
cd vendai
npm --prefix whatsapp ci --ignore-scripts
npm --prefix whatsapp run build
dotnet run --project src/StoreManager.Desktop
```

Na primeira vez, o programa pede um código de ativação, porque ele é vendido por licença. Para rodar os testes, não precisa:

```powershell
dotnet test --project tests/StoreManager.Tests
npm --prefix whatsapp test
```

## Quer saber mais?

- 📖 [Guia completo](docs/guia.md): como usar cada parte, a licença, o Pix e onde ficam os dados.
- 🤖 [Robô do WhatsApp](whatsapp/LEIA-ME.md): como ligar, limites e riscos.
- 📄 [Termos de uso](instalador/termos.txt).

<div align="center">
<br />
Feito com 💜 por <a href="https://github.com/panicq-dev">panicq-dev</a> para quem abre a loja todo dia.
</div>
