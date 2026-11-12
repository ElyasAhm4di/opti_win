// Faux moteur pour développer et tester l'interface sans Windows.
// Il sert ui/ et imite l'API du serveur PowerShell (src/OptiWin.Server.ps1) à partir des vrais fichiers data/*.json.
//
//   node tests/mock-server.mjs            -> http://127.0.0.1:47816/?t=demo
//   MOCK_DENY_UAC=1  refuse l'élévation   MOCK_FAIL=<id>  fait échouer un réglage   MOCK_ALL_OFF=1  rien d'activé

import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { dirname, join, extname } from 'node:path';
import { fileURLToPath } from 'node:url';

export const ROOT = join(dirname(fileURLToPath(import.meta.url)), '..');
export const MODULE_KEYS = ['Explorateur', 'Bureau', 'Recherche', 'Tranquillite', 'Developpeur', 'Applications'];
const TOKEN = 'demo';
const TYPES = { '.html': 'text/html; charset=utf-8', '.css': 'text/css; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.svg': 'image/svg+xml' };

export async function loadData() {
  const modules = [];
  const tweaks = [];
  for (const key of MODULE_KEYS) {
    const doc = JSON.parse(await readFile(join(ROOT, 'data', `${key}.json`), 'utf8'));
    modules.push({ key: doc.key, label: doc.label, description: doc.description, optIn: !!doc.optIn });
    for (const t of doc.tweaks) tweaks.push({ ...t, module: doc.key });
  }
  return { modules, tweaks };
}

function techLines(t) {
  const kind = t.kind || 'Registry';
  if (kind === 'Registry') {
    return t.registry.map((e) => `${e.path}\\${e.name === '' ? '(par défaut)' : e.name} = ${e.value === '' ? '""' : e.value}`);
  }
  if (kind === 'Winget') return [`Installe le paquet « ${t.packageId} » avec winget, le gestionnaire de paquets de Windows.`];
  if (kind === 'Appx') return [`Désinstalle le paquet « ${t.packageName} » pour votre compte uniquement.`];
  return [t.detail || ''];
}

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

