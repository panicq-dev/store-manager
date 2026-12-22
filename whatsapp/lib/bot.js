// A conversa do pedido. Função pura: recebe a loja, o estado salvo e a mensagem do cliente,
// devolve o novo estado, as mensagens para mandar e, quando o cliente confirma, o pedido.
import { brl, conferir, produto, produtos, regra, total } from './cardapio.js';

const POR_PAGINA = 20; // mais que isso vira uma mensagem comprida demais
const corta = (t, n) => (t = String(t ?? '').trim()).length > n ? t.slice(0, n - 1) + '…' : t;
/** "1.000,50", "100", "50.5" → número (ou 0). */
export function valor(t) {
  let v = String(t).replace(/[^\d,.]/g, '');
  if (v.includes(',')) v = v.replace(/\./g, '').replace(',', '.');
  else if (/\.\d{3}$/.test(v)) v = v.replace(/\./g, '');
  const n = Number(v);
  return Number.isFinite(n) && n > 0 && n < 100000 ? n : 0;
}
const novo = () => ({ etapa: 'inicio', carrinho: [] });
/** As escolhas pelo nome: a posição na lista muda quando a loja mexe no cardápio. */
const nomes = (p, esc) => p.grupos.map((g, gi) => ({ g: g.nome, itens: (esc[gi] || []).map(i => g.itens[i].nome) }));

/** Passa o carrinho para o cardápio de agora. Item que sumiu, ou perdeu um complemento, sai. */
function refazer(loja, carrinho) {
  return carrinho.flatMap(c => {
    const p = produto(loja.cardapio, c.pid);
    if (!p) return [];
    const esc = p.grupos.map(g => (c.nomes.find(n => n.g === g.nome)?.itens || []).map(n => g.itens.findIndex(i => i.nome === n)));
    const perdeu = esc.flat().includes(-1) || esc.flat().length !== c.nomes.flatMap(n => n.itens).length;
    return perdeu ? [] : [{ ...c, esc, nomes: nomes(p, esc) }];
  });
}

const texto = text => ({ kind: 'text', text });
const botoes = (body, list) => ({ kind: 'buttons', body, buttons: list.map(([id, title]) => ({ id, title })) });
function lista(body, rows, pagina, etapa, extras = []) {
  // Toda página tem os extras (ex.: "Pronto") + itens + uma linha de navegação: no máximo POR_PAGINA + 1 linhas.
  const tam = POR_PAGINA - extras.length, ini = pagina * tam, fatia = rows.slice(ini, ini + tam);
  const out = [...extras, ...fatia];
  if (rows.length > ini + fatia.length) out.push({ id: `pg:${etapa}:${pagina + 1}`, title: 'Mais opções ▸', desc: 'Ver o resto da lista' });
  else if (pagina > 0) out.push({ id: `pg:${etapa}:0`, title: '◂ Voltar ao começo', desc: '' });
  return { kind: 'list', body, rows: out.map(r => ({ id: r.id, title: corta(r.title, 60), desc: corta(r.desc, 80) })) };
}

function categorias(loja) {
  return (loja.cardapio?.categorias || []).filter(c => (c.produtos || []).length);
}

function telaCategorias(loja, e, saudacao) {
  const cats = categorias(loja);
  if (cats.length === 1) { e.cat = 0; return telaProdutos(loja, e, saudacao); }
  e.etapa = 'cat';
  const rows = cats.map((c, i) => ({ id: `c:${i}`, title: c.nome, desc: '' }));
  return [lista(`${saudacao ? saudacao + '\n\n' : ''}O que você vai querer? Escolha uma categoria.`, rows, e.pagina || 0, 'cat')];
}

function telaProdutos(loja, e, saudacao) {
  e.etapa = 'prod';
  const cat = categorias(loja)[e.cat] || { produtos: [] };
  const rows = cat.produtos.map(p => ({ id: `p:${p.id}`, title: p.nome, desc: `${brl(p.preco)}${p.descricao ? ' · ' + p.descricao : ''}` }));
  const extras = categorias(loja).length > 1 ? [{ id: 'voltar', title: '◂ Outras categorias', desc: '' }] : [];
  return [lista(`${saudacao ? saudacao + '\n\n' : ''}*${cat.nome || 'Cardápio'}*: escolha o produto.`, rows, e.pagina || 0, 'prod', extras)];
}

