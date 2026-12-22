import { test } from 'node:test';
import assert from 'node:assert/strict';
import { Atendimento } from '../lib/atendimento.js';

const C = '5511999990000', jid = '123@lid';
function abrir() {
  const saiu = [], rede = { caiu: false };
  const a = new Atendimento(':memory:', async (para, texto) => { if (rede.caiu) throw new Error('sem conexão'); saiu.push({ para, texto }); });
  const diz = async (texto, extra) => { saiu.length = 0; await a.receber({ jid, cliente: C, nome: 'Maria', texto, ...extra }); return saiu.map(x => x.texto); };
  return { a, saiu, rede, diz };
}
const cardapio = { categorias: [{ nome: 'Bebidas', produtos: [{ id: 1, nome: 'Água', preco: 5, grupos: [] }] }] };
const loja = { nome: 'Loja', aberto: true, entrega: true, taxa: 3, cardapio };

test('pedido inteiro só com números, do oi ao aceito', async () => {
  const { a, saiu, diz } = abrir();
  await a.acao('cardapio', loja);
  assert.match((await diz('oi'))[0], /\*1\.\* Água/);
  await diz('1'); await diz('2'); await diz('1');
  await diz('Rua das Flores, 10, Centro'); await diz('3');
  assert.match((await diz('50'))[0], /troco para R\$\s50,00/);
  assert.match((await diz('1')).at(-1), /Pedido \*#1\* enviado/);
  const [p] = a.novidades().pedidos;
  assert.equal(p.total, 8); assert.equal(p.cliente, C); assert.equal(p.endereco, 'Rua das Flores, 10, Centro');
  saiu.length = 0;
  assert.deepEqual(await a.acao('status', { id: p.id, status: 'aceito' }), {});
  assert.equal(saiu[0].para, jid); assert.match(saiu[0].texto, /aceitou/);
  assert.deepEqual(await a.acao('status', { id: p.id, status: 'aceito' }), { repetido: true });
  await assert.rejects(a.acao('status', { id: p.id, status: 'recusado' }), /já foi respondido/);
  assert.equal(a.novidades().pedidos.length, 0);
});

test('a loja responde pelo celular e o robô se cala até ela devolver', async () => {
  const { a, diz } = abrir();
  await a.acao('cardapio', loja);
  await diz('oi'); await diz('1');
  assert.deepEqual(await diz('Oi, aqui é a Ana', { minha: true, nome: null }), []);
  assert.deepEqual(await diz('tem gelo?'), []);
  assert.equal(a.novidades().esperando, 1);
  const [c] = (await a.acao('conversas', {})).conversas;
  assert.equal(c.nome, 'Maria'); assert.equal(c.humano, true); assert.equal(c.naoLidas, 1);
  const v = await a.acao('conversa', { cliente: C });
  assert.equal(v.falas.at(-1).texto, 'tem gelo?'); assert.equal(v.falas.at(-2).de, 'loja');
  assert.equal(a.novidades().esperando, 0);
  await a.acao('assumir', { cliente: C, humano: false });
  assert.match((await diz('voltei'))[0], /pedido até agora/);
});

test('atendente chama a loja; responder pelo Vendaí assume; falha de envio aparece', async () => {
  const { a, saiu, rede, diz } = abrir();
  await a.acao('cardapio', loja);
  assert.match((await diz('Atendente'))[0], /chamei/);
  assert.equal(a.novidades().esperando, 1);
  saiu.length = 0;
  await a.acao('responder', { cliente: C, texto: ' Oi! ' });
  assert.equal(saiu[0].texto, 'Oi!');
  rede.caiu = true;
  await assert.rejects(a.acao('responder', { cliente: C, texto: 'x' }), /sem conexão/);
  await assert.rejects(a.acao('assumir', { cliente: 'nada' }), /não encontrada/);
});

test('mensagem velha ou antes do cardápio chegar só é anotada', async () => {
  const { a, diz } = abrir();
  assert.deepEqual(await diz('oi'), []);
  await a.acao('cardapio', loja);
  assert.deepEqual(await diz('oi', { quando: Date.now() - 3600e3 }), []);
  assert.equal((await a.acao('conversa', { cliente: C })).falas.length, 2);
});
