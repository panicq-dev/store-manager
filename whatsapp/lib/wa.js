// Envio pela API oficial do WhatsApp (Cloud API da Meta).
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
    headers: { Authorization: `Bearer ${loja.wa_token}`, 'Content-Type': 'application/json' },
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
