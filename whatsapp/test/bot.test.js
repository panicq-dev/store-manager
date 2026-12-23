import { test } from 'node:test';
import assert from 'node:assert/strict';
import { responder, valor } from '../lib/bot.js';
import { emTexto, escolha } from '../lib/menu.js';

const loja = {
  nome: 'Açaí da Vila', aberto: true, entrega: true, taxa: 5,
  cardapio: { categorias: [
    { nome: 'Açaí', produtos: [{ id: 1, nome: 'Açaí no copo', preco: 12, grupos: [
      { nome: 'Tamanho', min: 1, max: 1, gratis: 0, itens: [{ nome: '300 ml', preco: 0 }, { nome: '500 ml', preco: 6 }] },
      { nome: 'Complementos', min: 0, max: 0, gratis: 2, itens: Array.from({ length: 45 }, (_, i) => ({ nome: `Comp ${i}`, preco: 2 })) }
    ] }] },
    { nome: 'Bebidas', produtos: Array.from({ length: 50 }, (_, i) => ({ id: 100 + i, nome: `Bebida ${i}`, preco: 5, grupos: [] })) }
  ] }
};

/** Passos: texto livre, ou ['toque', 'Título'] para tocar na linha/botão da última mensagem. */
function conversa(passos, l = loja) {
  let estado = null, r = { msgs: [] };
  for (const p of passos) {
    let entrada;
    if (Array.isArray(p)) {
      const ult = r.msgs.at(-1);
      const op = [...(ult.rows || []), ...(ult.buttons || [])].find(x => x.title.startsWith(p[1]));
      assert.ok(op, `não achei "${p[1]}" em ${JSON.stringify(ult)}`);
      entrada = { type: 'reply', id: op.id };
    } else if (p.startsWith('#')) entrada = { type: 'reply', id: p.slice(1) };
    else entrada = { type: 'text', text: p };
    r = responder(l, estado, entrada, { nome: 'Maria Silva' });
    estado = r.estado;
    // Todo número mostrado ao cliente leva à opção certa.
    for (const m of r.msgs) {
      const { texto, opcoes } = emTexto(m);
      opcoes.forEach((o, i) => { assert.ok(texto.includes(`${i + 1}. ${o.title}`)); assert.equal(escolha(String(i + 1), opcoes).id, o.id); });
    }
  }
  return r;
}
const t = x => ['toque', x];

test('pedido completo com montagem, entrega e troco', () => {
  const r = conversa(['oi', t('Açaí'), t('Açaí no copo'), t('500 ml'), t('Comp 3'), t('Comp 1'), t('Comp 2'), t('✅ Pronto'),
    t('Finalizar'), t('Entrega'), 'Rua das Flores, 123, Centro', t('Dinheiro'), '1.000,00', t('Confirmar')]);
  assert.ok(r.pedido);
  assert.equal(r.pedido.itens[0].preco, 12 + 6 + 2); // 2 grátis, o terceiro paga 2
  assert.equal(r.pedido.itens[0].opcoes, '500 ml · Comp 3, Comp 1, Comp 2');
  assert.equal(r.pedido.total, 25);
  assert.equal(r.pedido.troco, 'R$\u00a01.000,00');
});

test('paginação mostra todos os itens, sem pular nenhum', () => {
  for (const [nome, cat] of [['Bebida', 'Bebidas']]) {
    let r = conversa(['oi', t(cat)]);
    const vistos = new Set();
    for (let i = 0; i < 5; i++) {
      r.msgs[0].rows.filter(x => x.title.startsWith(nome)).forEach(x => vistos.add(x.title));
      const mais = r.msgs[0].rows.find(x => x.title.startsWith('Mais'));
      if (!mais) break;
      r = responder(loja, r.estado, { type: 'reply', id: mais.id });
    }
    assert.equal(vistos.size, 50);
  }
  // complementos (com "Pronto" no fim de toda página)
  let r = conversa(['oi', t('Açaí'), t('Açaí no copo'), t('300 ml')]);
  const vistos = new Set();
  for (let i = 0; i < 5; i++) {
    r.msgs[0].rows.filter(x => x.title.startsWith('Comp')).forEach(x => vistos.add(x.title));
    const mais = r.msgs[0].rows.find(x => x.title.startsWith('Mais'));
    if (!mais) break;
    r = responder(loja, r.estado, { type: 'reply', id: mais.id });
  }
  assert.equal(vistos.size, 45);
});

