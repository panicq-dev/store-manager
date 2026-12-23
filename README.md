# Vendaí

Sistema simples para lojas de comida (açaiteria, pastelaria, lanchonete), que roda **só no computador da loja**, no Windows 10 ou 11. Não precisa de servidor. A internet só é usada se você ligar o Pix na tela ou a maquininha integrada.

## O que ele faz

- **Vender**: escolha Balcão, Mesa, Delivery ou Retirada, toque nos produtos (com foto) e receba em dinheiro (com troco), cartão ou Pix. Dá para **salvar o pedido para depois** e escrever uma **observação** em cada item (ex.: sem cebola).
- **Montar produto** (açaí, pastel...): no cadastro do produto, em "Montagem", crie grupos como Tamanho (escolhe 1), Complementos grátis (até 3) e Adicionais pagos, cada um com seu preço. Tem modelos prontos de açaí e pastel. Na venda, o produto mostra "Monte o seu": toque nas opções e o preço muda na hora.
- **Comandas**: na venda, "Lançar na comanda" pede o número e soma os itens na comanda. Em Pedidos aparecem as comandas abertas com o número grande, há quanto tempo estão abertas e o total. Digite o número e Enter para abrir e receber.
- **Clientes**: cadastro com telefone, endereço e observações. Na venda, digite o nome e escolha o cliente: a venda entra no **histórico** dele (quanto já gastou, o que mais pede).
- **Caixa**: abra com o troco da gaveta, anote quando colocar ou tirar dinheiro e feche contando a gaveta. O app mostra se bateu, sobrou ou faltou, e guarda os fechamentos anteriores.
- **Pedidos**: comandas abertas, pedidos guardados e as vendas do dia.
- **Produtos**: cadastre nome, foto, preço, descrição e categoria. Marque como "Popular" ou tire de venda.
- **Resumo**: quanto vendeu, ticket médio, mais vendidos, formas de pagamento e **gráficos** comparando com o período anterior (por hora ou por dia) e com os últimos 6 meses. Em **Comparar datas** dá para escolher quaisquer dois períodos e um horário (ex.: só a noite). Anote **despesas** para ver quanto sobrou.
- **Configurações** (engrenagem embaixo do menu, só para o administrador): nome da loja, **maquininha e Pix**, usuários (administrador ou funcionário) e cópia de segurança.

## Licença (mensalidade)

O sistema só abre com um código de ativação válido para aquele computador. Quando a mensalidade vence, ele **trava por completo** (só mostra a tela de ativação) até colar um código novo. Os dados da loja nunca são apagados, e a tela de ativação deixa salvar uma cópia deles.

- Na tela de ativação aparece o **código do computador** (ex.: `K7QM-2XPA-94HD`). O cliente manda esse código para você.
- Você gera o código de ativação no seu computador com a ferramenta `tools/StoreManager.Licenca`:
  - `dotnet run --project tools/StoreManager.Licenca -- chaves` (uma vez só): cria a chave privada em `%AppData%\StoreManagerLicenca`. Guarde uma cópia dela num lugar seguro e **nunca** coloque no GitHub. A chave pública vai em `src/StoreManager.Desktop/Services/LicenseKey.cs`.
  - `dotnet run --project tools/StoreManager.Licenca -- gerar "Nome da loja" CODIGO-DO-PC +1` gera um código que vale 1 mês (ou use uma data, ex.: `2027-01-31`).
- **Pelo celular:** o gerador é um arquivo só, `gerador/index.html`. Suba ele na Vercel (ou qualquer hospedagem de site) e abra no celular. Na primeira vez em cada aparelho: escolha a `chave-privada.pem` e cole o endereço do Neon. Os dois ficam só no aparelho; o arquivo não tem senha nenhuma dentro. A lista de lojas (loja, código do PC, vencimento e códigos enviados) fica no Neon, e as tabelas são criadas sozinhas. Sem internet, o código é gerado mesmo assim e vai para o banco depois.
- 5 dias antes de vencer aparece um aviso no topo. O cliente pode colar o código novo antes, em Configurações > Licença do sistema.
- Se alguém atrasar o relógio do Windows para enganar o vencimento, o sistema percebe e trava.

## Pedidos pelo WhatsApp

Robô que roda junto com o Vendaí: a loja lê um QR Code com o celular, o cliente pede pela conversa e o pedido aparece com som, para aceitar ou recusar. Não usa a API da Meta nem servidor. Detalhes e riscos em [whatsapp/LEIA-ME.md](whatsapp/LEIA-ME.md).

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
- Instalador: com o [Inno Setup 6](https://jrsoftware.org/isinfo.php) instalado, rode `build/publish-desktop.ps1 -Version 0.2.0`. Sai em `releases/Instalar-Vendai-0.2.0.exe`. As telas estão em `instalador/vendai.iss` e os termos em `instalador/termos.txt`.
