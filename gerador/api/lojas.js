// API da lista de lojas do gerador (Vercel). Guarda no Neon só: loja, código do PC, vencimento e o código enviado.
// A chave privada NUNCA vem para o servidor: o código é assinado no aparelho.
// Variáveis na Vercel: DATABASE_URL (endereço do Neon) e GERADOR_SENHA (senha para entrar no gerador).
import { neon } from '@neondatabase/serverless';
import { timingSafeEqual } from 'node:crypto';

const sql = process.env.DATABASE_URL ? neon(process.env.DATABASE_URL) : null;
let ready;

// Cria as tabelas na primeira vez (ninguém precisa digitar SQL).
function setup() {
  ready ??= (async () => {
    await sql`create table if not exists lojas (
      pc text primary key,
      nome text not null,
      vence date not null,
      codigo text not null,
      atualizado timestamptz not null default now())`;
    await sql`create table if not exists codigos (
      id bigserial primary key,
      pc text not null,
      nome text not null,
      vence date not null,
      codigo text not null,
      criado timestamptz not null default now())`;
  })().catch(e => { ready = undefined; throw e; });
  return ready;
}

function allowed(req) {
  const secret = process.env.GERADOR_SENHA ?? '';
  const given = String(req.headers['x-senha'] ?? '');
  if (!secret) return false;
  const a = Buffer.from(secret), b = Buffer.from(given);
  return a.length === b.length && timingSafeEqual(a, b);
}

const PC = /^[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$/;
const DATE = /^\d{4}-\d{2}-\d{2}$/;

export default async function handler(req, res) {
  res.setHeader('Cache-Control', 'no-store');
  if (!sql || !process.env.GERADOR_SENHA)
    return res.status(500).json({ erro: 'Falta configurar DATABASE_URL e GERADOR_SENHA na Vercel.' });
  if (!allowed(req)) {
    await new Promise(r => setTimeout(r, 800)); // freia quem tenta adivinhar a senha
    return res.status(401).json({ erro: 'Senha errada.' });
  }
  try {
    await setup();
    if (req.method === 'GET') {
      const rows = await sql`select pc, nome, to_char(vence, 'YYYY-MM-DD') as vence, codigo from lojas order by vence`;
      return res.status(200).json(rows);
    }
    if (req.method === 'POST') {
      const { pc, nome, vence, codigo } = req.body ?? {};
      if (!PC.test(pc ?? '') || !DATE.test(vence ?? '') || typeof nome !== 'string' || !nome.trim()
          || typeof codigo !== 'string' || !codigo.startsWith('SM1.') || codigo.length > 2000 || nome.length > 200)
        return res.status(400).json({ erro: 'Dados inválidos.' });
      await sql`insert into lojas (pc, nome, vence, codigo) values (${pc}, ${nome.trim()}, ${vence}, ${codigo})
                on conflict (pc) do update set nome = excluded.nome, vence = excluded.vence, codigo = excluded.codigo, atualizado = now()`;
      await sql`insert into codigos (pc, nome, vence, codigo) values (${pc}, ${nome.trim()}, ${vence}, ${codigo})`;
      return res.status(200).json({ ok: true });
    }
    if (req.method === 'DELETE') {
      const pc = String(req.query?.pc ?? '');
      if (!PC.test(pc)) return res.status(400).json({ erro: 'Código do PC inválido.' });
      await sql`delete from lojas where pc = ${pc}`;
      return res.status(200).json({ ok: true });
    }
    res.setHeader('Allow', 'GET, POST, DELETE');
    return res.status(405).json({ erro: 'Método não aceito.' });
  } catch (e) {
    console.error(e);
    return res.status(500).json({ erro: 'Não consegui falar com o banco (Neon).' });
  }
}
