import { test } from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, readdirSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { Atendimento } from '../lib/atendimento.js';
import { Cofre } from '../lib/cofre.js';

const C = '5511999990000', jid = '123@lid';
function abrir() {
  const saiu = [], rede = { caiu: false };
  let n = 0;
  const a = new Atendimento(new Cofre(':memory:', Buffer.alloc(32, 1)), async (para, texto) => {
    if (rede.caiu) throw new Error('sem conexão');
    saiu.push({ para, texto });
    return `r${n++}`;
  });
  const diz = async (texto, extra) => { saiu.length = 0; await a.receber({ jid, cliente: C, nome: 'Maria', texto, ...extra }); return saiu.map(x => x.texto); };
  return { a, saiu, rede, diz };
}
const cardapio = { categorias: [{ nome: 'Bebidas', produtos: [{ id: 1, nome: 'Água', preco: 5, grupos: [] }] }] };
const loja = { nome: 'Loja', aberto: true, entrega: true, taxa: 3, cardapio };

test('pedido inteiro só com números, do oi ao aceito', async () => {
  const { a, saiu, diz } = abrir();
  await a.acao('cardapio', loja);
  assert.match((await diz('oi'))[0], /1\. Água/);
  await diz('1'); await diz('2'); await diz('1');
  await diz('Rua das Flores, 10, Centro'); await diz('3');
  assert.match((await diz('50'))[0], /troco para R\$\s50,00/);
  assert.match((await diz('1')).at(-1), /pedido \*#1\* foi enviado/);
  const [p] = a.novidades().pedidos;
  assert.equal(p.total, 8); assert.equal(p.cliente, C); assert.equal(p.endereco, 'Rua das Flores, 10, Centro');
  saiu.length = 0;
  assert.deepEqual(await a.acao('status', { id: p.id, status: 'aceito' }), {});
  assert.equal(saiu[0].para, jid); assert.match(saiu[0].texto, /foi aceito/);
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
  assert.equal(a.novidades().esperando, 1); // a loja vê que ficou gente sem resposta
  assert.equal((await a.acao('conversa', { cliente: C })).falas.length, 2);
});

const pedir = async diz => { for (const m of ['oi', '1', '2', '2', '1']) await diz(m); return (await diz('1')).at(-1); };

test('o que fica no disco não dá para ler, e outra chave não abre', async () => {
  const pasta = mkdtempSync(join(tmpdir(), 'robo-')), arquivo = join(pasta, 'robo.db');
  const c = new Cofre(arquivo, Buffer.alloc(32, 1));
  c.gravar('creds', 'creds', 'SEGREDO-DA-SESSAO');
  const a = new Atendimento(c, async () => 'x');
  await a.receber({ jid, cliente: C, nome: 'Fulana', texto: 'moro na Rua Secreta' });
  const disco = readdirSync(pasta).map(f => readFileSync(join(pasta, f), 'latin1')).join('');
  assert.ok(disco.includes(C)); // estamos olhando o lugar certo
  for (const s of ['SEGREDO-DA-SESSAO', 'Fulana', 'Rua Secreta']) assert.ok(!disco.includes(s), s);
  c.db.close();
  const igual = new Cofre(arquivo, Buffer.alloc(32, 1));
  assert.equal(igual.ler('creds', 'creds'), 'SEGREDO-DA-SESSAO');
  igual.db.close();
  const outra = new Cofre(arquivo, Buffer.alloc(32, 2));
  assert.equal(outra.ler('creds', 'creds'), null);
  assert.equal(outra.db.prepare('select count(*) as n from falas').get().n, 0);
  outra.db.close();
  rmSync(pasta, { recursive: true });
});

test('mensagem repetida pelo WhatsApp não anda a conversa duas vezes', async () => {
  const { a, diz } = abrir();
  await a.acao('cardapio', loja);
  assert.equal((await diz('oi', { id: 'm1' })).length, 1);
  assert.equal((await diz('oi', { id: 'm1' })).length, 0);
  // O eco de uma resposta do próprio robô, depois de reiniciar, não conta como a loja falando.
  await diz('Oi, Maria!', { id: 'r0', minha: true });
  assert.equal((await diz('1', { id: 'm2' })).length, 1);
});

test('sem internet o aviso fica guardado e sai na ordem quando ela volta', async () => {
  const { a, saiu, rede, diz } = abrir();
  await a.acao('cardapio', loja);
  assert.match(await pedir(diz), /#1\* foi enviado/);
  const [p] = a.novidades().pedidos;
  rede.caiu = true; saiu.length = 0;
  assert.match((await a.acao('status', { id: p.id, status: 'aceito' })).aviso, /sozinho/);
  await a.acao('status', { id: p.id, status: 'pronto' });
  rede.caiu = false;
  await a.conectou();
  assert.equal(saiu.length, 2); assert.match(saiu[0].texto, /foi aceito/); assert.match(saiu[1].texto, /pronto/);
  await a.conectou();
  assert.equal(saiu.length, 2);
});

test('cancelar depois de confirmar tira o pedido da loja, ou chama alguém se já foi aceito', async () => {
  const { a, diz } = abrir();
  await a.acao('cardapio', loja);
  await pedir(diz);
  const [p] = a.novidades().pedidos;
  assert.match((await diz('cancelar'))[0], /#1\* cancelado/);
  assert.equal(a.novidades().pedidos.length, 0);
  await assert.rejects(a.acao('status', { id: p.id, status: 'aceito' }), /cliente cancelou/);
  await pedir(diz);
  await a.acao('status', { id: a.novidades().pedidos[0].id, status: 'aceito' });
  assert.match((await diz('Cancelar pedido'))[0], /já foi aceito/);
  assert.equal(a.novidades().esperando, 1);
});

test('limites: três pedidos esperando e robô que não conversa sem fim', async () => {
  const { a, diz } = abrir();
  await a.acao('cardapio', loja);
  for (let i = 0; i < 3; i++) await pedir(diz);
  assert.match(await pedir(diz), /já tem 3 pedidos/);
  assert.equal(a.novidades().pedidos.length, 3);
  let n = 0;
  while ((await diz('oi')).length && n++ < 100);
  assert.ok(n < 40);
  assert.equal(a.novidades().esperando, 1);
});

test('quem manda parar não recebe mais o robô até pedir o menu', async () => {
  const { a, diz } = abrir();
  await a.acao('cardapio', loja);
  await diz('oi');
  assert.match((await diz('Parar'))[0], /não vou mais responder/);
  assert.deepEqual(await diz('oi'), []);
  assert.equal(a.novidades().esperando, 1); // a loja vê e pode responder
  await a.acao('assumir', { cliente: C, humano: true });
  assert.equal((await a.acao('conversas', {})).conversas[0].humano, true);
  await a.acao('assumir', { cliente: C, humano: false });
  assert.equal((await diz('oi')).length, 1);
  await diz('pare');
  assert.match((await diz('menu'))[0], /1\. Água/);
});

test('um cliente não espera a resposta do outro', async () => {
  let soltar;
  const saiu = [];
  const a = new Atendimento(new Cofre(':memory:', Buffer.alloc(32, 1)), async para => { if (para === 'a@lid') await new Promise(r => { soltar = r; }); saiu.push(para); return para; });
  await a.acao('cardapio', loja);
  const preso = a.receber({ jid: 'a@lid', cliente: '1', texto: 'oi' });
  await a.receber({ jid: 'b@lid', cliente: '2', texto: 'oi' });
  assert.deepEqual(saiu, ['b@lid']);
  soltar(); await preso;
  assert.deepEqual(saiu, ['b@lid', 'a@lid']);
});
