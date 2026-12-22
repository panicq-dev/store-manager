// O que o Vendaí (no PC da loja) usa: ligar o número, publicar o cardápio, buscar pedidos e responder.
// Cada loja tem uma chave própria, criada pelo app; aqui fica só o hash dela.
import { hash, limpar, sql, tabelas } from '../lib/db.js';
import { brl } from '../lib/cardapio.js';
import { acaoConversa, mandar } from '../lib/conversa.js';
import { lerLicenca } from '../lib/licenca.js';
import { acharNumero, assinarContas, confirmarCodigo, conferirNumero, criarNumero, pedirCodigo, registrar, telefoneBr } from '../lib/wa.js';

const json = (dados, status = 200) => Response.json(dados, { status });
const erro = (msg, status = 400) => json({ erro: msg }, status);

function chave(request) {
  const a = request.headers.get('authorization') || '';
  const t = a.startsWith('Bearer ') ? a.slice(7).trim() : '';
  return t.length >= 32 ? t : null;
}

async function lojaDa(request) {
  const t = chave(request);
  if (!t) return null;
  const [loja] = await sql()`select * from wa_lojas where token_hash = ${hash(t)}`;
  return loja || null;
}

export async function GET(request) {
  await tabelas();
  const loja = await lojaDa(request);
  if (!loja) return erro('Loja não conectada.', 401);
  const q = sql();
  await q`update wa_lojas set visto = now() where id = ${loja.id}`;
  if (Math.random() < 0.02) await limpar();
  const pedidos = await q`select id, numero, cliente, nome, tipo, endereco, pagamento, troco, itens, taxa, total, status, criado
                          from wa_pedidos where loja_id = ${loja.id} and status = 'novo' order by id`;
  const [{ esperando }] = await q`select count(*)::int as esperando from wa_conversas where loja_id = ${loja.id} and nao_lidas > 0 and humano > now()`;
  return json({ loja: { nome: loja.nome, numero: loja.numero, aberto: loja.aberto }, pedidos, esperando });
}

/** Passo 1: cadastra o número e pede o código. Se ele já é desta loja, liga direto (ex.: trocou de computador). */
async function pedirNumero(b, licenca, t) {
  const q = sql();
  const telefone = telefoneBr(b.telefone), nome = String(b.nome || '').trim().slice(0, 80);
  if (!telefone) return erro('Confira o telefone. Ele precisa ter o DDD.');
  if (nome.length < 3) return erro('O nome da loja precisa ter pelo menos 3 letras.');
  const [{ n }] = await q`select count(*)::int as n from wa_codigos where maquina = ${licenca.maquina} and criado > now() - interval '1 day'`;
  if (n >= 8) return erro('Muitos códigos pedidos hoje. Tente de novo amanhã.', 429);

  const atual = await acharNumero(telefone);
  if (atual?.code_verification_status === 'VERIFIED') {
    const [dona] = await q`select licenca from wa_lojas where phone_id = ${atual.id}`;
    const [meu] = await q`select id from wa_codigos where phone_id = ${atual.id} and maquina = ${licenca.maquina} and tentativas < 0`;
    if (dona ? dona.licenca !== licenca.cliente : !meu) return erro('Esse número já está ligado a outra loja.', 409);
    return ligar(atual.id, atual.display_phone_number, nome, licenca, t);
  }
  const phoneId = atual?.id || await criarNumero(telefone, nome);
  await q`insert into wa_codigos (maquina, phone_id) values (${licenca.maquina}, ${phoneId})`;
  await pedirCodigo(phoneId, !!b.ligacao);
  return json({ ok: true, phone_id: phoneId });
}

/** Passo 2: confere o código que chegou no telefone e liga o número. Só no computador que pediu o código. */
async function confirmarNumero(b, licenca, t) {
  const q = sql();
  const phoneId = String(b.phone_id || ''), codigo = String(b.codigo || '').replace(/\D/g, '');
  if (codigo.length !== 6) return erro('O código tem 6 números.');
  const [pedido] = await q`update wa_codigos set tentativas = tentativas + 1 where id = (
      select id from wa_codigos where maquina = ${licenca.maquina} and phone_id = ${phoneId} and criado > now() - interval '1 hour'
      order by id desc limit 1) and tentativas between 0 and 4 returning id`;
  if (!pedido) return erro('Esse código venceu. Peça outro.');
  await confirmarCodigo(phoneId, codigo);
  // -1 = este computador provou que o número é dele; se o próximo passo falhar, dá para repetir sem outro código.
  await q`update wa_codigos set tentativas = -1 where id = ${pedido.id}`;
  return ligar(phoneId, null, String(b.nome || '').trim().slice(0, 80) || 'Loja', licenca, t);
}

async function ligar(phoneId, numero, nome, licenca, t) {
  await registrar(phoneId);
  numero ??= (await conferirNumero(phoneId, process.env.WA_TOKEN)).numero;
  // wa_token vazio = usa o WA_TOKEN do servidor.
  await sql()`insert into wa_lojas (phone_id, wa_token, token_hash, nome, numero, licenca) values (${phoneId}, '', ${hash(t)}, ${nome}, ${numero}, ${licenca.cliente})
    on conflict (phone_id) do update set wa_token = '', token_hash = excluded.token_hash, nome = excluded.nome, numero = excluded.numero, licenca = excluded.licenca`;
  const assinadas = await assinarContas(process.env.WA_TOKEN, process.env.WA_WABA_ID);
  return json({ ok: true, conectado: true, numero,
    aviso: assinadas.length ? null : 'O número foi ligado, mas a Meta ainda não manda as mensagens dele. Confira o WA_WABA_ID e o WA_TOKEN na Vercel.' });
}

