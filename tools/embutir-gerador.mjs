// Monta a versão pessoal do gerador: chave privada e endereço do Neon dentro do HTML,
// cifrados com a senha do gerador (AES-GCM, PBKDF2 250 mil voltas). O arquivo gerado NUNCA vai para o GitHub.
// Uso: SENHA="..." BANCO="postgresql://..." node tools/embutir-gerador.mjs chave-privada.pem saida.html
import fs from 'node:fs';
import { webcrypto as crypto } from 'node:crypto';

const [pemPath, out] = process.argv.slice(2);
const senha = process.env.SENHA, banco = process.env.BANCO ?? '';
if (!pemPath || !out || !senha) {
  console.error('Uso: SENHA="..." BANCO="postgresql://..." node tools/embutir-gerador.mjs chave-privada.pem saida.html');
  process.exit(1);
}
const html = fs.readFileSync(new URL('../gerador/index.html', import.meta.url), 'utf8');
if (!html.includes('const EMBED = null;')) throw new Error('gerador/index.html sem o marcador EMBED');

const salt = crypto.getRandomValues(new Uint8Array(16)), iv = crypto.getRandomValues(new Uint8Array(12));
const base = await crypto.subtle.importKey('raw', new TextEncoder().encode(senha), 'PBKDF2', false, ['deriveKey']);
const aes = await crypto.subtle.deriveKey({ name: 'PBKDF2', salt, iterations: 250000, hash: 'SHA-256' }, base,
  { name: 'AES-GCM', length: 256 }, false, ['encrypt']);
const plain = JSON.stringify({ key: fs.readFileSync(pemPath, 'utf8'), db: banco });
const data = new Uint8Array(await crypto.subtle.encrypt({ name: 'AES-GCM', iv }, aes, new TextEncoder().encode(plain)));
const b64 = a => Buffer.from(a).toString('base64');
fs.writeFileSync(out, html.replace('const EMBED = null;', `const EMBED = ${JSON.stringify({ s: b64(salt), i: b64(iv), d: b64(data) })};`));
console.log('Pronto:', out);
