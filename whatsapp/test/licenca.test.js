import { test } from 'node:test';
import assert from 'node:assert/strict';
import { lerLicenca } from '../lib/licenca.js';
import { mesmoTelefone, telefoneBr } from '../lib/wa.js';

// Chave e licença de teste, geradas pelo License.Create do Vendaí (.NET).
const PUB = '-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEL2YkJZWpmA7aIq/CxpTbJ1fsQz+j\npn9nJ+7UbwOvh1JssCaLDv0q6An8/Ysxj9KrzxFoCbmWjO8BBYwycYfsXw==\n-----END PUBLIC KEY-----';
const LIC = 'SM1.QcOnYcOtIGRhIFZpbGF8QUJDREVGR0hKS0xNfDIwOTkxMjMx.Gxzc7mo5UZqcrQu1szEP98NhpWbtHNIe3kmdC5Vd7lklI_fMpYScQhH7dDSOhCoHaZHaSEiK18vGDarZLtlf8g';

test('aceita a licença feita pelo Vendaí e recusa vencida, mexida ou de outra chave', () => {
  assert.deepEqual(lerLicenca(LIC, PUB), { cliente: 'açaí da vila', maquina: 'ABCDEFGHJKLM' });
  assert.equal(lerLicenca(LIC, PUB, Date.parse('2100-01-01T12:00:00Z')), null);
  assert.equal(lerLicenca(LIC.replace('SM1.', 'SM1.A'), PUB), null);
  assert.equal(lerLicenca(LIC.slice(0, -4), PUB), null);
  assert.equal(lerLicenca(LIC), null);
  assert.equal(lerLicenca(''), null);
});

test('telefone do Brasil, com e sem o nono dígito', () => {
  assert.equal(telefoneBr('(11) 99999-0000'), '5511999990000');
  assert.equal(telefoneBr('+55 11 3333-4444'), '551133334444');
  assert.equal(telefoneBr('55 99999-0000'), '5555999990000');
  assert.equal(telefoneBr('99999-0000'), null);
  assert.ok(mesmoTelefone('+55 11 9999-0000', '5511999990000'));
  assert.ok(!mesmoTelefone('+55 21 9999-0000', '5511999990000'));
});
