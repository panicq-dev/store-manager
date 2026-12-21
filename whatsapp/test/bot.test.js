import { test } from 'node:test';
import assert from 'node:assert/strict';
import { responder } from '../lib/bot.js';
import { payload } from '../lib/wa.js';

const loja = {
  nome: 'Açaí da Vila', aberto: true, entrega: true, taxa: 5,
  cardapio: { categorias: [
    { nome: 'Açaí', produtos: [{ id: 1, nome: 'Açaí no copo', preco: 12, grupos: [
      { nome: 'Tamanho', min: 1, max: 1, gratis: 0, itens: [{ nome: '300 ml', preco: 0 }, { nome: '500 ml', preco: 6 }] },
      { nome: 'Complementos', min: 0, max: 3, gratis: 2, itens: [{ nome: 'Granola', preco: 2 }, { nome: 'Banana', preco: 2 }, { nome: 'Nutella', preco: 5 }] }
    ] }] },
    { nome: 'Bebidas', produtos: Array.from({ length: 12 }, (_, i) => ({ id: 100 + i, nome: `Bebida ${i}`, preco: 5, grupos: [] })) }
  ] }
};

function conversa(passos) {
  let estado = null, ultimo;
  for (const p of passos) {
    ultimo = responder(loja, estado, typeof p === 'string' && !p.includes(':') && !['ok', 'mais', 'fim', 'entrega', 'retirada', 'pix', 'dinheiro', 'confirmar', 'tirar', 'voltar'].includes(p)
      ? { type: 'text', text: p } : { type: 'reply', id: p }, { nome: 'Maria Silva' });
    estado = ultimo.estado;
    for (const m of ultimo.msgs) payload('5511999999999', m); // tem que virar mensagem válida
  }
  return ultimo;
}

test('pedido completo com montagem, entrega e troco', () => {
  const r = conversa(['oi', 'c:0', 'p:1', 'o:1', 'o:2', 'o:0', 'o:1', 'fim', 'entrega', 'Rua das Flores, 123, Centro', 'dinheiro', '100', 'confirmar']);
  assert.ok(r.pedido);
  // 12 + 6 (500 ml) + complementos: Nutella e Granola grátis, Banana paga 2 => 20; + entrega 5
  assert.equal(r.pedido.itens[0].preco, 20);
  assert.equal(r.pedido.itens[0].opcoes, '500 ml · Nutella, Granola, Banana');
  assert.equal(r.pedido.total, 25);
  assert.equal(r.pedido.troco, 'R$\u00a0100,00');
  assert.equal(r.pedido.nome, 'Maria Silva');
  assert.equal(r.estado.etapa, 'inicio');
});

test('lista longa tem página e respeita 10 linhas', () => {
  const r = conversa(['oi', 'c:1']);
  const rows = r.msgs[0].rows;
  assert.ok(rows.length <= 10);
  assert.ok(rows.some(x => x.id === 'pg:1'));
  const r2 = responder(loja, r.estado, { type: 'reply', id: 'pg:1' });
  assert.ok(r2.msgs[0].rows.some(x => x.id === 'p:111'));
});

test('retirada com pix, pular complemento e tirar item', () => {
  const r = conversa(['oi', 'c:0', 'p:1', 'o:0', 'ok', 'mais', 'c:1', 'p:100', 'tirar', 'fim', 'retirada', 'pix', 'confirmar']);
  assert.equal(r.pedido.total, 12);
  assert.equal(r.pedido.tipo, 'retirada');
  assert.equal(r.pedido.endereco, null);
});

test('loja fechada não anota pedido', () => {
  const r = responder({ ...loja, aberto: false }, null, { type: 'text', text: 'oi' });
  assert.match(r.msgs[0].text, /fechada/);
});

test('cancelar a qualquer hora', () => {
  const r = conversa(['oi', 'c:0', 'cancelar']);
  assert.equal(r.estado.etapa, 'inicio');
  assert.match(r.msgs[0].text, /cancelado/);
});

test('preço vem do cardápio, não da conversa', () => {
  let r = conversa(['oi', 'c:1', 'p:100', 'fim', 'retirada', 'pix']);
  const caro = structuredClone(loja); caro.cardapio.categorias[1].produtos[0].preco = 9;
  r = responder(caro, r.estado, { type: 'reply', id: 'confirmar' });
  assert.equal(r.pedido.total, 9);
});