test('tocar de novo numa lista velha não escolhe outra coisa', () => {
  const r1 = conversa(['oi', t('Açaí'), t('Açaí no copo')]);
  const tamanho = r1.msgs[0].rows.find(x => x.title === '500 ml').id;
  let r = responder(loja, r1.estado, { type: 'reply', id: tamanho });
  r = responder(loja, r.estado, { type: 'reply', id: tamanho }); // segundo toque na lista de tamanho
  assert.equal(r.estado.atual.esc[1].length, 0);
  assert.equal(r.estado.atual.esc[0].length, 1);
});

test('retirada com pix, pular complemento e tirar item', () => {
  const r = conversa(['oi', t('Açaí'), t('Açaí no copo'), t('300 ml'), t('➡️ Pular'), t('Pedir mais'), t('Bebidas'), t('Bebida 0'),
    t('Tirar'), t('Finalizar'), t('Retirar'), t('Pix'), t('Confirmar')]);
  assert.equal(r.pedido.total, 12);
  assert.equal(r.pedido.tipo, 'retirada');
});

test('troco que não dá para entender pergunta de novo', () => {
  const r = conversa(['oi', t('Bebidas'), t('Bebida 1'), t('Finalizar'), t('Retirar'), t('Dinheiro'), 'uns trocados']);
  assert.equal(r.estado.etapa, 'troco');
  assert.equal(valor('100'), 100);
  assert.equal(valor('50,5'), 50.5);
  assert.equal(valor('R$ 1.000'), 1000);
});

test('loja fechada não anota pedido', () => {
  const r = responder({ ...loja, aberto: false }, null, { type: 'text', text: 'oi' });
  assert.match(r.msgs[0].text, /fechada/);
});

test('pedir atendente chama a loja e guarda o pedido no meio', () => {
  const antes = conversa(['oi', t('Açaí')]);
  const r = responder(loja, antes.estado, { type: 'text', text: 'Atendente!' });
  assert.equal(r.chamar, true);
  assert.equal(r.estado.etapa, antes.estado.etapa);
  assert.ok(!conversa(['oi']).chamar);
});

test('cancelar a qualquer hora', () => {
  const r = conversa(['oi', t('Açaí'), 'cancelar']);
  assert.match(r.msgs[0].text, /cancelado/);
});

test('preço vem do cardápio, não da conversa', () => {
  const r0 = conversa(['oi', t('Bebidas'), t('Bebida 0'), t('Finalizar'), t('Retirar'), t('Pix')]);
  const caro = structuredClone(loja); caro.cardapio.categorias[1].produtos[0].preco = 9;
  const r = responder(caro, r0.estado, { type: 'reply', id: 'confirmar' });
  assert.equal(r.pedido.total, 9);
});

test('escolher pelo número ou pelo nome, sem confundir com texto', () => {
  const op = [{ id: 'pix', title: 'Pix' }, { id: 'cartao', title: 'Cartão' }];
  assert.equal(escolha(' 2) ', op).id, 'cartao');
  assert.equal(escolha('opção 1', op).id, 'pix');
  assert.equal(escolha('cartao', op).id, 'cartao');
  assert.equal(escolha('9', op).type, 'text');
  assert.equal(escolha('Rua 2, 15', op).type, 'text');
  assert.equal(escolha('50', []).text, '50');
});

test('despedida não reabre o cardápio e loja fechada avisa uma vez', () => {
  assert.equal(responder(loja, null, { type: 'text', text: 'Obrigada! 🙏' }).msgs.length, 0);
  const fechada = { ...loja, aberto: false };
  const r = responder(fechada, null, { type: 'text', text: 'oi' });
  assert.equal(responder(fechada, r.estado, { type: 'text', text: 'oi' }).msgs.length, 0);
  assert.equal(responder(loja, r.estado, { type: 'text', text: 'oi' }).msgs.length, 1);
});

