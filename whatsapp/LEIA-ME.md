# Robô de pedidos pelo WhatsApp (Vendaí)

O cliente manda um "oi" para o número da loja. O robô mostra o cardápio com números, monta o produto, pergunta entrega ou retirada, endereço e pagamento, e o pedido aparece no Vendaí com som. A loja aceita ou recusa e o cliente é avisado na conversa.

Roda dentro do computador da loja, junto com o Vendaí. Não usa a API da Meta, servidor nem banco na internet, e não cobra por mensagem.

## Em cada loja

1. No Vendaí: **Configurações > Loja > Pedidos pelo WhatsApp > Configurar**.
2. No celular da loja: **WhatsApp > Aparelhos conectados > Conectar um aparelho**, e aponte para o QR Code.

Teste mandando "oi" de outro celular.

## Bom saber

- **Não é oficial.** Usa a biblioteca [Baileys](https://github.com/WhiskeySockets/Baileys), que se liga como um aparelho conectado. O WhatsApp pode bloquear o número. O robô só responde a quem escreveu primeiro; não use para disparo de mensagens.
- **Só atende com o Vendaí aberto.** Mensagem com mais de 10 minutos fica em Conversas, e a loja é avisada, mas o robô não responde.
- **Responde todo mundo que escrever** para o número (menos grupos). Use o número da loja, não um pessoal.
- **Assumir a conversa:** responda pelo celular ou por **Pedidos > Conversas**. O robô fica calado com aquele cliente por 1 hora, ou até alguém devolver a conversa.
- As conversas ficam em `%LOCALAPPDATA%\StoreManager\whatsapp` e são apagadas depois de 30 dias. Sessão, nomes, mensagens e pedidos ficam cifrados (AES-256), com a chave presa ao usuário do Windows. O telefone do cliente não é cifrado. Trocou de PC ou de usuário? Leia o QR Code de novo.
- O robô roda preso: só acessa a pasta dele e a internet. Ele para em 40 respostas por cliente a cada 10 minutos e aceita até 3 pedidos esperando por cliente.
- **Para reduzir o risco de bloqueio:** uma resposta para cada mensagem, no máximo uma mensagem por segundo no número todo, "digitando" antes de responder, silêncio para quem mandar *parar* (volta com *menu*) e uma pessoa chamada depois de 3 respostas que ele não entendeu. Nada disso garante que o número não seja bloqueado.
- Sem internet, os avisos ao cliente ficam guardados por até 6 horas e saem quando ela volta.
- Se a loja muda preço ou produto no meio de um pedido, o cliente vê a mudança antes de confirmar.
- Quando o WhatsApp muda algo, o robô pode parar até sair uma versão nova da biblioteca.

## Desenvolvimento

Precisa do Node 26 ou mais novo.

```
npm ci --ignore-scripts
npm test
npm run build
```

O `build` cria `dist/` (o robô num arquivo só e o `node.exe`), que o projeto do app copia para a pasta `whatsapp` ao lado do `StoreManager.exe`. Sem ele, o app compila, mas o robô não liga. O `publish-desktop.ps1` e o GitHub Actions já montam sozinhos.

Atualize a `baileys` só pelo pacote oficial `baileys`: há muitas cópias com código malicioso no npm.
