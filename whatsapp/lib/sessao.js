// A sessão do WhatsApp (quem tem ela, tem o WhatsApp da loja) guardada no cofre.
import { BufferJSON, initAuthCreds, proto } from 'baileys';

export function abrirSessao(cofre) {
  const ler = (tipo, id) => JSON.parse(cofre.ler(tipo, id) ?? 'null', BufferJSON.reviver);
  const texto = v => JSON.stringify(v, BufferJSON.replacer);
  const creds = ler('creds', 'creds') || initAuthCreds();
  return {
    state: {
      creds,
      keys: {
        get(tipo, ids) {
          const r = {};
          for (const id of ids) {
            const v = ler(tipo, id);
            if (v != null) r[id] = tipo === 'app-state-sync-key' ? proto.Message.AppStateSyncKeyData.fromObject(v) : v;
          }
          return r;
        },
        set(dados) {
          cofre.junto(() => {
            for (const [tipo, itens] of Object.entries(dados))
              for (const [id, v] of Object.entries(itens)) cofre.gravar(tipo, id, v ? texto(v) : null);
          });
        },
        async *listIds(tipo) { yield* cofre.ids(tipo); }
      }
    },
    saveCreds: () => cofre.gravar('creds', 'creds', texto(creds))
  };
}
