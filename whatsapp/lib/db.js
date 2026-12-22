import { neon } from '@neondatabase/serverless';
import { createHash } from 'node:crypto';

let _sql, pronto;
export function sql() {
  if (!process.env.DATABASE_URL) throw new Error('Falta DATABASE_URL nas variáveis da Vercel.');
  return (_sql ??= neon(process.env.DATABASE_URL));
}

export const hash = t => createHash('sha256').update(String(t)).digest('hex');

/** Cria as tabelas na primeira chamada. */
export async function tabelas() {
  if (pronto) return;
  const q = sql();
  await q`create table if not exists wa_lojas (
    id serial primary key, phone_id text unique not null, wa_token text not null, token_hash text unique not null,
    nome text not null default 'Loja', numero text, aberto boolean not null default true, entrega boolean not null default true,
    taxa numeric(10,2) not null default 0, cardapio jsonb, visto timestamptz, criado timestamptz not null default now())`;
  await q`create table if not exists wa_conversas (
    loja_id int not null, cliente text not null, estado jsonb, atualizado timestamptz not null default now(), primary key (loja_id, cliente))`;
  await q`create table if not exists wa_pedidos (
    id bigserial primary key, loja_id int not null, numero int not null, cliente text not null, nome text,
    tipo text not null, endereco text, pagamento text, troco text, itens jsonb not null, taxa numeric(10,2) not null default 0,
    total numeric(10,2) not null, status text not null default 'novo', motivo text, criado timestamptz not null default now())`;
  await q`create index if not exists wa_pedidos_loja on wa_pedidos (loja_id, status)`;
  await q`create table if not exists wa_msgs (id text primary key, criado timestamptz not null default now())`;
  // Quem cadastrou o número: o cliente da licença. É quem pode ligar o mesmo número em outro computador.
  await q`alter table wa_lojas add column if not exists licenca text`;
  await q`create table if not exists wa_codigos (
    id bigserial primary key, maquina text not null, phone_id text not null, tentativas int not null default 0, criado timestamptz not null default now())`;
  // Conversas que a loja acompanha no Vendaí. humano = até quando o robô fica calado.
  await q`alter table wa_conversas add column if not exists nome text`;
  await q`alter table wa_conversas add column if not exists humano timestamptz`;
  await q`alter table wa_conversas add column if not exists nao_lidas int not null default 0`;
  await q`create table if not exists wa_falas (
    id bigserial primary key, loja_id int not null, cliente text not null, de text not null, texto text not null, criado timestamptz not null default now())`;
  await q`create index if not exists wa_falas_conversa on wa_falas (loja_id, cliente, id)`;
  pronto = true;
}

/** LGPD: guarda pouco e por pouco tempo. */
export async function limpar() {
  const q = sql();
  await q`delete from wa_msgs where criado < now() - interval '2 days'`;
  await q`delete from wa_codigos where criado < now() - interval '2 days'`;
  await q`delete from wa_falas where criado < now() - interval '2 days'`;
  await q`delete from wa_conversas where atualizado < now() - interval '2 days'`;
  await q`delete from wa_pedidos where criado < now() - interval '30 days'`;
}
