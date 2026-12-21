// Envio pela API oficial do WhatsApp (Cloud API da Meta).
import { createHmac } from 'node:crypto';

export const GRAPH = 'https://graph.facebook.com/v26.0';

/** Converte a mensagem do robô no formato da Meta. */
export function payload(to, m) {
  const base = { messaging_product: 'whatsapp', recipient_type: 'individual', to };
  if (m.kind === 'text') return { ...base, type: 'text', text: { body: m.text, preview_url: false } };
  if (m.kind === 'buttons') return { ...base, type: 'interactive', interactive: { type: 'button', body: { text: m.body.slice(0, 1024) },
    action: { buttons: m.buttons.map(b => ({ type: 'reply', reply: { id: b.id, title: b.title } })) } } };
  if (m.kind === 'list') return { ...base, type: 'interactive', interactive: { type: 'list', body: { text: m.body.slice(0, 4096) },
    action: { button: m.button, sections: [{ title: 'Opções', rows: m.rows.map(r => r.desc ? { id: r.id, title: r.title, description: r.desc } : { id: r.id, title: r.title }) }] } } };
  throw new Error('mensagem desconhecida');
}

export async function enviar(loja, to, m) {
  const r = await fetch(`${GRAPH}/${loja.phone_id}/messages`, {
    method: 'POST',
    headers: { Authorization: `Bearer ${loja.wa_token || process.env.WA_TOKEN}`, 'Content-Type': 'application/json' },
    body: JSON.stringify(payload(to, m))
  });
  if (!r.ok) throw new Error(`WhatsApp ${r.status}: ${(await r.text()).slice(0, 300)}`);
}

/** Confere se o token da Meta manda nesse número. Devolve o número formatado. */
export async function conferirNumero(phoneId, token) {
  const r = await fetch(`${GRAPH}/${encodeURIComponent(phoneId)}?fields=display_phone_number,verified_name`, {
    headers: { Authorization: `Bearer ${token}` }
  });
  const j = await r.json().catch(() => ({}));
  if (!r.ok) throw new Error(j?.error?.message || `A Meta recusou (${r.status}).`);
  return { numero: j.display_phone_number, nome: j.verified_name };
}

/** Entrada do cliente no formato que o robô entende (ou null se não for algo que o robô trate). */
export function entrada(msg) {
  if (msg.type === 'text') return { type: 'text', text: msg.text?.body || '' };
  if (msg.type === 'interactive') {
    const r = msg.interactive?.list_reply || msg.interactive?.button_reply;
    return r ? { type: 'reply', id: r.id } : null;
  }
  if (msg.type === 'button') return { type: 'text', text: msg.button?.text || '' };
  return { type: 'text', text: '' };
}

/** Contas do WhatsApp (WABA) que o token alcança, lidas do próprio token. */
export async function contasDoToken(token) {
  const r = await fetch(`${GRAPH}/debug_token?input_token=${encodeURIComponent(token)}`, { headers: { Authorization: `Bearer ${token}` } });
  const j = await r.json().catch(() => ({}));
  const scopes = j?.data?.granular_scopes || [];
  return [...new Set(scopes.filter(s => String(s.scope).startsWith('whatsapp_business')).flatMap(s => s.target_ids || []))];
}

/**
 * Sem isso a Meta não manda as mensagens dessa conta para o webhook: cada conta do WhatsApp precisa
 * "assinar" o app. Devolve as contas assinadas.
 */
export async function assinarContas(token, wabaId) {
  const contas = wabaId ? [String(wabaId)] : await contasDoToken(token).catch(() => []);
  const ok = [];
  for (const id of contas) {
    const r = await fetch(`${GRAPH}/${encodeURIComponent(id)}/subscribed_apps`, { method: 'POST', headers: { Authorization: `Bearer ${token}` } });
    if (r.ok) ok.push(id);
  }
  return ok;
}

// ---------- Cadastro do número por SMS, na conta do WhatsApp do dono do servidor ----------

async function graph(caminho, params) {
  const r = await fetch(`${GRAPH}/${caminho}`, {
    method: params ? 'POST' : 'GET',
    headers: { Authorization: `Bearer ${process.env.WA_TOKEN}`, 'Content-Type': 'application/json' },
    body: params && JSON.stringify(params)
  });
  const j = await r.json().catch(() => ({}));
  if (r.ok) return j;
  const e = new Error(j?.error?.error_user_msg || j?.error?.message || `A Meta recusou (${r.status}).`);
  e.code = j?.error?.code;
  throw e;
}

/** "(11) 99999-0000" vira "5511999990000"; null se não for um telefone do Brasil com DDD. */
export function telefoneBr(texto) {
  let d = String(texto || '').replace(/\D/g, '');
  if (d.length > 11 && d.startsWith('55')) d = d.slice(2);
  return /^[1-9][1-9]\d{8,9}$/.test(d) ? '55' + d : null;
}

/** A Meta às vezes mostra o celular sem o nono dígito: compara DDD e os últimos 8. */
export const mesmoTelefone = (a, b) => {
  const c = t => { const d = String(t || '').replace(/\D/g, ''); return d.slice(0, 4) + d.slice(-8); };
  return c(a) === c(b);
};

/** O número na conta do dono: { id, display_phone_number, code_verification_status, status } ou undefined. */
export async function acharNumero(telefone) {
  let depois = '';
  do {
    const j = await graph(`${process.env.WA_WABA_ID}/phone_numbers?fields=id,display_phone_number,code_verification_status,status&limit=100${depois && `&after=${encodeURIComponent(depois)}`}`);
    const n = (j.data || []).find(x => mesmoTelefone(x.display_phone_number, telefone));
    if (n) return n;
    depois = j.paging?.next ? j.paging.cursors?.after || '' : '';
  } while (depois);
}

export const criarNumero = async (telefone, nome) =>
  (await graph(`${process.env.WA_WABA_ID}/phone_numbers`, { cc: '55', phone_number: telefone.slice(2), verified_name: nome })).id;

export const pedirCodigo = (phoneId, ligacao) =>
  graph(`${phoneId}/request_code`, { code_method: ligacao ? 'VOICE' : 'SMS', language: 'pt_BR' });

export const confirmarCodigo = (phoneId, codigo) => graph(`${phoneId}/verify_code`, { code: codigo });

/** Liga o número à API. O PIN sai sempre igual para o mesmo número, então dá para repetir sem guardar nada. */
export async function registrar(phoneId) {
  const h = createHmac('sha256', process.env.WA_APP_SECRET).update('pin:' + phoneId).digest();
  try {
    await graph(`${phoneId}/register`, { messaging_product: 'whatsapp', pin: String(h.readUInt32BE(0) % 1_000_000).padStart(6, '0') });
  } catch (e) {
    if (e.code === 133005) throw new Error('Esse número tem a confirmação em duas etapas ligada. Desligue no Gerenciador do WhatsApp e tente de novo.');
    throw e;
  }
}
