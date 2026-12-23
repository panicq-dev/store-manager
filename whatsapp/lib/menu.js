// As listas e botões do robô viram texto com números: "1. Açaí". O cliente responde com o número.

export function emTexto(m) {
  if (m.kind === 'text') return { texto: m.text, opcoes: [] };
  const linhas = m.rows || m.buttons;
  const pedeNumero = /número[^\n]*:$/.test(m.body); // o texto já disse para mandar o número
  return {
    texto: `${m.body}\n\n${linhas.map((l, i) => `${i + 1}. ${l.title}${l.desc ? ` · ${l.desc}` : ''}`).join('\n')}${pedeNumero ? '' : '\n\nResponda com o número.'}`,
    opcoes: linhas.map(l => ({ id: l.id, title: l.title }))
  };
}

const limpo = t => t.toLowerCase().normalize('NFD').replace(/[^a-z0-9 ]/g, '').trim();

/** O que o cliente escolheu nas últimas opções: pelo número ("2", "opção 2") ou pelo nome ("pix"). Senão, texto livre. */
export function escolha(texto, opcoes = []) {
  const n = /^\s*(?:op[cç][aã]o|n[uú]mero)?\s*(\d{1,2})\s*[.)]?\s*$/i.exec(texto)?.[1];
  const o = n ? opcoes[Number(n) - 1] : opcoes.find(x => limpo(x.title) && limpo(x.title) === limpo(texto));
  return o ? { type: 'reply', id: o.id } : { type: 'text', text: texto };
}
