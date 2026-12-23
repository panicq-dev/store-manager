// O robô do WhatsApp, aberto pelo Vendaí: node robo.mjs <pasta>. Liga como um aparelho conectado (QR Code), sem a API da Meta.
// Conversa com o Vendaí por linhas de JSON: recebe {pedido, acao, ...} e devolve {pedido, ...} ou {pedido, falhou}.
// A primeira linha é {acao: 'abrir', chave}. Quando algo muda sem o Vendaí pedir, manda {mudou: true}.
import { mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { createInterface } from 'node:readline';
import { setTimeout as dormir } from 'node:timers/promises';
import makeWASocket, { DisconnectReason, extractMessageContent, generateMessageIDV2, isLidUser, isPnUser, jidDecode, jidNormalizedUser } from 'baileys';
import { Atendimento } from './lib/atendimento.js';
import { Cofre } from './lib/cofre.js';
import { abrirSessao } from './lib/sessao.js';

const pasta = process.argv[2];
mkdirSync(pasta, { recursive: true });

// A biblioteca escreve no console: a saída é só do Vendaí.
const dizer = process.stdout.write.bind(process.stdout);
console.log = console.info = console.warn = console.error = () => {};
const mudo = { level: 'silent', child: () => mudo, trace() {}, debug() {}, info() {}, warn() {}, error() {}, fatal() {} };

let cofre, atendimento, sock, vez = 0, falhas = 0, espera;
/** situacao: parado (sem QR), ligando, qr, ligado, desligado (o celular tirou o aparelho) ou erro. */
let estado = { situacao: 'parado' };
const mudou = () => dizer('{"mudou":true}\n');
const passar = novo => { estado = novo; mudou(); };
const enviadas = new Map(); // id → texto: separa o que o robô mandou do que a loja mandou pelo celular

const INTERVALO = 1000; // entre duas mensagens do número, para qualquer cliente: nada sai em rajada, nem os avisos guardados numa queda
let livre = 0;
async function enviar(jid, texto, digitando) {
  const ligado = () => { if (estado.situacao !== 'ligado') throw new Error('O WhatsApp está sem conexão.'); };
  ligado();
  const hora = Math.max(Date.now(), livre);
  livre = hora + INTERVALO;
  await dormir(hora - Date.now());
  ligado();
  if (digitando) {
    await sock.sendPresenceUpdate('composing', jid).catch(() => {});
    await dormir(Math.min(3000, 1000 + texto.length * 5));
    ligado();
  }
  const messageId = generateMessageIDV2(sock.user?.id);
  enviadas.set(messageId, texto);
  if (enviadas.size > 1000) enviadas.delete(enviadas.keys().next().value);
  await sock.sendMessage(jid, { text: texto }, { messageId });
  return messageId;
}

function abrir(chave) {
  if (cofre) return;
  cofre = new Cofre(join(pasta, 'robo.db'), Buffer.from(String(chave), 'base64'));
  atendimento = new Atendimento(cofre, enviar, mudou);
}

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
  const quando = Number(messageTimestamp) * 1000;
  // Conversa de antes de ligar o robô não é com ele.
  if (!cliente || quando < Number(cofre.ler('ligado', 'desde'))) return;
  await atendimento.receber({ id: key.id, jid: jidNormalizedUser(key.remoteJid), cliente, nome: key.fromMe ? null : pushName, texto, minha: !!key.fromMe, quando });
}

function ligar() {
  clearTimeout(espera);
  const minha = ++vez;
  passar({ situacao: 'ligando' });
  const auth = abrirSessao(cofre);
  if (!auth.state.creds.me) cofre.gravar('ligado', 'desde', String(Date.now() - 60e3));
  sock = makeWASocket({
    auth: auth.state, logger: mudo, browser: ['Vendai', 'Chrome', '1.0.0'],
    markOnlineOnConnect: false, // senão o celular da loja para de tocar
    syncFullHistory: false, shouldSyncHistoryMessage: () => false,
    getMessage: async key => {
      const t = enviadas.get(key.id) ?? atendimento.mensagem(key.id);
      return t == null ? undefined : { conversation: t };
    }
  });
  sock.ev.on('creds.update', () => { if (minha === vez) auth.saveCreds(); }); // uma conexão já desligada não regrava a sessão apagada
  sock.ev.on('messages.upsert', async ({ messages, requestId }) => {
    if (requestId) return;
    for (const m of messages) try { await chegou(m); } catch (e) { process.stderr.write(`mensagem: ${e.message}\n`); }
  });
  sock.ev.on('connection.update', u => {
    if (minha !== vez) return;
    if (u.qr) passar({ situacao: 'qr', qr: u.qr });
    if (u.connection === 'open') {
      falhas = 0;
      passar({ situacao: 'ligado', numero: jidDecode(sock.user.id)?.user });
      atendimento.conectou().catch(() => {}); // caiu de novo: o que falta sai na próxima
    }
    if (u.connection !== 'close') return;
    const codigo = u.lastDisconnect?.error?.output?.statusCode;
    if (codigo === DisconnectReason.loggedOut) {
      vez++;
      cofre.apagarSessao();
      passar({ situacao: 'desligado' });
    } else if (codigo === DisconnectReason.forbidden) passar({ situacao: 'erro', erro: 'O WhatsApp recusou este número. Ele pode ter sido bloqueado: confira no celular.' });
    else if (codigo === DisconnectReason.connectionReplaced) passar({ situacao: 'erro', erro: 'O robô deste número foi aberto em outro computador.' });
    else if (codigo !== DisconnectReason.restartRequired && !auth.state.creds.me) passar({ situacao: 'parado' }); // ninguém leu o QR a tempo
    else {
      passar({ situacao: 'ligando' });
      espera = setTimeout(ligar, codigo === DisconnectReason.restartRequired ? 0 : Math.min(60e3, 3000 * 2 ** falhas++));
    }
  });
}

async function sair() {
  clearTimeout(espera);
  vez++;
  if (estado.situacao === 'ligado') await sock.logout().catch(() => {});
  else sock?.end?.(undefined);
  cofre.apagarSessao();
  estado = { situacao: 'parado' };
}

async function atender({ acao, ...b }) {
  if (acao === 'abrir') { abrir(b.chave); return {}; }
  if (!cofre) throw new Error('O robô não conseguiu abrir os dados dele. Reinicie o Vendaí.');
  if (acao === 'estado') return { ...estado, ...atendimento.novidades() };
  if (acao === 'ligar') { if (!['ligando', 'qr', 'ligado'].includes(estado.situacao)) ligar(); return estado; }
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
