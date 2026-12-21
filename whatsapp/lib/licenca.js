// Confere a licença do Vendaí (a mesma que ativa o app). Só quem o dono ativou pode cadastrar número no servidor.
import { verify } from 'node:crypto';

// Chave PÚBLICA, igual à de src/StoreManager.Desktop/Services/LicenseKey.cs.
const PUBLICA = `-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEdqaEWQPBSgHFCG1gfBUCwj8v71qh
yzMzuZGfFN+tlb/RvpAw4kiK8uIv1cSJ5IVjap5jda+02E3Vl77yo4VcQw==
-----END PUBLIC KEY-----`;

/** { cliente, maquina } se a licença for verdadeira e estiver no prazo; senão null. */
export function lerLicenca(texto, publica = PUBLICA, agora = Date.now()) {
  const m = /^SM1\.([\w-]+)\.([\w-]+)$/.exec(String(texto || '').replace(/\s/g, ''));
  if (!m) return null;
  const dados = Buffer.from(m[1], 'base64url');
  if (!verify('sha256', dados, { key: publica, dsaEncoding: 'ieee-p1363' }, Buffer.from(m[2], 'base64url'))) return null;
  const [cliente, maquina, vence, ...resto] = dados.toString('utf8').split('|');
  if (resto.length || !/^\d{8}$/.test(vence || '')) return null;
  // Vale até o fim do dia do vencimento no horário de Brasília.
  const fim = Date.parse(`${vence.slice(0, 4)}-${vence.slice(4, 6)}-${vence.slice(6)}T23:59:59-03:00`);
  return agora <= fim ? { cliente: cliente.trim().toLowerCase(), maquina } : null;
}
