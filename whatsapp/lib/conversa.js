// As conversas que a loja vê no Vendaí. Enquanto alguém da loja está atendendo, o robô fica calado.
import { sql } from './db.js';
import { enviar } from './wa.js';

/** Manda a mensagem e guarda na conversa. de: 'robo' ou 'loja'. */
export async function mandar(loja, cliente, m, de = 'robo') {
  await enviar(loja, cliente, m);
  await falar(loja.id, cliente, de, m.text || m.body);
}

export const falar = (lojaId, cliente, de, texto) =>
  sql()`insert into wa_falas (loja_id, cliente, de, texto) values (${lojaId}, ${cliente}, ${de}, ${String(texto).slice(0, 4096)})`;

const TIPOS = { image: 'foto', audio: 'áudio', video: 'vídeo', document: 'documento', sticker: 'figurinha', location: 'localização', contacts: 'contato' };

/** O que o cliente mandou, como a loja vai ler. */
export function legenda(msg) {
  const r = msg.interactive?.list_reply || msg.interactive?.button_reply;
  return msg.text?.body || r?.title || msg.button?.text || `[${TIPOS[msg.type] || 'mensagem'}: não dá para abrir aqui]`;
}

/** Ações do Vendaí nas conversas. Devolve null se a ação não for daqui, { erro, status } ou os dados. */
export async function acaoConversa(acao, b, loja) {
  const q = sql(), cliente = String(b.cliente || '');

  if (acao === 'conversas')
    return { conversas: await q`select c.cliente, c.nome, c.atualizado, c.nao_lidas as "naoLidas", coalesce(c.humano > now(), false) as humano,
        (select texto from wa_falas f where f.loja_id = c.loja_id and f.cliente = c.cliente order by f.id desc limit 1) as ultima
      from wa_conversas c where c.loja_id = ${loja.id} order by (c.nao_lidas > 0) desc, c.atualizado desc limit 100` };

  if (acao === 'conversa') {
    const [c] = await q`update wa_conversas set nao_lidas = 0 where loja_id = ${loja.id} and cliente = ${cliente}
                        returning coalesce(humano > now(), false) as humano`;
    if (!c) return { erro: 'Conversa não encontrada.', status: 404 };
    const falas = await q`select id, de, texto, criado from wa_falas where loja_id = ${loja.id} and cliente = ${cliente} order by id desc limit 100`;
    return { humano: c.humano, falas: falas.reverse() };
  }

  if (acao === 'assumir') {
    const [c] = await q`update wa_conversas set humano = case when ${!!b.humano} then now() + interval '1 hour' end, nao_lidas = 0
                        where loja_id = ${loja.id} and cliente = ${cliente} returning cliente`;
    return c ? { ok: true } : { erro: 'Conversa não encontrada.', status: 404 };
  }

  if (acao === 'responder') {
    const texto = String(b.texto || '').trim();
    if (!texto || texto.length > 4096) return { erro: 'Escreva uma mensagem de até 4.096 letras.' };
    // Regra da Meta: texto livre só até 24 horas depois da última mensagem do cliente.
    const [ult] = await q`select id from wa_falas where loja_id = ${loja.id} and cliente = ${cliente} and de = 'cliente'
                          and criado > now() - interval '24 hours' limit 1`;
    if (!ult) return { erro: 'O cliente não escreve há mais de 24 horas, e o WhatsApp só deixa responder dentro desse prazo.', status: 409 };
    // Cala o robô antes de mandar, para os dois não falarem juntos.
    await q`update wa_conversas set humano = now() + interval '1 hour', nao_lidas = 0 where loja_id = ${loja.id} and cliente = ${cliente}`;
    try { await mandar(loja, cliente, { kind: 'text', text: texto }, 'loja'); }
    catch (e) { return { erro: 'A mensagem não foi: ' + e.message, status: 502 }; }
    return { ok: true };
  }
  return null;
}
