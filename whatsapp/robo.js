// O robô do WhatsApp, aberto pelo Vendaí: node robo.mjs <pasta>. Liga como um aparelho conectado (QR Code), sem a API da Meta.
// Conversa com o Vendaí por linhas de JSON: recebe {pedido, acao, ...} e devolve {pedido, ...} ou {pedido, falhou}.
import { mkdirSync, rmSync } from 'node:fs';
import { join } from 'node:path';
import { createInterface } from 'node:readline';
import makeWASocket, { DisconnectReason, extractMessageContent, generateMessageIDV2, isLidUser, isPnUser, jidDecode, jidNormalizedUser, useMultiFileAuthState } from 'baileys';
import { Atendimento } from './lib/atendimento.js';

const pasta = process.argv[2], sessao = join(pasta, 'sessao');
mkdirSync(pasta, { recursive: true });

// A biblioteca escreve no console: a saída é só do Vendaí.
const dizer = process.stdout.write.bind(process.stdout);
console.log = console.info = console.warn = console.error = () => {};
const mudo = { level: 'silent', child: () => mudo, trace() {}, debug() {}, info() {}, warn() {}, error() {}, fatal() {} };

let sock, vez = 0, falhas = 0, espera;
/** situacao: parado (sem QR), ligando, qr, ligado, desligado (o celular tirou o aparelho) ou erro. */
let estado = { situacao: 'parado' };
const enviadas = new Map(); // id → texto: separa o que o robô mandou do que a loja mandou pelo celular

const atendimento = new Atendimento(join(pasta, 'conversas.db'), async (jid, texto) => {
  if (estado.situacao !== 'ligado') throw new Error('O WhatsApp está sem conexão.');
  const messageId = generateMessageIDV2(sock.user?.id);
  enviadas.set(messageId, texto);
  if (enviadas.size > 1000) enviadas.delete(enviadas.keys().next().value);
  await sock.sendMessage(jid, { text: texto }, { messageId });
});

const TIPOS = { imageMessage: 'foto', audioMessage: 'áudio', videoMessage: 'vídeo', documentMessage: 'documento', stickerMessage: 'figurinha', locationMessage: 'localização', contactMessage: 'contato' };
function lerTexto(message) {
  const c = extractMessageContent(message);
  if (!c) return null;
  const t = c.conversation || c.extendedTextMessage?.text || c.imageMessage?.caption || c.videoMessage?.caption;
  const tipo = Object.keys(TIPOS).find(k => c[k]);
  return t || (tipo ? `[${TIPOS[tipo]}: veja no celular]` : null); // reação, apagada etc.: ignora
}

/** O WhatsApp às vezes esconde o telefone atrás de um "lid": procura o número de verdade. */
async function telefone(key) {
  const jid = [key.remoteJid, key.remoteJidAlt].find(isPnUser) || await sock.signalRepository.lidMapping.getPNForLID(key.remoteJid).catch(() => null);
  return jidDecode(jid || key.remoteJid)?.user;
}

async function chegou({ key, message, messageTimestamp, pushName }) {
  // Só conversa com uma pessoa: nada de grupo, status ou canal.
  if (!isPnUser(key.remoteJid) && !isLidUser(key.remoteJid)) return;
  if (key.fromMe && enviadas.has(key.id)) return;
  const eu = [sock.user?.id, sock.user?.lid].filter(Boolean).map(jidNormalizedUser);
  if (eu.includes(jidNormalizedUser(key.remoteJid))) return; // conversa da loja com ela mesma
  const texto = lerTexto(message), cliente = texto && await telefone(key);
  if (!cliente) return;
  await atendimento.receber({ jid: jidNormalizedUser(key.remoteJid), cliente, nome: key.fromMe ? null : pushName, texto, minha: !!key.fromMe, quando: Number(messageTimestamp) * 1000 });
}

async function ligar() {
  clearTimeout(espera);
  const minha = ++vez;
  estado = { situacao: 'ligando' };
  let auth;
  try { auth = await useMultiFileAuthState(sessao); }
  catch { rmSync(sessao, { recursive: true, force: true }); auth = await useMultiFileAuthState(sessao); }
  if (minha !== vez) return;
  sock = makeWASocket({
    auth: auth.state, logger: mudo, browser: ['Vendai', 'Chrome', '1.0.0'],
    markOnlineOnConnect: false, // senão o celular da loja para de tocar
    syncFullHistory: false, shouldSyncHistoryMessage: () => false,
    getMessage: async key => enviadas.has(key.id) ? { conversation: enviadas.get(key.id) } : undefined
  });
  sock.ev.on('creds.update', auth.saveCreds);
  sock.ev.on('messages.upsert', async ({ messages, requestId }) => {
    if (requestId) return;
    for (const m of messages) try { await chegou(m); } catch (e) { process.stderr.write(`mensagem: ${e.message}\n`); }
  });
  sock.ev.on('connection.update', u => {
    if (minha !== vez) return;
    if (u.qr) estado = { situacao: 'qr', qr: u.qr };
    if (u.connection === 'open') { falhas = 0; estado = { situacao: 'ligado', numero: jidDecode(sock.user.id)?.user }; }
    if (u.connection !== 'close') return;
    const codigo = u.lastDisconnect?.error?.output?.statusCode;
    if (codigo === DisconnectReason.loggedOut) {
      rmSync(sessao, { recursive: true, force: true });
      estado = { situacao: 'desligado' };
    } else if (codigo === DisconnectReason.forbidden) estado = { situacao: 'erro', erro: 'O WhatsApp recusou este número. Ele pode ter sido bloqueado: confira no celular.' };
    else if (codigo === DisconnectReason.connectionReplaced) estado = { situacao: 'erro', erro: 'O robô deste número foi aberto em outro computador.' };
    else if (codigo !== DisconnectReason.restartRequired && !auth.state.creds.me) estado = { situacao: 'parado' }; // ninguém leu o QR a tempo
    else {
      estado = { situacao: 'ligando' };
      espera = setTimeout(ligar, codigo === DisconnectReason.restartRequired ? 0 : Math.min(60e3, 3000 * 2 ** falhas++));
    }
  });
}

async function sair() {
  clearTimeout(espera);
  vez++;
  if (estado.situacao === 'ligado') await sock.logout().catch(() => {});
  else sock?.end?.(undefined);
  rmSync(sessao, { recursive: true, force: true });
  estado = { situacao: 'parado' };
}

async function atender({ acao, ...b }) {
  if (acao === 'estado') return { ...estado, ...atendimento.novidades() };
  if (acao === 'ligar') { if (!['ligando', 'qr', 'ligado'].includes(estado.situacao)) await ligar(); return estado; }
  if (acao === 'sair') { await sair(); return {}; }
  return atendimento.acao(acao, b);
}

const linhas = createInterface({ input: process.stdin });
linhas.on('line', async linha => {
  let pedido;
  try {
    const { pedido: n, ...b } = JSON.parse(linha);
    pedido = n;
    dizer(JSON.stringify({ ...await atender(b), pedido }) + '\n');
  } catch (e) { dizer(JSON.stringify({ pedido, falhou: e.message }) + '\n'); }
});
linhas.on('close', () => { // o Vendaí fechou: dá tempo de gravar a sessão
  clearTimeout(espera);
  vez++;
  sock?.end?.(undefined);
  setTimeout(() => process.exit(0), 500);
});
process.on('unhandledRejection', e => process.stderr.write(`erro: ${e?.message}\n`));
