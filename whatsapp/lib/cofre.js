// O banco do robô neste computador. Sessão, nomes, mensagens e pedidos ficam cifrados: sem a chave, que o Vendaí guarda presa
// ao usuário do Windows, uma cópia do arquivo não abre o WhatsApp da loja nem mostra o que os clientes escreveram.
import { createCipheriv, createDecipheriv, randomBytes } from 'node:crypto';
import { DatabaseSync } from 'node:sqlite';

export class Cofre {
  #chave;

  /** chave: 32 bytes. */
  constructor(arquivo, chave) {
    if (chave?.length !== 32) throw new Error('A chave do robô é inválida.');
    this.#chave = chave;
    this.db = new DatabaseSync(arquivo);
    this.db.exec(`pragma journal_mode = wal; pragma secure_delete = on; pragma busy_timeout = 5000;
      create table if not exists sessao (tipo text, id text, valor blob, primary key (tipo, id));`);
    try { this.ler('cofre', 'teste'); }
    catch {
      // Outra chave (Windows ou usuário trocado): o que está aqui não abre mais. Começa do zero e a loja lê o QR Code de novo.
      const tabelas = this.db.prepare("select name from sqlite_master where type = 'table' and name not like 'sqlite_%'").all();
      for (const { name } of tabelas) this.db.exec(`delete from "${name}"`);
    }
    this.gravar('cofre', 'teste', 'ok');
  }

  cifrar(texto) {
    if (texto == null) return null;
    const iv = randomBytes(12), c = createCipheriv('aes-256-gcm', this.#chave, iv);
    const corpo = Buffer.concat([c.update(texto, 'utf8'), c.final()]);
    return Buffer.concat([iv, c.getAuthTag(), corpo]);
  }

  abrir(dado) {
    if (dado == null) return null;
    const b = Buffer.from(dado), d = createDecipheriv('aes-256-gcm', this.#chave, b.subarray(0, 12), { authTagLength: 16 });
    d.setAuthTag(b.subarray(12, 28));
    return d.update(b.subarray(28), undefined, 'utf8') + d.final('utf8');
  }

  ler(tipo, id) { return this.abrir(this.db.prepare('select valor from sessao where tipo = ? and id = ?').get(tipo, id)?.valor); }
  gravar(tipo, id, texto) {
    if (texto == null) this.db.prepare('delete from sessao where tipo = ? and id = ?').run(tipo, id);
    else this.db.prepare('insert or replace into sessao (tipo, id, valor) values (?, ?, ?)').run(tipo, id, this.cifrar(texto));
  }
  ids(tipo) { return this.db.prepare('select id from sessao where tipo = ?').all(tipo).map(l => l.id); }
  apagarSessao() { this.db.exec("delete from sessao where tipo <> 'cofre'"); }

  /** Tudo ou nada: o PC pode desligar no meio. */
  junto(faz) {
    this.db.exec('begin immediate');
    try { const r = faz(); this.db.exec('commit'); return r; }
    catch (e) { this.db.exec('rollback'); throw e; }
  }
}