function telaOpcoes(loja, e) {
  const p = produto(loja.cardapio, e.atual.pid);
  const g = p.grupos[e.atual.g], esc = e.atual.esc[e.atual.g] || [];
  e.etapa = 'opc';
  const rows = g.itens.map((it, i) => ({ i, it })).filter(x => !esc.includes(x.i)).map(({ i, it }) => ({
    id: `o:${p.id}:${e.atual.g}:${i}`, title: it.nome,
    desc: !it.preco ? 'grátis' : (esc.length < (g.gratis || 0) ? `grátis (depois ${brl(it.preco)})` : `+ ${brl(it.preco)}`)
  }));
  const pronto = esc.length >= (g.min || 0) && !(g.min === 1 && g.max === 1)
    ? [{ id: `ok:${p.id}:${e.atual.g}`, title: esc.length ? '✅ Pronto' : '➡️ Pular', desc: esc.length ? 'Seguir para o próximo passo' : 'Não quero nada daqui' }] : [];
  const ja = esc.length ? `\nJá escolheu: ${esc.map(i => g.itens[i].nome).join(', ')}` : '';
  return [lista(`*${p.nome}* · ${g.nome} (${regra(g)})${ja}`, rows, e.pagina || 0, 'opc', pronto)];
}

function resumo(loja, e) {
  const itens = conferir(loja.cardapio, e.carrinho);
  const taxa = e.tipo === 'entrega' ? Number(loja.taxa || 0) : 0;
  const linhas = itens.map(i => `• ${i.qtd}x ${i.nome}${i.opcoes ? ` (${i.opcoes})` : ''}: ${brl(i.preco * i.qtd)}`);
  if (taxa) linhas.push(`• Entrega: ${brl(taxa)}`);
  return { itens, taxa, texto: linhas.join('\n'), total: total(itens, taxa) };
}

function telaDepois(loja, e) {
  e.etapa = 'depois';
  const r = resumo(loja, e);
  return [botoes(`Seu pedido até agora:\n${r.texto}\n\n*Total: ${brl(r.total)}*`,
    [['mais', 'Pedir mais coisa'], ['fim', 'Finalizar pedido'], ['tirar', 'Tirar o último']])];
}

function telaTipo(loja, e) {
  if (!loja.entrega) { e.tipo = 'retirada'; return telaPagamento(loja, e); }
  e.etapa = 'tipo';
  const taxa = Number(loja.taxa || 0);
  return [botoes(`Vai ser entrega ou você retira aqui?${taxa ? `\n(Entrega: ${brl(taxa)})` : ''}`, [['entrega', 'Entrega'], ['retirada', 'Retirar no local']])];
}

function telaPagamento(loja, e) {
  e.etapa = 'pag';
  return [botoes('Como vai pagar?', [['pix', 'Pix'], ['cartao', 'Cartão'], ['dinheiro', 'Dinheiro']])];
}

function telaConfirmar(loja, e) {
  e.etapa = 'conf';
  const r = resumo(loja, e);
  const pag = { pix: 'Pix', cartao: 'Cartão', dinheiro: 'Dinheiro' }[e.pagamento];
  const onde = e.tipo === 'entrega' ? `Entrega em: ${e.endereco}` : 'Retirar no local';
  return [botoes(`Confere o pedido:\n${r.texto}\n\n*Total: ${brl(r.total)}*\n${onde}\nPagamento: ${pag}${e.troco ? ` (troco para ${e.troco})` : ''}`,
    [['confirmar', 'Confirmar pedido'], ['cancelar', 'Cancelar']])];
}

/** Próximo grupo da montagem, ou fecha o item e vai para "depois". */
function avancar(loja, e) {
  const p = produto(loja.cardapio, e.atual.pid);
  e.pagina = 0;
  while (e.atual.g < p.grupos.length) {
    const g = p.grupos[e.atual.g], n = (e.atual.esc[e.atual.g] || []).length;
    const restam = g.itens.length - n;
    if ((g.max > 0 && n >= g.max) || restam === 0) { e.atual.g++; continue; }
    return telaOpcoes(loja, e);
  }
  e.carrinho.push({ pid: p.id, esc: e.atual.esc, nomes: nomes(p, e.atual.esc), qtd: 1 });
  e.atual = null;
  return telaDepois(loja, e);
}

/**
 * @param loja {nome, aberto, entrega, taxa, cardapio}
 * @param estado o que foi salvo da conversa (ou null)
 * @param entrada {type:'text', text} | {type:'reply', id}
 * @param cliente {nome}
 */
