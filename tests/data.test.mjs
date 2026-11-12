// Vérifie la cohérence des réglages (data/*.json) et de ce que l'interface en attend.
// Sans dépendance :  node --test tests/data.test.mjs

import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { join } from 'node:path';
import { loadData, MODULE_KEYS, ROOT } from './mock-server.mjs';

const { modules, tweaks } = await loadData();
const kindOf = (t) => t.kind || 'Registry';
const core = await readFile(join(ROOT, 'src', 'OptiWin.Core.ps1'), 'utf8');
const previews = await readFile(join(ROOT, 'ui', 'previews.js'), 'utf8');
const app = await readFile(join(ROOT, 'ui', 'app.js'), 'utf8');

// Noms déclarés dans une table PowerShell du moteur : $script:<Table> = @{ 'nom' = ... }
function tableKeys(table) {
  const start = core.indexOf(`$script:${table} = @{`);
  assert.ok(start >= 0, `table ${table} introuvable dans le moteur`);
  const end = core.indexOf('\n}', start);
  return [...core.slice(start, end).matchAll(/^ {4}'([a-z0-9-]+)'\s*=/gm)].map((m) => m[1]);
}

test('six rubriques, dans le même ordre que le moteur', () => {
  assert.deepEqual(modules.map((m) => m.key), MODULE_KEYS);
  const declared = /\$script:OWModuleKeys = @\(([^)]*)\)/.exec(core)[1].match(/'([^']+)'/g).map((s) => s.slice(1, -1));
  assert.deepEqual(declared, MODULE_KEYS);
  for (const m of modules) {
    assert.ok(m.label && m.description, `${m.key} : libellé et description`);
    assert.match(app, new RegExp(`\\b${m.key}: '`), `${m.key} : icône définie dans l'interface`);
  }
});

test('identifiants uniques, en minuscules, préfixés par la rubrique', () => {
  const seen = new Set();
  for (const t of tweaks) {
    assert.match(t.id, /^[a-z0-9.-]+$/, t.id);
    assert.ok(t.id.startsWith(`${t.module.toLowerCase()}.`), `${t.id} doit commencer par ${t.module.toLowerCase()}.`);
    assert.ok(!seen.has(t.id), `doublon : ${t.id}`);
    seen.add(t.id);
  }
});

test('chaque réglage a un titre court et une explication lisible', () => {
  for (const t of tweaks) {
    assert.ok(t.title && t.title.length <= 60, `${t.id} : titre de 60 caractères au plus (${t.title?.length})`);
    assert.ok(t.why && t.why.length <= 170, `${t.id} : explication de 170 caractères au plus (${t.why?.length})`);
    assert.match(t.why, /[.!?]$/, `${t.id} : l'explication se termine par une ponctuation`);
    assert.ok(!/[‘’“”]/.test(JSON.stringify(t)), `${t.id} : pas de guillemets typographiques anglais`);
  }
});

test('champs connus uniquement', () => {
  const allowed = new Set(['id', 'module', 'section', 'title', 'why', 'recommended', 'advanced', 'admin', 'minBuild',
    'restart', 'warning', 'preview', 'kind', 'registry', 'handler', 'precondition', 'satisfied', 'detail',
    'packageId', 'packageName', 'reversible']);
  for (const t of tweaks) {
    for (const key of Object.keys(t)) assert.ok(allowed.has(key), `${t.id} : champ inconnu « ${key} »`);
    assert.ok(['Registry', 'Custom', 'Winget', 'Appx'].includes(kindOf(t)), `${t.id} : type ${kindOf(t)}`);
    if (t.restart) assert.ok(['Explorer', 'Session', 'Redemarrage'].includes(t.restart), `${t.id} : restart ${t.restart}`);
    if (t.minBuild !== undefined) assert.ok(Number.isInteger(t.minBuild) && t.minBuild > 10000, `${t.id} : minBuild`);
  }
});

test('valeurs de registre bien formées', () => {
  for (const t of tweaks.filter((x) => kindOf(x) === 'Registry')) {
    assert.ok(Array.isArray(t.registry) && t.registry.length > 0, `${t.id} : au moins une valeur`);
    for (const e of t.registry) {
      assert.match(e.path, /^HK(CU|LM)\\[^\\]/, `${t.id} : chemin ${e.path}`);
      assert.ok(!e.path.endsWith('\\'), `${t.id} : pas de barre oblique finale`);
      assert.equal(typeof e.name, 'string', `${t.id} : nom`);
      if (e.type === 'DWord') assert.ok(Number.isInteger(e.value) && e.value >= 0, `${t.id} : DWord entier`);
      else if (e.type === 'String') assert.equal(typeof e.value, 'string', `${t.id} : String`);
      else assert.fail(`${t.id} : type de valeur ${e.type}`);
    }
  }
});

test('droits administrateur : HKLM et stratégies marqués, et uniquement du registre', () => {
  for (const t of tweaks) {
    const system = (t.registry || []).some((e) => e.path.startsWith('HKLM\\') || e.path.startsWith('HKCU\\Software\\Policies\\'));
    if (system) assert.equal(t.admin, true, `${t.id} doit être marqué admin`);
    if (t.admin) assert.equal(kindOf(t), 'Registry', `${t.id} : un réglage admin doit être rejouable en mode élevé`);
  }
});

test('comportements nommés : ils existent dans le moteur', () => {
  const handlers = tableKeys('OWHandlers');
  const preconditions = tableKeys('OWPreconditions');
  const satisfied = tableKeys('OWSatisfied');
  for (const t of tweaks) {
    if (kindOf(t) === 'Custom') {
      assert.ok(handlers.includes(t.handler), `${t.id} : gestionnaire ${t.handler}`);
      assert.ok(t.detail, `${t.id} : description de ce qui est fait`);
    }
    if (t.precondition) assert.ok(preconditions.includes(t.precondition), `${t.id} : condition ${t.precondition}`);
    if (t.satisfied) assert.ok(satisfied.includes(t.satisfied), `${t.id} : test ${t.satisfied}`);
    if (kindOf(t) === 'Winget') assert.match(t.packageId || '', /^[\w.-]+\.[\w.-]+$/, `${t.id} : packageId`);
    if (kindOf(t) === 'Appx') assert.ok(t.packageName, `${t.id} : packageName`);
  }
});

test('aperçus : chaque nom correspond à un schéma dessiné', () => {
  for (const t of tweaks.filter((x) => x.preview)) {
    assert.match(previews, new RegExp(`^  ${t.preview}: \\(\\) =>`, 'm'), `${t.id} : aperçu ${t.preview}`);
  }
});

test('recommandations : ni installation, ni désinstallation, ni réglage avancé ou risqué', () => {
  for (const t of tweaks.filter((x) => x.recommended)) {
    assert.ok(['Registry', 'Custom'].includes(kindOf(t)), `${t.id} : type ${kindOf(t)}`);
    assert.ok(!t.advanced && !t.warning, `${t.id} : recommandé mais avancé ou avec avertissement`);
  }
  const optIn = new Set(modules.filter((m) => m.optIn).map((m) => m.key));
  const counted = tweaks.filter((t) => t.recommended && !optIn.has(t.module));
  assert.equal(counted.length, 18, 'réglages recommandés comptés sur l’accueil');
});