test('cardápio que muda no meio do pedido', () => {
  const v = (versao, muda) => { const l = structuredClone({ ...loja, versao }); muda?.(l.cardapio.categorias[0].produtos[0], l); return l; };
  const { estado } = conversa(['oi', t('Açaí'), t('Açaí no copo'), t('500 ml'), t('Comp 3'), t('✅ Pronto'), t('Finalizar'), t('Retirar'), t('Pix')], v('a'));
  const confirma = l => responder(l, estado, { type: 'reply', id: 'confirmar' });
  assert.equal(confirma(v('a')).pedido.itens[0].preco, 18);
  // Mudou outra coisa: segue. Mudou a ordem das opções: continua o que ele escolheu.
  assert.ok(confirma(v('b', (p, l) => { l.cardapio.categorias[1].produtos.pop(); })).pedido);
  assert.match(confirma(v('b', p => p.grupos.forEach(g => g.itens.reverse()))).pedido.itens[0].opcoes, /500 ml · Comp 3/);
  // Mudou o preço ou acabou: mostra antes de aceitar.
  const caro = confirma(v('b', p => { p.preco = 20; }));
  assert.equal(caro.pedido, null); assert.match(caro.msgs.at(-1).body, /26,00/);
  assert.equal(confirma(v('b', p => { p.grupos[1].itens.splice(3, 1); })).pedido, null);
  assert.equal(confirma(v('b', (p, l) => { l.cardapio.categorias.shift(); })).pedido, null);
});

test('mensagens no modelo, com os dados de cada loja', () => {
  const l = { nome: 'Pet da Lu', aberto: true, cardapio: { categorias: [
    { nome: 'Rações', produtos: [{ id: 1, nome: 'Ração 1 kg', preco: 15, descricao: 'Para filhotes', grupos: [] }, { id: 2, nome: 'Ração 3 kg', preco: 40, grupos: [] }] },
    { nome: 'Brinquedos', produtos: [{ id: 3, nome: 'Bola', preco: 9, grupos: [] }] }] } };
  const ver = (...p) => emTexto(conversa(p, l).msgs[0]).texto.replaceAll('\u00a0', ' ');
  assert.equal(ver('oi'), `Oi, Maria! Tudo bem? Aqui é da *Pet da Lu* 💜 Que bom ter você por aqui!
Vou te ajudar a montar seu pedido rapidinho. Mas, se preferir conversar com alguém da nossa equipe, é só digitar *atendente* a qualquer momento, combinado?
O que bateu vontade de pedir hoje? É só me mandar o número da opção:

1. Rações
2. Brinquedos`);
  assert.equal(ver('oi', t('Rações')), `Beleza! Você escolheu *Rações*. Agora, escolha um produto.

1. Ração 1 kg · R$ 15,00 · Para filhotes
2. Ração 3 kg · R$ 40,00
3. Quero mudar a categoria!

Responda com o número.`);
  assert.match(ver('oi', t('Rações'), t('Quero mudar')), /^O que bateu vontade/);
  l.cardapio.categorias.pop();
  assert.match(ver('oi'), /combinado\?\nO que bateu vontade[^\n]*:\n\n1\. Ração 1 kg/);
  assert.match(responder(l, null, { type: 'text', text: 'oi' }, { nome: '🌸' }).msgs[0].body, /^Oi! Tudo bem/);
});

test('depois de três respostas sem entender, chama uma pessoa', () => {
  assert.match(conversa(['oi', 'quanto custa?']).msgs[0].body, /^Não entendi/);
  assert.ok(!conversa(['oi', 'a?', 'b?', t('Açaí'), 'c?']).chamar);
  const r = conversa(['oi', 'a?', 'b?', 'c?']);
  assert.equal(r.chamar, true); assert.equal(r.msgs.length, 1); assert.equal(r.estado.etapa, 'cat');
});
