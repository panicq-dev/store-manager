# Robô de pedidos pelo WhatsApp (Vendaí)

O cliente manda um "oi" para o número da loja. O robô mostra o cardápio em listas, monta o produto (tamanho, complementos, adicionais), pergunta entrega ou retirada, endereço e pagamento, e manda o pedido para o Vendaí. No PC da loja o pedido aparece numa faixa verde, com som. A loja aceita ou recusa e o cliente é avisado na hora.

Usa a API oficial do WhatsApp da Meta (sem risco de bloqueio do número). A Meta cobra por mensagem desde 1/10/2026; veja os preços em developers.facebook.com/documentation/business-messaging/whatsapp/pricing.

## 1. Subir o servidor na Vercel

1. Na Vercel: **Add New > Project**, escolha o repositório `store-manager` e em **Root Directory** coloque `whatsapp`.
2. Em **Environment Variables**, crie:
   - `DATABASE_URL`: o endereço de um banco Neon **só para o robô** (crie um projeto novo no Neon). Não use o banco do gerador de códigos: aqui ficam os tokens da Meta e os telefones e endereços dos clientes.
   - `WA_VERIFY_TOKEN`: uma palavra que você inventa (ex.: `vendai-123`). Vai ser usada no passo 3.
   - `WA_APP_SECRET`: a chave secreta do app da Meta (passo 2).
3. **Deploy**. Anote o endereço, ex.: `https://vendai-whatsapp.vercel.app`.

## 2. Criar o app na Meta

1. Em developers.facebook.com: **Meus apps > Criar app**, tipo **Empresa**, e adicione o produto **WhatsApp**.
2. Em **WhatsApp > Configuração da API**: adicione o número da loja. Ele não pode estar ao mesmo tempo no aplicativo WhatsApp comum. Para testar, dá para usar o número de teste da Meta e cadastrar o seu celular em "Para".
3. Anote a **Identificação do número de telefone** (Phone number ID).
4. Em **Configurações do app > Básico**, copie a **Chave secreta do app** para o `WA_APP_SECRET` da Vercel (e faça o Redeploy).
5. Token permanente: em business.facebook.com, **Configurações do negócio > Usuários do sistema**, crie um usuário administrador, **Gerar token** para o seu app, sem validade, com as permissões `whatsapp_business_messaging` e `whatsapp_business_management`. Dê a ele acesso à conta do WhatsApp da loja.
6. Cadastre uma forma de pagamento na conta do WhatsApp Business (as mensagens são cobradas).

## 3. Ligar o webhook

Em **WhatsApp > Configuração > Webhook**:

- URL de retorno: `https://SEU-ENDERECO.vercel.app/api/whatsapp`
- Token de verificação: o mesmo `WA_VERIFY_TOKEN`
- Clique em **Verificar e salvar** e assine o campo **messages**.

## 4. Ligar no Vendaí

Engrenagem > **Pedidos pelo WhatsApp > Configurar**: cole o endereço da Vercel, a identificação do número e o token permanente, e clique em **Conectar**. Ao conectar, o servidor também liga o webhook à conta do WhatsApp da loja (`subscribed_apps`); sem isso a Meta não manda as mensagens. Se ele não conseguir achar a conta pelo token, o Vendaí pede a **Identificação da conta do WhatsApp Business** (fica na mesma tela da Meta). O cardápio da aba Produtos vai sozinho para o robô (e é reenviado quando muda).

Teste mandando "oi" de outro celular. O Vendaí precisa estar aberto: com ele fechado por mais de 2 minutos, o robô avisa o cliente que a loja não está recebendo pedidos.

Comandos do cliente: "cancelar" (desiste), "menu" (começa de novo).

## Outras lojas (clientes seus)

O mesmo servidor atende todas as lojas: cada número fica ligado a uma loja e a um Vendaí.

- Uma conta nova da Meta começa com **2 números** e pode subir até 20.
- Para atender números que estão na conta de **outra empresa** (seus clientes), a Meta exige que você seja **Tech Provider**: verificação da empresa, análise do app e acesso avançado às permissões `whatsapp_business_messaging` e `whatsapp_business_management`. Veja developers.facebook.com/documentation/business-messaging/whatsapp/solution-providers/get-started-for-tech-providers.

Cada loja usa o número dela. O número precisa estar numa conta do WhatsApp Business ligada ao **seu** app da Meta, e o seu usuário do sistema precisa ter acesso a ela (o servidor confere a assinatura do seu app, então não dá para cada loja usar um app próprio). No Vendaí da loja, coloque o mesmo endereço da Vercel com o número e o token dela.

## Dados

O servidor guarda só o necessário: pedidos por 30 dias e conversas por 2 dias, depois apaga. O preço é sempre recalculado pelo cardápio da loja.

Testes da conversa: `npm test` nesta pasta.