export async function startMock({ port = 47816, build = 22631, isAdmin = false, accent = '#0067c0', env = process.env } = {}) {
  const { modules, tweaks } = await loadData();
  const byId = new Map(tweaks.map((t) => [t.id, t]));

  // État simulé du « PC ».
  const applied = new Set(env.MOCK_ALL_OFF ? [] : [
    'explorateur.fichiers-caches', 'bureau.historique-presse-papier', 'bureau.demarrer-sans-promotions',
    'tranquillite.id-publicitaire', 'tranquillite.astuces', 'tranquillite.bienvenue-apres-maj',
    'developpeur.installer-windows-terminal', 'developpeur.windows-terminal-par-defaut', 'applications.cortana',
  ]);
  const history = new Map(); // id -> appliedAt
  const unavailable = new Map([['developpeur.git-chemins-longs', "Git n'est pas installé"]]);
  const pending = { explorer: 0, session: false, reboot: false };
  let order = 0;

  const kindOf = (t) => t.kind || 'Registry';
  const slow = (t) => kindOf(t) === 'Winget' || kindOf(t) === 'Appx';

  function statusOf(t, { skipSlow = false } = {}) {
    if (t.minBuild && build < t.minBuild) return ['NonApplicable', `nécessite Windows build ${t.minBuild} ou plus récent`];
    if (unavailable.has(t.id)) return ['NonApplicable', unavailable.get(t.id)];
    if (skipSlow && slow(t)) return ['Verification', null];
    if (applied.has(t.id)) return ['Applique', null];
    return [t.recommended ? 'AFaire' : 'Optionnel', null];
  }

  function dto(t, options) {
    const [status, reason] = statusOf(t, options);
    const kind = kindOf(t);
    return {
      id: t.id, module: t.module, section: t.section || null, title: t.title, why: t.why,
      recommended: !!t.recommended, advanced: !!t.advanced, admin: !!t.admin,
      reversible: t.reversible !== undefined ? !!t.reversible : kind !== 'Appx',
      kind, restart: t.restart || null, warning: t.warning || null, preview: t.preview || null,
      tech: techLines(t), status, reason,
      byOptiWin: history.has(t.id), appliedAt: history.get(t.id) || null,
    };
  }

  function note(t) {
    if (t.restart === 'Explorer') pending.explorer += 1;
    if (t.restart === 'Session') pending.session = true;
    if (t.restart === 'Redemarrage') pending.reboot = true;
  }

  async function change(ids, on) {
    const results = [];
    const elevated = ids.map((id) => byId.get(id)).filter((t) => t && t.admin && !isAdmin);
    if (elevated.length) await sleep(500); // la fenêtre d'autorisation de Windows
    for (const id of ids) {
      const t = byId.get(id);
      if (!t) continue;
      if (slow(t)) await sleep(kindOf(t) === 'Winget' ? 1200 : 400);
      if (t.admin && !isAdmin && env.MOCK_DENY_UAC) {
        results.push({ id, ok: false, error: "L'autorisation administrateur a été refusée." });
        continue;
      }
      if (env.MOCK_FAIL === id) {
        results.push({ id, ok: false, error: "Accès refusé à la clé de registre." });
        continue;
      }
      if (on) {
        if (!applied.has(id)) { applied.add(id); note(t); }
        if (!history.has(id)) history.set(id, new Date(Date.now() + order++ * 1000).toISOString().slice(0, 19));
      } else if (history.has(id)) {
        history.delete(id);
        const reversible = t.reversible !== false && kindOf(t) !== 'Appx';
        if (reversible && applied.has(id)) { applied.delete(id); note(t); }
      }
      results.push({ id, ok: true, error: null });
    }
    return { results, tweaks: ids.filter((id) => byId.has(id)).map((id) => dto(byId.get(id))), pending };
  }

  const send = (res, status, body, type = 'application/json; charset=utf-8') => {
    res.writeHead(status, {
      'Content-Type': type,
      'Cache-Control': 'no-store',
      'X-Content-Type-Options': 'nosniff',
      'Content-Security-Policy': "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'",
    });
    res.end(typeof body === 'string' || Buffer.isBuffer(body) ? body : JSON.stringify(body));
  };

  const server = createServer(async (req, res) => {
    const url = new URL(req.url, `http://${req.headers.host}`);
    try {
      if (!url.pathname.startsWith('/api/')) {
        const name = url.pathname === '/' ? 'index.html' : url.pathname.slice(1);
        if (!/^[\w.-]+$/.test(name) || !TYPES[extname(name)]) return send(res, 404, { error: 'Introuvable' });
        try {
          return send(res, 200, await readFile(join(ROOT, 'ui', name)), TYPES[extname(name)]);
        } catch {
          return send(res, 404, { error: 'Introuvable' });
        }
      }

      const token = req.headers['x-optiwin-token'] || (url.pathname === '/api/bye' ? url.searchParams.get('t') : '');
      if (token !== TOKEN) return send(res, 403, { error: 'Jeton invalide' });

      let body = '';
      for await (const chunk of req) body += chunk;
      const json = body ? JSON.parse(body) : {};

      if (url.pathname === '/api/state' && req.method === 'GET') {
        await sleep(Number(env.MOCK_STATE_DELAY || 0));
        return send(res, 200, {
          app: { version: '1.0', windows: build >= 22000 ? 'Windows 11' : 'Windows 10', build, isAdmin, accent },
          modules,
          tweaks: tweaks.map((t) => dto(t, { skipSlow: true })),
          pending,
        });
      }
      if (url.pathname === '/api/check' && req.method === 'GET') {
        const t = byId.get(url.searchParams.get('id'));
        if (!t) return send(res, 404, { error: 'Réglage inconnu' });
        await sleep(kindOf(t) === 'Winget' ? 500 : 80);
        return send(res, 200, { tweaks: [dto(t)], pending });
      }
      if (url.pathname === '/api/apply' && req.method === 'POST') return send(res, 200, await change(json.ids || [], true));
      if (url.pathname === '/api/undo' && req.method === 'POST') return send(res, 200, await change(json.ids || [], false));
      if (url.pathname === '/api/restart-explorer' && req.method === 'POST') {
        await sleep(300);
        pending.explorer = 0;
        return send(res, 200, { pending });
      }
      if (url.pathname === '/api/ping' || url.pathname === '/api/bye') return send(res, 200, { ok: true });
      return send(res, 404, { error: 'Introuvable' });
    } catch (error) {
      return send(res, 500, { error: String(error.message || error) });
    }
  });

  await new Promise((resolve) => server.listen(port, '127.0.0.1', resolve));
  return {
    url: `http://127.0.0.1:${server.address().port}/?t=${TOKEN}`,
    close: () => new Promise((resolve) => server.close(resolve)),
    // Pour les tests : simule Windows qui remet un réglage à sa valeur d'origine.
    resetByWindows: (id) => applied.delete(id),
  };
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  const mock = await startMock({ port: Number(process.env.PORT || 47816) });
  console.log(`Interface de démonstration : ${mock.url}`);
}
