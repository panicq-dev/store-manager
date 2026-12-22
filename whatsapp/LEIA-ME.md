# Robô de pedidos pelo WhatsApp (Vendaí)

O cliente manda um "oi" para o número da loja. O robô mostra o cardápio em listas, monta o produto (tamanho, complementos, adicionais), pergunta entrega ou retirada, endereço e pagamento, e manda o pedido para o Vendaí. No PC da loja o pedido aparece numa faixa verde, com som. A loja aceita ou recusa e o cliente é avisado na hora.

Usa a API oficial do WhatsApp da Meta (sem risco de bloqueio do número). A Meta cobra por mensagem desde 1/10/2026; veja os preços em developers.facebook.com/documentation/business-messaging/whatsapp/pricing.

## Em cada loja (na instalação)

1. No Vendaí: **Configurações > Loja > Pedidos pelo WhatsApp > Configurar**.
2. Digite o telefone da loja e toque em **Receber código por SMS** (telefone fixo: por ligação).
3. Digite o código. Pronto: o cardápio vai sozinho e a loja já recebe pedidos.

Teste mandando "oi" de outro celular.

Antes de ir, confira:

- O número **não pode estar em uso no aplicativo do WhatsApp**. Se estiver, a conta dele no aplicativo precisa ser apagada antes (Configurações > Conta > Apagar conta), e as conversas se perdem. O mais tranquilo é usar um chip só para os pedidos.
- Quem está com o telefone da loja precisa estar por perto para ler o código.
- O Vendaí precisa estar ativado naquele computador: o servidor só aceita quem tem licença em dia.

Trocou o computador da loja? Ative o Vendaí com o **mesmo nome de cliente** na licença e repita o passo 2. O número volta sem pedir código. Por isso, não use o mesmo nome em licenças de lojas diferentes.

## Uma vez só (antes da primeira loja)

### 1. Meta

1. Em developers.facebook.com: **Meus apps > Criar app**, tipo **Empresa**, e adicione o produto **WhatsApp**.
2. Em **WhatsApp > Configuração da API**, anote a **Identificação da conta do WhatsApp Business** (`WA_WABA_ID`).
3. Em **Configurações do app > Básico**, copie a **Chave secreta do app** (`WA_APP_SECRET`).
4. Em business.facebook.com, **Configurações do negócio > Usuários do sistema**: crie um usuário administrador, dê a ele acesso à conta do WhatsApp e **gere um token** sem validade, com `whatsapp_business_messaging` e `whatsapp_business_management` (`WA_TOKEN`).
5. Cadastre uma forma de pagamento na conta do WhatsApp Business. As mensagens de todas as lojas dessa conta são cobradas nela.

### 2. Vercel

1. **Add New > Project**, escolha o repositório `store-manager` e em **Root Directory** coloque `whatsapp`.
2. Em **Environment Variables**, crie `WA_WABA_ID`, `WA_APP_SECRET`, `WA_TOKEN` e mais duas:
   - `DATABASE_URL`: um banco Neon **só para o robô**. Não use o do gerador de códigos: aqui ficam telefones e endereços de clientes.
   - `WA_VERIFY_TOKEN`: uma palavra que você inventa.
3. **Deploy** e anote o endereço.

### 3. Webhook

Na Meta, em **WhatsApp > Configuração > Webhook**: URL `https://whatsapp-vendai.vercel.app/api/whatsapp`, token de verificação igual ao `WA_VERIFY_TOKEN`, **Verificar e salvar**, e assine o campo **messages**.

### 4. Publicar o app na Meta

Sem publicar, nenhum pedido de verdade chega. Em **Configurações do app > Básico**, preencha a política de privacidade com `https://whatsapp-vendai.vercel.app/privacidade` e a exclusão de dados com `https://whatsapp-vendai.vercel.app/privacidade#exclusao`, escolha a categoria e salve. Depois, no menu **Publicar**, publique.

### 5. Endereço no Vendaí

O endereço `https://whatsapp-vendai.vercel.app` já está em `WhatsAppServer`, no arquivo `src/StoreManager.Desktop/Services/AppInfo.cs`. Se ele mudar, troque ali e gere o instalador de novo.

## Limites da Meta

- Uma conta nova começa com **2 números** e sobe para 20 com a empresa verificada ou com o uso.
- Colocar na sua conta números que são de **outras empresas** (seus clientes) é o caminho que a Meta reserva para **Tech Providers**: empresa verificada, análise do app e cada cliente com a conta e o pagamento dele. Sem isso, ela pode recusar o nome de exibição ou limitar a conta. Veja developers.facebook.com/documentation/business-messaging/whatsapp/solution-providers/get-started-for-tech-providers.
- Se o número já estiver em outra conta da Meta ligada ao seu app, use **Usar um número que já está na Meta** na mesma tela, com a identificação do número, a da conta e o token.

A loja pode assumir a conversa em **Pedidos > Conversas**: o robô para naquela conversa e volta sozinho 1 hora depois da última resposta da loja, ou quando ela tocar em **Devolver ao robô**. O cliente também chama alguém mandando "atendente". Fotos e áudios aparecem só como aviso, sem abrir.

O Vendaí precisa estar aberto: fechado por mais de 2 minutos, o robô avisa o cliente que a loja não está recebendo pedidos. O cliente pode mandar "cancelar" (desiste) ou "menu" (começa de novo).

## Dados

O servidor guarda só o necessário: pedidos por 30 dias e conversas (com as mensagens) por 2 dias, depois apaga. O preço é sempre recalculado pelo cardápio da loja.

Testes da conversa: `npm test` nesta pasta.
