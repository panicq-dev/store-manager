// Cardápio publicado pelo Vendaí e as contas do pedido. O preço é sempre recalculado aqui, a partir
// do cardápio da loja: nada que venha da conversa decide quanto custa.

export const brl = v => Number(v || 0).toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' });

/** Lista plana de produtos, com a categoria de cada um. */
export function produtos(cardapio) {
  return (cardapio?.categorias || []).flatMap(c => (c.produtos || []).map(p => ({ ...p, categoria: c.nome })));
}

export function produto(cardapio, id) {
  return produtos(cardapio).find(p => String(p.id) === String(id));
}

/** Regra do grupo em poucas palavras (igual ao app). */
export function regra(g) {
  const partes = [];
  if (g.min === 1 && g.max === 1) partes.push('escolha 1');
  else if (g.min > 0 && g.max > 0) partes.push(`escolha de ${g.min} a ${g.max}`);
  else if (g.min > 0) partes.push(`escolha pelo menos ${g.min}`);
  else if (g.max > 0) partes.push(`até ${g.max}`);
  else partes.push('quantos quiser');
  if (g.gratis > 0) partes.push(`${g.gratis} grátis, depois cobra`);
  if (!g.min) partes.push('opcional');
  return partes.join(' · ');
}

/** Preço das escolhas: as primeiras `gratis` de cada grupo (na ordem em que foram escolhidas) não cobram. */
export function extra(grupos, escolhas) {
  let total = 0;
  (grupos || []).forEach((g, gi) => (escolhas?.[gi] || []).forEach((i, ordem) => {
    if (ordem >= (g.gratis || 0)) total += Number(g.itens[i]?.preco || 0);
  }));
  return total;
}

export function descrever(grupos, escolhas) {
  return (grupos || []).map((g, gi) => (escolhas?.[gi] || []).map(i => g.itens[i]?.nome).filter(Boolean).join(', '))
    .filter(Boolean).join(' · ');
}

/** O que falta escolher, ou null. */
export function problema(grupos, escolhas) {
  for (const [gi, g] of (grupos || []).entries()) {
    const n = (escolhas?.[gi] || []).length;
    if (n < (g.min || 0)) return g.min === 1 ? `Escolha o ${g.nome.toLowerCase()}.` : `Escolha pelo menos ${g.min} em ${g.nome}.`;
    if (g.max > 0 && n > g.max) return `Em ${g.nome}, dá para escolher até ${g.max}.`;
  }
  return null;
}

/** Itens do carrinho com preço conferido. Item que sumiu do cardápio (ou ficou inválido) sai. */
export function conferir(cardapio, carrinho) {
  const itens = [];
  for (const c of carrinho || []) {
    const p = produto(cardapio, c.pid);
    if (!p || problema(p.grupos, c.esc)) continue;
    const unit = Math.round((Number(p.preco) + extra(p.grupos, c.esc)) * 100) / 100;
    itens.push({ pid: p.id, nome: p.nome, opcoes: descrever(p.grupos, c.esc) || null, preco: unit, qtd: c.qtd || 1 });
  }
  return itens;
}

export function total(itens, taxa = 0) {
  return Math.round((itens.reduce((s, i) => s + i.preco * i.qtd, 0) + Number(taxa || 0)) * 100) / 100;
}
