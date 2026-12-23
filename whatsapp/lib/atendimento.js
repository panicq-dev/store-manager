// O atendimento da loja: guarda conversas e pedidos neste computador e decide quem responde, o robô ou uma pessoa.
import { createHash } from 'node:crypto';
import { primeiroNome, responder } from './bot.js';
import { brl } from './cardapio.js';
import { emTexto, escolha } from './menu.js';

const HORA = 3600e3, DIA = 24 * HORA;
const MAX_RESPOSTAS = 40; // em 10 minutos, para um cliente: um pedido grande não chega perto, dois robôs conversando sim
const PARAR = /^(parar|pare|stop|par(a|e|ar) de (me )?mandar mensage(m|ns)|n[ãa]o quero (mais )?(receber )?mensage(m|ns))[\s.!]*$/i;
const VOLTAR = /^(menu|card[áa]pio)[\s.!]*$/i;
const MAX_PEDIDOS = 3; // esperando a loja, de um cliente

export class Atendimento {
  #db; #cofre; #enviar; #mudou; #filas = new Map();
  /** Loja e cardápio, mandados pelo Vendaí. Sem isso o robô só anota as mensagens. */
  loja = null;

  /** enviar(jid, texto, digitando): manda pelo WhatsApp e devolve o id da mensagem. mudou(): avisa o Vendaí que há novidade. */
  constructor(cofre, enviar, mudou = () => {}) {
    this.#cofre = cofre;
    this.#enviar = enviar;
    this.#mudou = mudou;
    this.#db = cofre.db;
    this.#db.exec(`create table if not exists conversas (cliente text primary key, jid text not null, nome blob, estado blob, opcoes blob,
        humano integer not null default 0, nao_lidas integer not null default 0, atualizado integer not null);
      create table if not exists falas (id integer primary key autoincrement, cliente text not null, de text not null, texto blob not null,
        criado integer not null, msg text unique);
      create index if not exists falas_cliente on falas (cliente, id);
      create table if not exists pedidos (id integer primary key, numero integer not null, cliente text not null, dados blob not null,
        status text not null default 'novo', criado integer not null);
      create table if not exists saida (id integer primary key autoincrement, cliente text not null, texto blob not null, criado integer not null);`);
    if (!this.#todos('pragma table_info(conversas)').some(c => c.name === 'parou')) this.#db.exec('alter table conversas add parou integer not null default 0');
    // LGPD: não guarda para sempre.
    const limite = Date.now() - 30 * DIA;
    this.#db.prepare('delete from falas where criado < ?').run(limite);
    this.#db.prepare('delete from conversas where atualizado < ?').run(limite);
    this.#db.prepare("delete from pedidos where criado < ? and status <> 'novo'").run(limite);
  }

  #um(sql, ...v) { return this.#db.prepare(sql).get(...v); }
  #todos(sql, ...v) { return this.#db.prepare(sql).all(...v); }
  #faz(sql, ...v) { return this.#db.prepare(sql).run(...v); }
  /** Devolve false se a mensagem já estava anotada (o WhatsApp repete algumas depois de uma queda). */
  #falar(cliente, de, texto, msg = null, criado = Date.now()) {
    return this.#faz('insert or ignore into falas (cliente, de, texto, criado, msg) values (?, ?, ?, ?, ?)',
      cliente, de, this.#cofre.cifrar(texto.slice(0, 4096)), criado, msg).changes > 0;
  }
  #conversa(cliente) {
    const c = this.#um('select * from conversas where cliente = ?', cliente);
    return c && { ...c, nome: this.#cofre.abrir(c.nome) };
  }
  /** Texto de uma mensagem nossa, quando o celular do cliente pede de novo. */
  mensagem(msg) { return this.#cofre.abrir(this.#um('select texto from falas where msg = ?', msg)?.texto); }

  async #mandar(conv, texto, de = 'robo') {
    this.#falar(conv.cliente, de, texto, await this.#enviar(conv.jid, texto, de === 'robo'));
  }

  /** Manda, ou guarda para mandar quando a conexão voltar. Devolve se foi agora. */
  async #garantir(conv, texto) {
    if (!this.#um('select 1 from saida where cliente = ?', conv.cliente))
      try { await this.#mandar(conv, texto); return true; } catch { /* vai para a saída */ }
    this.#faz('insert into saida (cliente, texto, criado) values (?, ?, ?)', conv.cliente, this.#cofre.cifrar(texto), Date.now());
    return false;
  }

  /** Um trabalho por vez para cada cliente: nada sai fora de ordem, e um não espera o outro. */
  #naFila(cliente, faz) {
    const r = (this.#filas.get(cliente) || Promise.resolve()).then(faz), fim = r.catch(() => {});
    this.#filas.set(cliente, fim);
    fim.then(() => { if (this.#filas.get(cliente) === fim) this.#filas.delete(cliente); });
    return r;
  }

  /** A conexão voltou: manda o que ficou esperando. Aviso de muitas horas atrás só confunde. */
  async conectou() {
    this.#faz('delete from saida where criado < ?', Date.now() - 6 * HORA);
    await Promise.all(this.#todos('select distinct cliente from saida').map(({ cliente }) => this.#naFila(cliente, async () => {
      for (const s of this.#todos('select * from saida where cliente = ? order by id', cliente)) {
        const conv = this.#conversa(cliente);
        if (conv) await this.#mandar(conv, this.#cofre.abrir(s.texto));
        this.#faz('delete from saida where id = ?', s.id);
      }
    })));
    this.#mudou();
  }

  /** Uma mensagem por vez de cada cliente, na ordem em que chegou. m = { id, jid, cliente, nome, texto, minha, quando } */
  receber(m) { return this.#naFila(m.cliente, () => this.#tratar(m).finally(this.#mudou)); }

  async #tratar({ id = null, jid, cliente, nome = null, texto, minha = false, quando = Date.now() }) {
    const agora = Date.now(), velha = agora - quando > 10 * 60e3;
    if (!this.#falar(cliente, minha ? 'loja' : 'cliente', texto, id, quando)) return;
    this.#faz(`insert into conversas (cliente, jid, nome, atualizado) values (?, ?, ?, ?)
      on conflict (cliente) do update set jid = excluded.jid, nome = coalesce(excluded.nome, nome), atualizado = excluded.atualizado`,
      cliente, jid, this.#cofre.cifrar(nome), quando);
    if (minha) {
      // Alguém da loja respondeu pelo celular: o robô se cala nessa conversa.
      this.#faz('update conversas set humano = max(humano, ?), nao_lidas = 0 where cliente = ?', quando + HORA, cliente);
      return;
    }
    const conv = this.#conversa(cliente);
    const esperar = () => this.#faz('update conversas set nao_lidas = nao_lidas + 1 where cliente = ?', cliente);
    if (conv.parou) {
      if (!VOLTAR.test(texto.trim())) { esperar(); return; }
      this.#faz('update conversas set parou = 0 where cliente = ?', cliente);
    }
    // Mensagem de quando o Vendaí estava fechado: o robô responder horas depois só confunde. Fica para a loja ver.
    if (conv.humano > agora || velha || !this.loja) { esperar(); return; }
    if (this.#um("select count(*) as n from falas where cliente = ? and de = 'robo' and criado > ?", cliente, agora - 10 * 60e3).n >= MAX_RESPOSTAS) {
      this.#faz('update conversas set humano = ? where cliente = ?', agora + HORA, cliente);
      esperar();
      return;
    }

    // Quem pediu para parar não recebe mais nada do robô: insistir é o que faz o cliente denunciar o número.
    if (PARAR.test(texto.trim())) {
      this.#faz('update conversas set parou = 1, estado = null, opcoes = null, nao_lidas = 0 where cliente = ?', cliente);
      await this.#garantir(conv, 'Tudo bem, não vou mais responder por aqui. Se mudar de ideia, é só mandar *menu*. 💜');
      return;
    }
    const estado = JSON.parse(this.#cofre.abrir(conv.estado) || 'null');
    const r = this.#cancelarEnviado(cliente, estado, texto)
      || responder(this.loja, estado, escolha(texto, JSON.parse(this.#cofre.abrir(conv.opcoes) || '[]')), { nome: conv.nome });
    const msgs = r.msgs.map(emTexto), eu = primeiroNome(conv.nome);
    this.#cofre.junto(() => {
      if (r.pedido && this.#um("select count(*) as n from pedidos where cliente = ? and status = 'novo'", cliente).n >= MAX_PEDIDOS)
        msgs.push({ texto: `Você já tem ${MAX_PEDIDOS} pedidos esperando a nossa resposta. Assim que a gente responder, dá para fazer outro, combinado?`, opcoes: [] });
      else if (r.pedido) {
        const hoje = new Date(); hoje.setHours(0, 0, 0, 0);
        const numero = this.#um('select coalesce(max(numero), 0) + 1 as n from pedidos where criado >= ?', hoje.getTime()).n;
        // O id vem do relógio para nunca repetir o de um banco antigo: as vendas do Vendaí apontam para ele.
        this.#faz('insert into pedidos (id, numero, cliente, dados, criado) values (max(?, (select coalesce(max(id), 0) + 1 from pedidos)), ?, ?, ?, ?)',
          agora, numero, cliente, this.#cofre.cifrar(JSON.stringify(r.pedido)), agora);
        msgs.push({ texto: `Prontinho${eu ? ', ' + eu : ''}! Seu pedido *#${numero}* foi enviado para a nossa equipe (${brl(r.pedido.total)}). Assim que ele for aceito, eu te aviso por aqui. 💜`, opcoes: [] });
      }
      this.#faz('update conversas set estado = ?, opcoes = ?, humano = ?, nao_lidas = ? where cliente = ?', this.#cofre.cifrar(JSON.stringify(r.estado)),
        this.#cofre.cifrar(JSON.stringify(msgs.length ? msgs.at(-1).opcoes : [])), r.chamar ? agora + HORA : 0, r.chamar ? 1 : 0, cliente);
    });
    this.#mudou(); // o pedido toca na loja sem esperar as mensagens saírem
    if (msgs.length) await this.#garantir(conv, msgs.map(m => m.texto).join('\n\n')); // uma resposta só para cada mensagem do cliente
  }

  /** "cancelar" depois de confirmar vale para o pedido que já foi para a loja. */
  #cancelarEnviado(cliente, estado, texto) {
    if (!/^(quero )?cancela(r|do)?( (o |meu )?pedido)?[\s.!]*$/i.test(texto.trim()) || estado?.carrinho?.length) return null;
    const p = this.#um("select id, numero, status from pedidos where cliente = ? and criado > ? and status not in ('recusado', 'cancelado') order by id desc limit 1",
      cliente, Date.now() - 12 * HORA);
    if (!p) return null;
    const diz = text => [{ kind: 'text', text }];
    if (p.status !== 'novo')
      return { estado, chamar: true, msgs: diz(`Seu pedido *#${p.numero}* já foi aceito e pode estar em preparo. Chamei alguém da nossa equipe para ver o cancelamento com você.`) };
    this.#faz("update pedidos set status = 'cancelado' where id = ?", p.id);
    return { estado, msgs: diz(`Tudo bem, pedido *#${p.numero}* cancelado! Quando bater a vontade, é só mandar um oi. 💜`) };
  }

  /** O que o Vendaí busca a cada poucos segundos. */
  novidades() {
    return {
      cardapio: !!this.loja,
      esperando: this.#um('select count(*) as n from conversas where nao_lidas > 0').n,
      pedidos: this.#todos("select id, numero, cliente, dados, status from pedidos where status = 'novo' order by id").map(({ dados, ...p }) => ({ ...p, ...JSON.parse(this.#cofre.abrir(dados)) }))
    };
  }

  /** Pedidos do Vendaí. Erro com texto para a pessoa ler. */
  async acao(acao, b) {
    const conv = () => {
      const c = this.#conversa(String(b.cliente));
      if (!c) throw new Error('Conversa não encontrada.');
      return c;
    };
    switch (acao) {
      case 'cardapio':
        this.loja = { nome: b.nome, aberto: !!b.aberto, entrega: !!b.entrega, taxa: Number(b.taxa) || 0, cardapio: b.cardapio,
          versao: createHash('sha256').update(JSON.stringify([b.cardapio, b.entrega, b.taxa])).digest('base64') };
        return {};
      case 'conversas':
        return { conversas: this.#todos(`select cliente, nome, atualizado, nao_lidas as naoLidas, humano, parou,
          (select texto from falas f where f.cliente = c.cliente order by f.id desc limit 1) as ultima
          from conversas c order by (nao_lidas > 0) desc, atualizado desc limit 100`)
          .map(({ parou, ...c }) => ({ ...c, nome: this.#cofre.abrir(c.nome), ultima: this.#cofre.abrir(c.ultima), humano: !!parou || c.humano > Date.now(), atualizado: new Date(c.atualizado) })) };
      case 'conversa': {
        const c = conv();
        if (c.nao_lidas) { this.#faz('update conversas set nao_lidas = 0 where cliente = ?', c.cliente); this.#mudou(); }
        return { humano: !!c.parou || c.humano > Date.now(), falas: this.#todos('select id, de, texto, criado from falas where cliente = ? order by id desc limit 100', c.cliente)
          .reverse().map(f => ({ ...f, texto: this.#cofre.abrir(f.texto), criado: new Date(f.criado) })) };
      }
      case 'assumir':
        this.#faz('update conversas set humano = ?, nao_lidas = 0, parou = parou and ? where cliente = ?', b.humano ? Date.now() + HORA : 0, b.humano ? 1 : 0, conv().cliente);
        return {};
      case 'responder': {
        const c = conv(), texto = String(b.texto || '').trim();
        if (!texto) throw new Error('Escreva a mensagem.');
        // Cala o robô antes de mandar, para os dois não falarem juntos.
        this.#faz('update conversas set humano = ?, nao_lidas = 0 where cliente = ?', Date.now() + HORA, c.cliente);
        await this.#mandar(c, texto, 'loja');
        return {};
      }
      case 'status': return this.#naFila(this.#um('select cliente from pedidos where id = ?', Number(b.id))?.cliente, () => this.#status(b));
      default: throw new Error('Ação desconhecida.');
    }
  }

  async #status({ id, status, motivo }) {
    const p = this.#um('select * from pedidos where id = ?', Number(id));
    if (!p) throw new Error('Pedido não encontrado.');
    // Repetir o mesmo aviso (o Vendaí não recebeu a resposta e tentou de novo) não manda outra mensagem.
    if (p.status === status) return { repetido: true };
    if (p.status === 'cancelado') throw new Error(`O cliente cancelou o pedido #${p.numero}.`);
    if (['aceito', 'recusado'].includes(status) && p.status !== 'novo') throw new Error('Esse pedido já foi respondido.');
    const nome = this.loja?.nome || 'loja', eu = primeiroNome(this.#conversa(p.cliente)?.nome), total = brl(JSON.parse(this.#cofre.abrir(p.dados)).total);
    const texto = {
      aceito: `Boa notícia${eu ? ', ' + eu : ''}! Seu pedido *#${p.numero}* foi aceito (${total}) e já estamos preparando. 💜`,
      recusado: `Poxa${eu ? ', ' + eu : ''}, dessa vez não conseguimos aceitar seu pedido *#${p.numero}*. 😕${motivo ? ` Motivo: ${motivo}` : ''}`,
      pronto: `Seu pedido *#${p.numero}* está pronto! 🛍️ É só vir retirar aqui: *${nome}*.`,
      saiu: `Seu pedido *#${p.numero}* saiu para entrega! 🛵 Já já chega aí.`,
      cancelado: `Poxa${eu ? ', ' + eu : ''}, precisamos cancelar seu pedido *#${p.numero}*. 😕 Se quiser entender o motivo, é só digitar *atendente*.`
    }[status];
    if (!texto) throw new Error('Status inválido.');
    this.#faz('update pedidos set status = ? where id = ?', status, p.id);
    const foi = await this.#garantir(this.#conversa(p.cliente), texto);
    return foi ? {} : { aviso: 'O WhatsApp está sem conexão. O aviso ao cliente vai sair sozinho quando ela voltar.' };
  }
}