export async function POST(request) {
  await tabelas();
  const acao = new URL(request.url).searchParams.get('acao');
  let b;
  try { b = await request.json(); } catch { return erro('Corpo inválido.'); }
  const q = sql();

  if (acao === 'conectar') {
    const t = chave(request);
    if (!t) return erro('Chave da loja inválida.', 401);
    const phoneId = String(b.phone_id || '').trim(), waToken = String(b.wa_token || '').trim();
    if (!/^\d{5,30}$/.test(phoneId) || waToken.length < 20) return erro('Confira o ID do número e o token da Meta.');
    let info;
    try { info = await conferirNumero(phoneId, waToken); } catch (e) { return erro('A Meta não aceitou: ' + e.message); }
    const nome = String(b.nome || info.nome || 'Loja').slice(0, 80);
    // Quem prova ter o token da Meta desse número passa a mandar nele (troca a chave antiga, se houver).
    await q`insert into wa_lojas (phone_id, wa_token, token_hash, nome, numero) values (${phoneId}, ${waToken}, ${hash(t)}, ${nome}, ${info.numero})
            on conflict (phone_id) do update set wa_token = excluded.wa_token, token_hash = excluded.token_hash, nome = excluded.nome, numero = excluded.numero, licenca = null`;
    const waba = /^\d{5,30}$/.test(String(b.waba_id || '').trim()) ? String(b.waba_id).trim() : null;
    const assinadas = await assinarContas(waToken, waba).catch(() => []);
    return json({ ok: true, numero: info.numero, assinado: assinadas.length > 0,
      aviso: assinadas.length ? null : 'Não consegui ligar o webhook à conta do WhatsApp dessa loja. Preencha o "ID da conta do WhatsApp Business" e conecte de novo.' });
  }

  if (acao === 'numero' || acao === 'codigo') {
    const t = chave(request);
    if (!t) return erro('Chave da loja inválida.', 401);
    const licenca = lerLicenca(b.licenca);
    if (!licenca) return erro('A licença deste computador não vale para ligar o WhatsApp. Confira se ela está em dia.', 403);
    if (!process.env.WA_TOKEN || !process.env.WA_WABA_ID || !process.env.WA_APP_SECRET)
      return erro('Falta configurar WA_TOKEN, WA_WABA_ID ou WA_APP_SECRET na Vercel.', 500);
    try { return await (acao === 'numero' ? pedirNumero : confirmarNumero)(b, licenca, t); }
    catch (e) { return erro('A Meta não aceitou: ' + e.message); }
  }

  const loja = await lojaDa(request);
  if (!loja) return erro('Loja não conectada.', 401);

  if (acao === 'cardapio') {
    const cardapio = b.cardapio && Array.isArray(b.cardapio.categorias) ? b.cardapio : null;
    if (!cardapio) return erro('Cardápio inválido.');
    if (JSON.stringify(cardapio).length > 400_000) return erro('Cardápio grande demais.');
    await q`update wa_lojas set cardapio = ${JSON.stringify(cardapio)}, aberto = ${!!b.aberto}, entrega = ${b.entrega !== false},
            taxa = ${Math.max(0, Number(b.taxa) || 0)}, nome = ${String(b.nome || loja.nome).slice(0, 80)} where id = ${loja.id}`;
    return json({ ok: true });
  }

  if (acao === 'status') {
    const status = String(b.status);
    if (!['aceito', 'recusado', 'pronto', 'saiu'].includes(status)) return erro('Status inválido.');
    const [atual] = await q`select status from wa_pedidos where id = ${Number(b.id)} and loja_id = ${loja.id}`;
    if (!atual) return erro('Pedido não encontrado.', 404);
    // Repetir o mesmo aviso (ex.: o app não recebeu a resposta e tentou de novo) não manda outra mensagem.
    if (atual.status === status) return json({ ok: true, repetido: true });
    if (['aceito', 'recusado'].includes(status) && atual.status !== 'novo') return erro('Esse pedido já foi respondido.', 409);
    const [p] = await q`update wa_pedidos set status = ${status}, motivo = ${b.motivo ? String(b.motivo).slice(0, 200) : null}
                        where id = ${Number(b.id)} and loja_id = ${loja.id} returning numero, cliente, total, tipo`;
    const texto = {
      aceito: `✅ A ${loja.nome} aceitou seu pedido *#${p.numero}* (${brl(p.total)}). Já estamos preparando!`,
      recusado: `😕 A ${loja.nome} não conseguiu aceitar seu pedido *#${p.numero}*.${b.motivo ? ` Motivo: ${b.motivo}` : ''}`,
      pronto: `🛍️ Seu pedido *#${p.numero}* está pronto para retirar na ${loja.nome}.`,
      saiu: `🛵 Seu pedido *#${p.numero}* saiu para entrega!`
    }[status];
    try { await mandar(loja, p.cliente, { kind: 'text', text: texto }); }
    catch (e) { return json({ ok: true, aviso: 'Pedido atualizado, mas a mensagem não foi: ' + e.message }); }
    return json({ ok: true });
  }

  const r = await acaoConversa(acao, b, loja);
  if (r) return r.erro ? erro(r.erro, r.status) : json(r);
  return erro('Ação desconhecida.');
}
