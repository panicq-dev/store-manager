// Webhook da Meta: recebe as mensagens dos clientes e responde pela conversa do pedido.
import { createHmac, timingSafeEqual } from 'node:crypto';
import { sql, tabelas } from '../lib/db.js';
import { responder } from '../lib/bot.js';
import { brl } from '../lib/cardapio.js';
import { falar, legenda, mandar } from '../lib/conversa.js';
import { entrada } from '../lib/wa.js';

// Verificação do endereço, feita uma vez no painel da Meta.
export function GET(request) {
  const u = new URL(request.url);
  if (u.searchParams.get('hub.mode') === 'subscribe' && process.env.WA_VERIFY_TOKEN
      && u.searchParams.get('hub.verify_token') === process.env.WA_VERIFY_TOKEN)
    return new Response(u.searchParams.get('hub.challenge') || '', { status: 200 });
  return new Response('não', { status: 403 });
}

function assinaturaOk(corpo, assinatura) {
  const segredo = process.env.WA_APP_SECRET;
  if (!segredo || !assinatura?.startsWith('sha256=')) return false;
  const esperado = Buffer.from('sha256=' + createHmac('sha256', segredo).update(corpo).digest('hex'));
  const veio = Buffer.from(assinatura);
  return esperado.length === veio.length && timingSafeEqual(esperado, veio);
}

export async function POST(request) {
  const corpo = await request.text();
  if (!assinaturaOk(corpo, request.headers.get('x-hub-signature-256'))) return new Response('assinatura', { status: 401 });
  let dados;
  try { dados = JSON.parse(corpo); } catch { return new Response('ok'); }
  await tabelas();
  for (const entry of dados.entry || [])
    for (const change of entry.changes || []) {
      const v = change.value || {};
      if (!v.messages?.length) continue;
      try { await tratar(v); } catch (e) { console.error('webhook', e); }
    }
  return new Response('ok');
}

async function tratar(v) {
  const q = sql();
  const [loja] = await q`select * from wa_lojas where phone_id = ${v.metadata?.phone_number_id}`;
  if (!loja) return;
  // Com o Vendaí fechado (sem buscar pedidos há mais de 2 minutos), ninguém veria o pedido: o robô diz que está fechado.
  const ligado = loja.visto && Date.now() - new Date(loja.visto).getTime() < 2 * 60e3;
  const aberto = loja.aberto && !!ligado;
  const nomes = Object.fromEntries((v.contacts || []).map(c => [c.wa_id, c.profile?.name]));
  for (const msg of v.messages) {
    // A Meta pode mandar a mesma mensagem de novo: cada uma só é tratada uma vez.
    const nova = await q`insert into wa_msgs (id) values (${msg.id}) on conflict do nothing returning id`;
    if (!nova.length) continue;
    const ent = entrada(msg);
    if (!ent) continue;
    const cliente = msg.from;
    const [conv] = await q`insert into wa_conversas (loja_id, cliente, nome, atualizado) values (${loja.id}, ${cliente}, ${nomes[cliente] || null}, now())
      on conflict (loja_id, cliente) do update set nome = coalesce(excluded.nome, wa_conversas.nome), atualizado = now(),
        nao_lidas = case when wa_conversas.humano > now() then wa_conversas.nao_lidas + 1 else 0 end
      returning estado, coalesce(humano > now(), false) as humano`;
    await falar(loja.id, cliente, 'cliente', legenda(msg));
    // Alguém da loja está atendendo. Com o Vendaí fechado não tem ninguém: o robô volta e avisa.
    if (conv.humano && ligado) continue;
    const r = responder({ ...loja, aberto, taxa: Number(loja.taxa) }, conv.estado, ent, { nome: nomes[cliente] });
    await q`update wa_conversas set estado = ${JSON.stringify(r.estado)} where loja_id = ${loja.id} and cliente = ${cliente}`;
    // O cliente pediu uma pessoa: o robô se cala e o Vendaí avisa a loja.
    if (r.chamar) await q`update wa_conversas set humano = now() + interval '1 hour', nao_lidas = 1 where loja_id = ${loja.id} and cliente = ${cliente}`;
    for (const m of r.msgs) await mandar(loja, cliente, m);
    if (r.pedido) {
      const p = r.pedido;
      const [{ numero }] = await q`select coalesce(max(numero), 0) + 1 as numero from wa_pedidos where loja_id = ${loja.id}
        and (criado at time zone 'America/Sao_Paulo')::date = (now() at time zone 'America/Sao_Paulo')::date`;
      await q`insert into wa_pedidos (loja_id, numero, cliente, nome, tipo, endereco, pagamento, troco, itens, taxa, total)
              values (${loja.id}, ${numero}, ${cliente}, ${p.nome}, ${p.tipo}, ${p.endereco}, ${p.pagamento}, ${p.troco},
                      ${JSON.stringify(p.itens)}, ${p.taxa}, ${p.total})`;
      await mandar(loja, cliente, { kind: 'text',
        text: `Pedido *#${numero}* enviado para a ${loja.nome} (${brl(p.total)}). Assim que a loja aceitar, eu te aviso aqui. 🙌` });
    }
  }
}