export function responder(loja, estado, entrada, cliente = {}) {
  let e = estado && Date.now() - (estado.t || 0) < 3 * 3600e3 ? structuredClone(estado) : novo();
  const msgs = [];
  let pedido = null;
  const txt = entrada.type === 'text' ? String(entrada.text || '').trim() : '';
  const id = entrada.type === 'reply' ? String(entrada.id || '') : '';
  const palavra = txt.toLowerCase();

  // O que o cliente viu por último: se o cardápio mudar no meio do pedido, dá para saber se mudou para ele.
  const visto = () => JSON.stringify([conferir(loja.cardapio, e.carrinho), e.tipo === 'entrega' ? [loja.entrega, loja.taxa] : null]);
  const fim = () => { e.t = Date.now(); e.versao = loja.versao; e.visto = visto(); return { estado: e, msgs, pedido }; };

  if (!loja.aberto) {
    // Avisa uma vez só: o número da loja também recebe conversa que não é pedido.
    if (!e.avisou) msgs.push(texto(`Oi! A ${loja.nome} está fechada agora e não está recebendo pedidos por aqui. Volte mais tarde 😉`));
    e = { ...novo(), avisou: true }; return fim();
  }
  if (['atendente', 'humano', 'falar com atendente'].includes(palavra.replace(/[^a-z ]/g, '').trim())) {
    msgs.push(texto(`Certo! Já chamei alguém da ${loja.nome}. É só esperar um pouquinho por aqui.`));
    return { ...fim(), chamar: true };
  }
  if (!produtos(loja.cardapio).length) {
    msgs.push(texto(`Oi! O cardápio da ${loja.nome} ainda não está disponível por aqui.`));
    e = novo(); return fim();
  }
  if (['cancelar', 'sair'].includes(palavra) || id === 'cancelar') {
    e = novo(); msgs.push(texto('Pedido cancelado. Quando quiser, é só mandar um oi.')); return fim();
  }
  if (e.etapa === 'inicio' && /^(ok|okay|obrigad[oa]|obg|valeu|vlw|blz|beleza|certo|t[áa] bom|👍|🙏)[\s!.👍🙏]*$/iu.test(txt)) return fim(); // despedida não reabre o cardápio
  if (e.etapa === 'inicio' || ['menu', 'cardapio', 'cardápio', 'novo', 'oi', 'olá', 'ola'].includes(palavra) && e.etapa !== 'endereco') {
    const carrinho = e.etapa === 'inicio' ? [] : e.carrinho;
    e = { ...novo(), carrinho, pagina: 0 };
    const nome = (cliente.nome || '').split(' ')[0];
    msgs.push(...telaCategorias(loja, e, `Oi${nome ? ', ' + nome : ''}! Aqui é a *${loja.nome}*. Vou anotar seu pedido. Se preferir falar com uma pessoa, mande *atendente*.`));
    return fim();
  }

  if (e.versao !== loja.versao) {
    e.carrinho = refazer(loja, e.carrinho);
    if (['cat', 'prod', 'opc'].includes(e.etapa)) {
      e.atual = null; e.pagina = 0;
      msgs.push(...telaCategorias(loja, e, 'O cardápio acabou de mudar. Veja como ficou:'));
      return fim();
    }
    if (visto() !== e.visto) {
      if (!loja.entrega) e.tipo = null;
      msgs.push(texto('A loja acabou de mudar o cardápio ou a entrega. Confira como ficou seu pedido:'));
      e.pagina = 0;
      msgs.push(...(e.carrinho.length ? telaDepois(loja, e) : telaCategorias(loja, e)));
      return fim();
    }
  }

  if (id.startsWith('pg:')) {
    const [, etapa, n] = id.split(':');
    if (etapa === e.etapa) e.pagina = Number(n) || 0; // lista velha: só mostra de novo a etapa atual
    if (e.etapa === 'cat') msgs.push(...telaCategorias(loja, e));
    else if (e.etapa === 'prod') msgs.push(...telaProdutos(loja, e));
    else if (e.etapa === 'opc') msgs.push(...telaOpcoes(loja, e));
    return fim();
  }

  switch (e.etapa) {
    case 'cat':
      if (id.startsWith('c:') && categorias(loja)[Number(id.slice(2))]) { e.cat = Number(id.slice(2)); e.pagina = 0; msgs.push(...telaProdutos(loja, e)); }
      else msgs.push(...telaCategorias(loja, e));
      break;
    case 'prod': {
      if (id === 'voltar') { e.pagina = 0; msgs.push(...telaCategorias(loja, e)); break; }
      const p = id.startsWith('p:') && produto(loja.cardapio, id.slice(2));
      if (!p) { msgs.push(...telaProdutos(loja, e)); break; }
      e.atual = { pid: p.id, g: 0, esc: (p.grupos || []).map(() => []) };
      p.grupos = p.grupos || [];
      msgs.push(...avancar(loja, e));
      break;
    }
    case 'opc': {
      const p = produto(loja.cardapio, e.atual?.pid);
      if (!p) { e = novo(); msgs.push(...telaCategorias(loja, e)); break; }
      const g = p.grupos[e.atual.g], esc = e.atual.esc[e.atual.g];
      const aqui = `${p.id}:${e.atual.g}`; // ignora toque numa lista de outro passo
      if (id === `ok:${aqui}` && esc.length >= (g.min || 0)) { e.atual.g++; msgs.push(...avancar(loja, e)); break; }
      const i = id.startsWith(`o:${aqui}:`) ? Number(id.split(':')[3]) : -1;
      if (g.itens[i] && !esc.includes(i)) {
        esc.push(i);
        if ((g.min === 1 && g.max === 1) || (g.max > 0 && esc.length >= g.max)) e.atual.g++;
        msgs.push(...avancar(loja, e));
      } else msgs.push(...telaOpcoes(loja, e));
      break;
    }
    case 'depois':
      if (id === 'mais') { e.pagina = 0; msgs.push(...telaCategorias(loja, e)); }
      else if (id === 'tirar') {
        e.carrinho.pop();
        if (e.carrinho.length) msgs.push(...telaDepois(loja, e));
        else { msgs.push(texto('Tirei. Seu pedido ficou vazio.')); e.pagina = 0; msgs.push(...telaCategorias(loja, e)); }
      }
      else if (id === 'fim') msgs.push(...telaTipo(loja, e));
      else msgs.push(...telaDepois(loja, e));
      break;
    case 'tipo':
      if (id === 'entrega') { e.tipo = 'entrega'; e.etapa = 'endereco'; msgs.push(texto('Me manda o endereço da entrega: rua, número, bairro e um ponto de referência.')); }
      else if (id === 'retirada') { e.tipo = 'retirada'; msgs.push(...telaPagamento(loja, e)); }
      else msgs.push(...telaTipo(loja, e));
      break;
    case 'endereco':
      if (txt.length >= 8) { e.endereco = txt.slice(0, 300); msgs.push(...telaPagamento(loja, e)); }
      else msgs.push(texto('Não entendi o endereço. Mande rua, número e bairro numa mensagem só.'));
      break;
    case 'pag':
      if (['pix', 'cartao'].includes(id)) { e.pagamento = id; e.troco = null; msgs.push(...telaConfirmar(loja, e)); }
      else if (id === 'dinheiro') { e.pagamento = id; e.etapa = 'troco'; msgs.push(texto(`Vai precisar de troco? Mande para quanto (ex.: 50) ou "não".`)); }
      else msgs.push(...telaPagamento(loja, e));
      break;
    case 'troco': {
      if (/^(n[ãa]o|sem|nada)/i.test(txt)) { e.troco = null; msgs.push(...telaConfirmar(loja, e)); break; }
      const n = valor(txt);
      if (!n) { msgs.push(texto('Não entendi o valor. Mande só o número (ex.: 50 ou 100,00) ou "não".')); break; }
      e.troco = brl(n);
      msgs.push(...telaConfirmar(loja, e));
      break;
    }
    case 'conf':
      if (id === 'confirmar') {
        const r = resumo(loja, e);
        if (!r.itens.length) { e = novo(); msgs.push(texto('Os itens do seu pedido mudaram no cardápio. Vamos começar de novo?')); msgs.push(...telaCategorias(loja, e)); break; }
        pedido = { itens: r.itens, taxa: r.taxa, total: r.total, tipo: e.tipo, endereco: e.tipo === 'entrega' ? e.endereco : null,
          pagamento: e.pagamento, troco: e.troco || null, nome: cliente.nome || null };
        e = novo();
      } else msgs.push(...telaConfirmar(loja, e));
      break;
    default:
      e = novo(); msgs.push(...telaCategorias(loja, e));
  }
  return fim();
}

