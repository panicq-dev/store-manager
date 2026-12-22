// O atendimento da loja: guarda conversas e pedidos neste computador e decide quem responde, o robô ou uma pessoa.
import { DatabaseSync } from 'node:sqlite';
import { responder } from './bot.js';
import { brl } from './cardapio.js';
import { emTexto, escolha } from './menu.js';

const HORA = 3600e3, DIA = 24 * HORA;

export class Atendimento {
  #db; #enviar; #fila = Promise.resolve();
  /** Loja e cardápio, mandados pelo Vendaí. Sem isso o robô só anota as mensagens. */
  loja = null;

  /** enviar(jid, texto): manda pelo WhatsApp. */
  constructor(arquivo, enviar) {
    this.#enviar = enviar;
    this.#db = new DatabaseSync(arquivo);
    this.#db.exec(`pragma journal_mode = wal;
      create table if not exists conversas (cliente text primary key, jid text not null, nome text, estado text, opcoes text,
        humano integer not null default 0, nao_lidas integer not null default 0, atualizado integer not null);
      create table if not exists falas (id integer primary key autoincrement, cliente text not null, de text not null, texto text not null, criado integer not null);
      create index if not exists falas_cliente on falas (cliente, id);
      create table if not exists pedidos (id integer primary key, numero integer not null, cliente text not null, dados text not null,
        status text not null default 'novo', criado integer not null);`);
    // LGPD: não guarda para sempre.
    const limite = Date.now() - 30 * DIA;
    this.#db.prepare('delete from falas where criado < ?').run(limite);
    this.#db.prepare('delete from conversas where atualizado < ?').run(limite);
    this.#db.prepare("delete from pedidos where criado < ? and status <> 'novo'").run(limite);
  }

  fechar() { this.#db.close(); }

  #um(sql, ...v) { return this.#db.prepare(sql).get(...v); }
  #todos(sql, ...v) { return this.#db.prepare(sql).all(...v); }
  #faz(sql, ...v) { return this.#db.prepare(sql).run(...v); }
  #falar(cliente, de, texto) { this.#faz('insert into falas (cliente, de, texto, criado) values (?, ?, ?, ?)', cliente, de, texto.slice(0, 4096), Date.now()); }

  async #mandar(conv, texto, de = 'robo') {
    await this.#enviar(conv.jid, texto);
    this.#falar(conv.cliente, de, texto);
  }

  /** Uma mensagem por vez, na ordem em que chegou. m = { jid, cliente, nome, texto, minha, quando } */
  receber(m) {
    const r = this.#fila.then(() => this.#tratar(m));
    this.#fila = r.catch(() => {});
    return r;
  }

  async #tratar({ jid, cliente, nome = null, texto, minha = false, quando = Date.now() }) {
    const agora = Date.now(), velha = agora - quando > 10 * 60e3;
    this.#faz(`insert into conversas (cliente, jid, nome, atualizado) values (?, ?, ?, ?)
      on conflict (cliente) do update set jid = excluded.jid, nome = coalesce(excluded.nome, nome), atualizado = excluded.atualizado`, cliente, jid, nome, quando);
    this.#falar(cliente, minha ? 'loja' : 'cliente', texto);
    if (minha) {
      // Alguém da loja respondeu pelo celular: o robô se cala nessa conversa.
      if (!velha) this.#faz('update conversas set humano = ?, nao_lidas = 0 where cliente = ?', agora + HORA, cliente);
      return;
    }
    const conv = this.#um('select * from conversas where cliente = ?', cliente);
    if (conv.humano > agora) { this.#faz('update conversas set nao_lidas = nao_lidas + 1 where cliente = ?', cliente); return; }
    // Mensagem de quando o Vendaí estava fechado: responder horas depois só confunde.
    if (velha || !this.loja) return;

    const r = responder(this.loja, JSON.parse(conv.estado || 'null'), escolha(texto, JSON.parse(conv.opcoes || '[]')), { nome: conv.nome });
    const msgs = r.msgs.map(emTexto);
    let numero;
    if (r.pedido) {
      const hoje = new Date(); hoje.setHours(0, 0, 0, 0);
      numero = this.#um('select coalesce(max(numero), 0) + 1 as n from pedidos where criado >= ?', hoje.getTime()).n;
      // O id vem do relógio para nunca repetir o de um banco antigo: as vendas do Vendaí apontam para ele.
      this.#faz('insert into pedidos (id, numero, cliente, dados, criado) values (max(?, (select coalesce(max(id), 0) + 1 from pedidos)), ?, ?, ?, ?)', agora, numero, cliente, JSON.stringify(r.pedido), agora);
      msgs.push({ texto: `Pedido *#${numero}* enviado para a ${this.loja.nome} (${brl(r.pedido.total)}). Assim que a loja aceitar, eu te aviso aqui. 🙌`, opcoes: [] });
    }
    this.#faz('update conversas set estado = ?, opcoes = ?, humano = ?, nao_lidas = ? where cliente = ?',
      JSON.stringify(r.estado), JSON.stringify(msgs.length ? msgs.at(-1).opcoes : []), r.chamar ? agora + HORA : 0, r.chamar ? 1 : 0, cliente);
    for (const m of msgs) await this.#mandar(conv, m.texto);
  }

  /** O que o Vendaí busca a cada poucos segundos. */
  novidades() {
    return {
      cardapio: !!this.loja,
      esperando: this.#um('select count(*) as n from conversas where nao_lidas > 0 and humano > ?', Date.now()).n,
      pedidos: this.#todos("select id, numero, cliente, dados, status from pedidos where status = 'novo' order by id").map(({ dados, ...p }) => ({ ...p, ...JSON.parse(dados) }))
    };
  }

  /** Pedidos do Vendaí. Erro com texto para a pessoa ler. */
  async acao(acao, b) {
    const conv = () => {
      const c = this.#um('select * from conversas where cliente = ?', String(b.cliente));
      if (!c) throw new Error('Conversa não encontrada.');
      return c;
    };
    switch (acao) {
      case 'cardapio': this.loja = { nome: b.nome, aberto: !!b.aberto, entrega: !!b.entrega, taxa: Number(b.taxa) || 0, cardapio: b.cardapio }; return {};
      case 'conversas':
        return { conversas: this.#todos(`select cliente, nome, atualizado, nao_lidas as naoLidas, humano,
          (select texto from falas f where f.cliente = c.cliente order by f.id desc limit 1) as ultima
          from conversas c order by (nao_lidas > 0) desc, atualizado desc limit 100`)
          .map(c => ({ ...c, humano: c.humano > Date.now(), atualizado: new Date(c.atualizado) })) };
      case 'conversa': {
        const c = conv();
        this.#faz('update conversas set nao_lidas = 0 where cliente = ?', c.cliente);
        return { humano: c.humano > Date.now(), falas: this.#todos('select id, de, texto, criado from falas where cliente = ? order by id desc limit 100', c.cliente)
          .reverse().map(f => ({ ...f, criado: new Date(f.criado) })) };
      }
      case 'assumir':
        this.#faz('update conversas set humano = ?, nao_lidas = 0 where cliente = ?', b.humano ? Date.now() + HORA : 0, conv().cliente);
        return {};
      case 'responder': {
        const c = conv(), texto = String(b.texto || '').trim();
        if (!texto) throw new Error('Escreva a mensagem.');
        // Cala o robô antes de mandar, para os dois não falarem juntos.
        this.#faz('update conversas set humano = ?, nao_lidas = 0 where cliente = ?', Date.now() + HORA, c.cliente);
        await this.#mandar(c, texto, 'loja');
        return {};
      }
      case 'status': return this.#status(b);
      default: throw new Error('Ação desconhecida.');
    }
  }

  async #status({ id, status, motivo }) {
    const p = this.#um('select * from pedidos where id = ?', Number(id));
    if (!p) throw new Error('Pedido não encontrado.');
    // Repetir o mesmo aviso (o Vendaí não recebeu a resposta e tentou de novo) não manda outra mensagem.
    if (p.status === status) return { repetido: true };
    if (['aceito', 'recusado'].includes(status) && p.status !== 'novo') throw new Error('Esse pedido já foi respondido.');
    const nome = this.loja?.nome || 'loja', total = brl(JSON.parse(p.dados).total);
    const texto = {
      aceito: `✅ A ${nome} aceitou seu pedido *#${p.numero}* (${total}). Já estamos preparando!`,
      recusado: `😕 A ${nome} não conseguiu aceitar seu pedido *#${p.numero}*.${motivo ? ` Motivo: ${motivo}` : ''}`,
      pronto: `🛍️ Seu pedido *#${p.numero}* está pronto para retirar na ${nome}.`,
      saiu: `🛵 Seu pedido *#${p.numero}* saiu para entrega!`
    }[status];
    if (!texto) throw new Error('Status inválido.');
    this.#faz('update pedidos set status = ? where id = ?', status, p.id);
    try { await this.#mandar(this.#um('select * from conversas where cliente = ?', p.cliente), texto); }
    catch (e) { return { aviso: 'O pedido foi atualizado, mas a mensagem não chegou ao cliente: ' + e.message }; }
    return {};
  }
}
