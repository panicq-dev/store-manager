# Configuração e hospedagem

## Variáveis da API

| Variável | Obrigatória | Descrição |
|---|---|---|
| `ConnectionStrings__Default` | sim | Conexão do PostgreSQL (Neon). Use `SSL Mode=Require`. |
| `Jwt__Key` | sim em produção | Chave de assinatura dos logins, com 32+ caracteres aleatórios. Trocar a chave desloga todos. |
| `Jwt__ExpirationHours` | não | Duração do login (padrão 14 h, um turno). |
| `Store__TimeZone` | não | Fuso da loja (padrão `America/Sao_Paulo`). Define o "dia" dos relatórios. |
| `Database__MigrateOnStartup` | não | `true` (padrão) aplica as migrations ao subir. |

Em desenvolvimento, sem `Jwt__Key`, a API gera uma chave temporária (os logins caem a cada reinício).

## Neon

1. Crie o projeto e o banco no painel do Neon (região São Paulo, `sa-east-1`, deixa a API mais rápida).
2. Em *Connection Details*, escolha o formato **.NET** ou monte assim:
   `Host=ep-xxx.sa-east-1.aws.neon.tech;Database=neondb;Username=neondb_owner;Password=...;SSL Mode=Require`
3. Prefira o endpoint direto (sem `-pooler`) para a API, que já mantém seu próprio pool de conexões.
4. O plano gratuito suspende o banco ociosos; a API tenta reconectar sozinha (retry), então a primeira requisição depois de um tempo parado pode demorar alguns segundos.

## Onde hospedar a API

Qualquer serviço que rode .NET 10 ou Docker serve. A imagem fica em `src/StoreManager.Api/Dockerfile`:

```bash
docker build -f src/StoreManager.Api/Dockerfile -t storemanager-api .
docker run -p 8080:8080 -e ConnectionStrings__Default="..." -e Jwt__Key="..." storemanager-api
```

Opções comuns: Azure App Service, Render, Railway, Fly.io ou uma VPS. Use HTTPS no endereço público e informe esse endereço no app desktop (tela de login > Configurar servidor, ou Configurações).

Para conferir se está no ar: `GET /health` responde `Healthy` quando a API alcança o banco.

## Modo offline do desktop

- O app guarda o cardápio, os dados da loja e as credenciais (com hash) de quem já entrou naquele computador em `%LocalAppData%\StoreManager\cache.db`.
- Sem conexão, libera **venda rápida de balcão**; pedidos de mesa/delivery e o caixa precisam do servidor.
- As vendas offline ficam numa fila e são enviadas quando a conexão volta. O envio é idempotente: repetir não duplica.
- Se o login foi feito offline, saia e entre de novo quando a internet voltar para liberar o envio.

## Impressoras

- Instale a impressora no Windows (driver da fabricante ou "Generic / Text Only") e escolha o nome em Configurações. Para impressora de rede, digite `ip:9100`.
- Se a acentuação sair errada, troque a code page entre PC850 e PC860.
