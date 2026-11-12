// OptiWin — interface. JavaScript sans dépendance : tout est servi en local par le moteur PowerShell.
import { renderPreview } from './previews.js';

/* ============================================================================
   Outils
============================================================================ */

const $ = (selector) => document.querySelector(selector);

function h(tag, props, ...kids) {
  const el = document.createElement(tag);
  for (const [key, value] of Object.entries(props || {})) {
    if (value == null || value === false) continue;
    if (key === 'class') el.className = value;
    else if (key === 'text') el.textContent = value;
    else if (key.startsWith('on')) el.addEventListener(key.slice(2), value);
    else el.setAttribute(key, value === true ? '' : value);
  }
  for (const kid of kids.flat()) {
    if (kid == null || kid === false) continue;
    el.append(kid.nodeType ? kid : document.createTextNode(String(kid)));
  }
  return el;
}

const PATHS = {
  home: 'M2.5 7.4 8 2.8l5.5 4.6v5.6a.5.5 0 0 1-.5.5h-3v-3.6H6v3.6H3a.5.5 0 0 1-.5-.5z',
  folder: 'M2 4.5A1.5 1.5 0 0 1 3.5 3h2.6l1.4 1.5h5A1.5 1.5 0 0 1 14 6v5.5a1.5 1.5 0 0 1-1.5 1.5h-9A1.5 1.5 0 0 1 2 11.5z',
  desktop: 'M2.5 3h11v8.5h-11zM2.5 9h11M6 13.5h4',
  search: 'M7 11.5a4.5 4.5 0 1 0 0-9 4.5 4.5 0 0 0 0 9zM10.4 10.4l3.1 3.1',
  quiet: 'M5 11V7a3 3 0 0 1 4.6-2.5M11 7.6V11l1 1.5H6M6.9 13.4a1.2 1.2 0 0 0 2.2 0M2.5 2.5l11 11',
  terminal: 'M2.5 3.5h11v9h-11zM5 6.5l2 1.75L5 10M8.5 10H11',
  apps: 'M3 3h4v4H3zM9 3h4v4H9zM3 9h4v4H3zM9 9h4v4H9z',
  history: 'M3.3 8a4.7 4.7 0 1 0 1.4-3.3M3 3v2.3h2.3M8 5.5V8l1.8 1.2',
  chevronRight: 'M6 3.5 10.5 8 6 12.5',
  chevronDown: 'M3.5 6 8 10.5 12.5 6',
  shield: 'M8 2 3 4v3.5c0 3 2.1 5.3 5 6.5 2.9-1.2 5-3.5 5-6.5V4z',
  check: 'M3.5 8.5l3 3 6-7',
  close: 'M4 4l8 8M12 4l-8 8',
  warning: 'M8 2.5 14 13H2zM8 6.5v3M8 11.2v.3',
  info: 'M8 14A6 6 0 1 0 8 2a6 6 0 0 0 0 12zM8 7.3v3.4M8 5.2v.3',
};

const MODULE_ICON = {
  Explorateur: 'folder',
  Bureau: 'desktop',
  Recherche: 'search',
  Tranquillite: 'quiet',
  Developpeur: 'terminal',
  Applications: 'apps',
};

function icon(name, size = 16) {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  svg.setAttribute('class', 'icon');
  svg.setAttribute('width', size);
  svg.setAttribute('height', size);
  svg.setAttribute('viewBox', '0 0 16 16');
  svg.setAttribute('fill', 'none');
  svg.setAttribute('stroke', 'currentColor');
  svg.setAttribute('stroke-width', '1.25');
  svg.setAttribute('stroke-linecap', 'round');
  svg.setAttribute('stroke-linejoin', 'round');
  svg.setAttribute('aria-hidden', 'true');
  const path = document.createElementNS('http://www.w3.org/2000/svg', 'path');
  path.setAttribute('d', PATHS[name] || '');
  svg.append(path);
  return svg;
}

const plural = (n, one, many) => (n > 1 ? many : one);
const spinner = () => h('span', { class: 'spinner', 'aria-hidden': 'true' });

function when(iso) {
  const date = new Date(iso);
  if (!iso || Number.isNaN(date.getTime())) return '';
  const midnight = (d) => new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime();
  const days = Math.round((midnight(new Date()) - midnight(date)) / 86400000);
  const time = date.toLocaleTimeString('fr-FR', { hour: '2-digit', minute: '2-digit' });
  if (days === 0) return `aujourd'hui à ${time}`;
  if (days === 1) return `hier à ${time}`;
  return `le ${date.toLocaleDateString('fr-FR', { day: 'numeric', month: 'long' })} à ${time}`;
}

const fold = (text) => text.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase();

function groupBy(items, keyOf) {
  const groups = new Map();
  for (const item of items) {
    const key = keyOf(item);
    if (!groups.has(key)) groups.set(key, []);
    groups.get(key).push(item);
  }
  return groups;
}

/* ============================================================================
   Liaison avec le moteur local
============================================================================ */

let TOKEN = new URLSearchParams(location.search).get('t') || '';
try {
  if (TOKEN) {
    sessionStorage.setItem('optiwin-token', TOKEN);
    history.replaceState(null, '', location.pathname + location.hash);
  } else {
    TOKEN = sessionStorage.getItem('optiwin-token') || '';
  }
} catch { /* stockage indisponible : le jeton reste en mémoire */ }

class ServerGone extends Error {}

async function api(path, body) {
  let response;
  try {
    response = await fetch(path, {
      method: body === undefined ? 'GET' : 'POST',
      headers: {
        'X-OptiWin-Token': TOKEN,
        ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
      },
      body: body === undefined ? undefined : JSON.stringify(body),
      cache: 'no-store',
    });
  } catch {
    throw new ServerGone();
  }
  if (response.status === 403) throw new ServerGone();
  let data = null;
  try { data = await response.json(); } catch { /* réponse vide */ }
  if (!response.ok) throw new Error((data && data.error) || `Erreur ${response.status}`);
  return data;
}

/* ============================================================================
   État
============================================================================ */

const state = {
  app: null,
  modules: [],
  order: [],
  tweaks: new Map(),
  pending: { explorer: 0, session: false, reboot: false },
  route: { page: 'accueil' },
  query: '',
  busy: new Set(),
  optimistic: new Map(),
  errors: new Map(),
  open: new Set(),
  checked: new Set(),
  stagger: new Map(),
  barDismissed: '',
};

const T = (id) => state.tweaks.get(id);
const all = () => state.order.map(T);
const moduleOf = (key) => state.modules.find((m) => m.key === key);
const inModule = (key) => all().filter((t) => t.module === key);

const isOn = (t) => t.status === 'Applique';
const isOff = (t) => t.status === 'AFaire' || t.status === 'Optionnel';
const isNA = (t) => t.status === 'NonApplicable';
const isChecking = (t) => t.status === 'Verification';
const shownOn = (t) => (state.optimistic.has(t.id) ? state.optimistic.get(t.id) : isOn(t));

const recs = (key) => inModule(key).filter((t) => t.recommended && !isNA(t));
const globalRecs = () => state.modules.filter((m) => !m.optIn).flatMap((m) => recs(m.key));

function controlType(t) {
  if (isNA(t)) return 'na';
  if (isChecking(t)) return 'checking';
  if (t.status === 'Erreur') return 'error';
  if (t.kind === 'Winget') return 'install';
  if (t.kind === 'Appx') return 'uninstall';
  if (!t.reversible) return 'fix';
  return 'switch';
}

function ingest(payload) {
  for (const t of payload.tweaks || []) state.tweaks.set(t.id, t);
  if (payload.pending) state.pending = payload.pending;
}

// Mises à jour ciblées : chaque ligne s'abonne à son réglage, chaque page à ses compteurs.
const live = new Map();
const summaries = [];

function track(id, update) {
  if (!live.has(id)) live.set(id, new Set());
  live.get(id).add(update);
}

function refresh(ids) {
  for (const id of ids) for (const update of live.get(id) || []) update();
  for (const update of summaries) update();
  updateRail();
  renderBar();
}

/* ============================================================================
   Couleur d'accent de Windows, ajustée pour rester lisible
============================================================================ */

const darkQuery = matchMedia('(prefers-color-scheme: dark)');

function luminance([r, g, b]) {
  const lin = (v) => {
    const c = v / 255;
    return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
  };
  return 0.2126 * lin(r) + 0.7152 * lin(g) + 0.0722 * lin(b);
}
const contrast = (a, b) => {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
};
const mix = (a, b, t) => a.map((v, i) => Math.round(v + (b[i] - v) * t));

function applyAccent(hex) {
  const match = /^#?([0-9a-f]{6})$/i.exec(hex || '');
  if (!match) return;
  const value = parseInt(match[1], 16);
  let fill = [(value >> 16) & 255, (value >> 8) & 255, value & 255];
  const dark = darkQuery.matches;
  const against = dark ? [43, 43, 43] : [255, 255, 255];
  const toward = dark ? [255, 255, 255] : [0, 0, 0];
  const wanted = dark ? 6 : 5;
  for (let i = 0; i < 24 && contrast(fill, against) < wanted; i++) fill = mix(fill, toward, 0.1);
  const root = document.documentElement.style;
  root.setProperty('--accent', `rgb(${fill.join(' ')})`);
  root.setProperty('--on-accent', dark ? '#000000' : '#ffffff');
  root.setProperty('--accent-soft', `rgb(${fill.join(' ')} / ${dark ? 0.18 : 0.1})`);
}

darkQuery.addEventListener('change', () => state.app && applyAccent(state.app.accent));

/* ============================================================================
   Actions
============================================================================ */

async function setTweaks(ids, on) {
  ids = ids.filter((id) => !state.busy.has(id));
  if (!ids.length) return null;
  for (const id of ids) {
    state.busy.add(id);
    state.optimistic.set(id, on);
    state.errors.delete(id);
  }
  refresh(ids);

  let result = null;
  let failure = null;
  try {
    result = await api(on ? '/api/apply' : '/api/undo', { ids });
  } catch (error) {
    failure = error;
  }
  for (const id of ids) {
    state.busy.delete(id);
    state.optimistic.delete(id);
  }
  if (failure) {
    refresh(ids);
    if (failure instanceof ServerGone) showGone();
    else toast(failure.message, { bad: true });
    return null;
  }
  ingest(result);
  for (const r of result.results) {
    if (!r.ok) state.errors.set(r.id, r.error || "Ce réglage n'a pas pu être modifié.");
  }
  refresh(ids);
  return result;
}

async function toggleOne(id, on) {
  const result = await setTweaks([id], on);
  if (!result) return;
  // En cas d'échec, l'explication s'affiche sur la ligne elle-même (voir createRow).
  return result.results.every((r) => r.ok);
}

async function activateMany(ids) {
  ids.forEach((id, index) => state.stagger.set(id, index * 45));
  const result = await setTweaks(ids, true);
  setTimeout(() => { state.stagger.clear(); refresh([]); }, 1500);
  if (!result) return;
  const done = result.results.filter((r) => r.ok).map((r) => r.id);
  const failed = result.results.length - done.length;
  if (!done.length) {
    toast("Aucun réglage n'a pu être activé.", { bad: true });
    return;
  }
  const message = `${done.length} ${plural(done.length, 'réglage activé', 'réglages activés')}`
    + (failed ? `, ${failed} en échec` : '');
  toast(message, { action: 'Annuler', onAction: () => undoMany(done) });
}

async function undoMany(ids) {
  const result = await setTweaks(ids, false);
  if (!result) return;
  const done = result.results.filter((r) => r.ok).length;
  if (done) toast(`${done} ${plural(done, 'modification annulée', 'modifications annulées')}`);
  else toast("L'annulation a échoué.", { bad: true });
}

async function installOne(t) {
  const ok = await toggleOne(t.id, true);
  if (ok) toast('Installation terminée.');
}

function uninstallApp(t) {
  dialog({
    title: `Désinstaller ${t.title} ?`,
    text: "L'application est retirée de votre compte. Vous pourrez la réinstaller depuis le Microsoft Store.",
    confirm: 'Désinstaller',
    danger: true,
    onConfirm: async () => {
      const ok = await toggleOne(t.id, true);
      if (ok) toast(`${t.title} est désinstallée.`);
    },
  });
}

// Vérifications lentes (winget, applis du Store) : faites une par une, quand la page en a besoin.
const checkQueue = [];
let checking = false;

function queueChecks(tweaks) {
  for (const t of tweaks) {
    if (!isChecking(t) || state.checked.has(t.id)) continue;
    state.checked.add(t.id);
    checkQueue.push(t.id);
  }
  pumpChecks();
}

async function pumpChecks() {
  if (checking) return;
  checking = true;
  while (checkQueue.length) {
    const id = checkQueue.shift();
    try {
      ingest(await api(`/api/check?id=${encodeURIComponent(id)}`));
    } catch (error) {
      if (error instanceof ServerGone) { showGone(); break; }
      state.tweaks.set(id, { ...T(id), status: 'Erreur', reason: error.message });
    }
    refresh([id]);
  }
  checking = false;
}

/* ============================================================================
   Ligne de réglage
============================================================================ */

function shieldFor(t) {
  if (!t.admin || state.app.isAdmin) return [];
  const mark = h('span', { class: 'shield', title: 'Windows vous demandera une autorisation administrateur' }, icon('shield'));
  return [mark];
}

const okState = (label) => h('span', { class: 'state-ok' }, icon('check'), label);

function buildControl(t, type, busy) {
  const action = (label, onclick, extraClass = '') =>
    h('button', { class: `btn ${extraClass}`.trim(), type: 'button', 'aria-label': `${label} : ${t.title}`, onclick }, label);

  switch (type) {
    case 'checking':
      return [spinner(), h('span', { text: 'Vérification…' })];
    case 'error':
      return [h('span', { text: 'Vérification impossible' })];
    case 'install':
      if (busy) return [spinner(), h('span', { text: 'Installation…' })];
      if (isOn(t)) return [okState(t.byOptiWin ? 'Installé' : 'Déjà installé')];
      return [...shieldFor(t), action('Installer', () => installOne(t))];
    case 'uninstall':
      if (busy) return [spinner(), h('span', { text: 'Désinstallation…' })];
      if (isOn(t)) return [h('span', { text: t.byOptiWin ? 'Désinstallée' : 'Absente de ce PC' })];
      return [action('Désinstaller', () => uninstallApp(t))];
    case 'fix':
      if (busy) return [spinner(), h('span', { text: 'Correction…' })];
      if (isOn(t)) return [okState(t.byOptiWin ? 'Corrigé' : 'Déjà en place')];
      return [...shieldFor(t), action('Corriger', () => toggleOne(t.id, true))];
    default:
      return [];
  }
}

function buildDetail(t) {
  const facts = h('div', { class: 'facts' });
  if (t.warning) facts.append(h('p', { class: 'caution' }, icon('warning'), h('span', { text: t.warning })));
  if (t.status === 'Erreur' && t.reason) facts.append(h('p', { text: t.reason }));

  facts.append(h('h3', { text: t.kind === 'Registry' ? 'Dans le registre de Windows' : 'Ce que fait OptiWin' }));
  facts.append(h('ul', { class: 'tech' },
    (t.tech || []).map((line) => h('li', { class: t.kind === 'Registry' ? '' : 'plain', text: line }))));

  const notes = [];
  if (t.admin && !state.app.isAdmin) notes.push('Windows vous demandera une autorisation administrateur.');
  if (t.restart === 'Explorer') notes.push("Visible après un redémarrage de l'Explorateur, proposé en bas de la fenêtre.");
  if (t.restart === 'Session') notes.push('Visible à la prochaine ouverture de session.');
  if (t.restart === 'Redemarrage') notes.push('Visible après un redémarrage du PC.');
  if (t.kind === 'Appx') notes.push('Réinstallable à tout moment depuis le Microsoft Store.');
  else if (!t.reversible) notes.push("Ne s'annule pas automatiquement.");
  if (t.byOptiWin && t.appliedAt) notes.push(`Modifié par OptiWin ${when(t.appliedAt)}.`);
  if (notes.length) facts.append(h('p', { text: notes.join(' ') }));

  return h('div', { class: 'detail' }, t.preview ? renderPreview(t.preview) : null, facts);
}

function createRow(id) {
  const first = T(id);
  const detailId = `d-${id.replace(/[^a-z0-9]+/gi, '-')}`;

  const main = h('button', { class: 'row-main', type: 'button', 'aria-expanded': 'false', 'aria-controls': detailId },
    h('span', { class: 'row-title' }, first.title, first.recommended ? h('span', { class: 'badge', text: 'Recommandé' }) : null),
    h('span', { class: 'row-why', text: first.why }));
  const control = h('div', { class: 'row-control' });
  const chevron = h('button', { class: 'row-chevron', type: 'button', tabindex: '-1', 'aria-hidden': 'true' }, icon('chevronDown'));
  const error = h('p', { class: 'row-error', role: 'alert', hidden: true });
  const inner = h('div', { class: 'row-detail-inner' });
  const detail = h('div', { class: 'row-detail', id: detailId }, inner);
  detail.inert = true;
  const row = h('div', { class: 'row', 'data-id': id },
    h('div', { class: 'row-line' }, main, control, chevron), error, detail);

  const needsAdmin = first.admin && !state.app.isAdmin;
  const toggleSwitch = h('button', {
    class: 'switch',
    type: 'button',
    role: 'switch',
    'aria-label': needsAdmin ? `${first.title} (autorisation administrateur demandée)` : first.title,
  });
  const switchLabel = h('span', { class: 'switch-label', 'aria-hidden': 'true' });
  toggleSwitch.addEventListener('click', () => {
    if (toggleSwitch.getAttribute('aria-disabled') === 'true') return;
    toggleOne(id, !shownOn(T(id)));
  });

  let lastType = null;

  function setOpen(open) {
    if (open) inner.replaceChildren(buildDetail(T(id)));
    row.classList.toggle('open', open);
    detail.inert = !open;
    main.setAttribute('aria-expanded', String(open));
    if (open) state.open.add(id); else state.open.delete(id);
  }
  const flip = () => setOpen(!row.classList.contains('open'));
  main.addEventListener('click', flip);
  chevron.addEventListener('click', flip);

  function update() {
    const t = T(id);
    const type = controlType(t);
    const busy = state.busy.has(id);
    const hadFocus = control.contains(document.activeElement);

    if (type === 'switch') {
      if (lastType !== 'switch') control.replaceChildren(switchLabel, ...shieldFor(t), toggleSwitch);
      const on = shownOn(t);
      const locked = !busy && isOn(t) && !t.byOptiWin;
      toggleSwitch.setAttribute('aria-checked', String(on));
      toggleSwitch.setAttribute('aria-disabled', String(busy || locked));
      toggleSwitch.classList.toggle('busy', busy);
      toggleSwitch.title = locked
        ? "Déjà actif avant OptiWin. Pour le changer, passez par les Paramètres de Windows."
        : '';
      switchLabel.textContent = locked ? 'Déjà en place' : on ? 'Activé' : 'Désactivé';
    } else {
      control.replaceChildren(...buildControl(t, type, busy));
      if (hadFocus) (control.querySelector('button') || main).focus();
    }
    lastType = type;

    const message = state.errors.get(id);
    error.hidden = !message;
    error.textContent = message || '';
    if (row.classList.contains('open')) inner.replaceChildren(buildDetail(t));
  }

  track(id, update);
  update();
  if (state.open.has(id)) setOpen(true);
  return row;
}

const listOf = (tweaks) => h('div', { class: 'list' }, tweaks.map((t) => createRow(t.id)));

function group(title, tweaks) {
  return h('section', { class: 'group' }, title ? h('h2', { class: 'group-title', text: title }) : null, listOf(tweaks));
}

function folded(title, note, content) {
  return h('details', { class: 'fold' },
    h('summary', null, icon('chevronRight'), h('span', { text: title }), h('small', { text: note })),
    content);
}

/* ============================================================================
   Pages
============================================================================ */

function renderSkeleton() {
  const lines = Array.from({ length: 5 }, () => h('div', { class: 'sk-line' }, h('i'), h('i')));
  return h('div', { class: 'page skeleton', 'aria-busy': 'true' },
    h('header', { class: 'hero' },
      h('h1', { text: 'Analyse de votre Windows…' }),
      h('p', { class: 'lede', text: 'OptiWin lit vos réglages. Rien n’est modifié.' })),
    h('div', { class: 'list' }, lines));
}

function renderAccueil() {
  const title = h('h1', { tabindex: '-1' });
  const lede = h('p', { class: 'lede' });
  const actions = h('div', { class: 'hero-actions' });
  const noticeSlot = h('div');
  const board = h('div', { class: 'board' });
  const minis = new Map();
  const counters = [];

  for (const m of state.modules) {
    const rec = recs(m.key);
    const link = h('a', { class: 'board-link', href: `#/m/${m.key}` }, icon(MODULE_ICON[m.key] || 'folder'), h('span', { text: m.label }));
    let middle;
    if (rec.length) {
      middle = h('div', { class: m.optIn ? 'minis quiet' : 'minis' });
      for (const t of rec) {
        const mini = h('button', { class: 'mini', type: 'button' }, h('i'));
        mini.addEventListener('click', () => { location.hash = `#/m/${t.module}?focus=${encodeURIComponent(t.id)}`; });
        tipFor(mini, () => `${T(t.id).title} : ${shownOn(T(t.id)) ? 'activé' : 'à activer'}`);
        minis.set(t.id, mini);
        middle.append(mini);
      }
    } else {
      const count = inModule(m.key).filter((t) => !isNA(t)).length;
      const apps = inModule(m.key).every((t) => t.kind === 'Appx');
      middle = h('span', { class: 'board-note', text: apps
        ? `${count} ${plural(count, 'appli préinstallée', 'applis préinstallées')}`
        : `${count} ${plural(count, 'réglage', 'réglages')}` });
    }
    const counter = h('span', { class: 'board-count' });
    counters.push([m, counter]);
    board.append(h('div', { class: 'board-row' }, link, middle, counter, icon('chevronRight')));
  }

  let lastKey = '';
  function update() {
    for (const [id, mini] of minis) {
      const t = T(id);
      const on = shownOn(t);
      mini.classList.toggle('on', on);
      mini.classList.toggle('wait', isChecking(t));
      mini.setAttribute('aria-label', `${t.title} : ${on ? 'activé' : 'à activer'}. Ouvrir ce réglage.`);
      mini.style.setProperty('--delay', `${state.stagger.get(id) || 0}ms`);
    }
    for (const [m, counter] of counters) {
      const rec = recs(m.key);
      const on = rec.filter(shownOn).length;
      counter.textContent = m.optIn || !rec.length ? 'Au choix' : `${on} sur ${rec.length}`;
    }

    const wanted = globalRecs();
    const todo = wanted.filter((t) => !shownOn(t));
    const resets = all().filter((t) => t.byOptiWin && isOff(t) && controlType(t) === 'switch' && !state.busy.has(t.id));
    const key = `${todo.length}/${wanted.length}/${resets.map((t) => t.id).join()}`;
    if (key === lastKey) return;
    lastKey = key;

    if (todo.length) {
      title.textContent = `${todo.length} ${plural(todo.length, 'réglage', 'réglages')} à améliorer`;
      lede.textContent = 'Chaque interrupteur ci-dessous est un réglage recommandé pour ce PC. Activez‑les tous en une fois, ou un par un.';
      actions.replaceChildren(
        h('button', { class: 'btn primary big', type: 'button', onclick: () => openReview(globalRecs().filter((t) => !shownOn(t)).map((t) => t.id)) }, 'Passer en revue et activer'),
        h('p', { class: 'hint', text: "Rien ne change sans votre accord. Tout s'annule depuis l'Historique." }));
    } else {
      title.textContent = 'Tout est en ordre';
      lede.textContent = `Les ${wanted.length} réglages recommandés sont actifs. Le reste est affaire de goût : parcourez les rubriques pour choisir.`;
      actions.replaceChildren();
    }

    noticeSlot.replaceChildren();
    if (resets.length) {
      noticeSlot.append(h('div', { class: 'notice' },
        icon('info'),
        h('p', { text: `Windows a remis ${resets.length} ${plural(resets.length, 'réglage', 'réglages')} à ${plural(resets.length, 'sa valeur', 'leur valeur')} d'origine, sans doute après une mise à jour.` }),
        h('button', { class: 'btn', type: 'button', onclick: () => activateMany(resets.map((t) => t.id)) }, plural(resets.length, 'Le réactiver', 'Les réactiver'))));
    }
  }

  summaries.push(update);
  update();
  return h('div', { class: 'page' },
    h('header', { class: 'hero' }, title, lede, actions),
    noticeSlot,
    board);
}

function renderModule(key) {
  const m = moduleOf(key);
  const list = inModule(key);
  const usable = list.filter((t) => !isNA(t));
  const unavailable = list.filter(isNA);
  const regular = usable.filter((t) => !t.advanced);
  const advanced = usable.filter((t) => t.advanced);

  const action = h('div', { class: 'head-action' });
  const page = h('div', { class: 'page' },
    h('header', { class: 'page-head' },
      h('div', null, h('h1', { tabindex: '-1', text: m.label }), h('p', { class: 'lede', text: m.description })),
      action));

  for (const [section, tweaks] of groupBy(regular, (t) => t.section || '')) page.append(group(section, tweaks));

  if (advanced.length) {
    page.append(folded('Avancé', `${advanced.length} ${plural(advanced.length, 'réglage', 'réglages')}, à activer en connaissance de cause`, listOf(advanced)));
  }
  if (unavailable.length) {
    page.append(folded('Ne concerne pas ce PC', `${unavailable.length} ${plural(unavailable.length, 'réglage', 'réglages')}`,
      h('div', { class: 'list' }, unavailable.map((t) =>
        h('div', { class: 'na-item' }, h('strong', { text: t.title }), h('span', { text: sentence(t.reason) }))))));
  }

  let lastKey = '';
  function update() {
    const rec = recs(key);
    const todo = rec.filter((t) => !shownOn(t));
    const stamp = `${todo.length}/${rec.length}`;
    if (stamp === lastKey) return;
    lastKey = stamp;
    const hadFocus = action.contains(document.activeElement);
    if (!rec.length) action.replaceChildren();
    else if (todo.length) {
      const label = todo.length === 1 ? 'Activer le réglage recommandé' : `Activer les ${todo.length} recommandés`;
      action.replaceChildren(h('button', { class: 'btn primary', type: 'button', onclick: () => openReview(recs(key).filter((t) => !shownOn(t)).map((t) => t.id)) }, label));
    } else {
      action.replaceChildren(icon('check'), h('span', { text: 'Les réglages recommandés sont actifs' }));
    }
    if (hadFocus) (action.querySelector('button') || page.querySelector('h1')).focus();
  }
  summaries.push(update);
  update();
  queueChecks(usable);
  return page;
}

const sentence = (text) => {
  const s = String(text || '').trim();
  if (!s) return '';
  return s[0].toUpperCase() + s.slice(1) + (/[.!?…]$/.test(s) ? '' : '.');
};

function historyLabel(t) {
  if (t.kind === 'Appx') return `${t.title} (désinstallée)`;
  if (t.kind === 'Winget') return `${t.title} (installé)`;
  return t.title;
}

function renderHistorique() {
  const action = h('div', { class: 'head-action' });
  const body = h('div');
  const page = h('div', { class: 'page' },
    h('header', { class: 'page-head' },
      h('div', null,
        h('h1', { tabindex: '-1', text: 'Historique' }),
        h('p', { class: 'lede', text: "Tout ce qu'OptiWin a modifié sur ce PC. Annuler une ligne rend à Windows le réglage qu'il avait avant." })),
      action));
  page.append(body);

  let lastKey = null;
  function update() {
    const items = all().filter((t) => t.byOptiWin)
      .sort((a, b) => String(b.appliedAt || '').localeCompare(String(a.appliedAt || '')));
    const key = items.map((t) => `${t.id}:${t.status}:${state.busy.has(t.id)}`).join('|');
    if (key === lastKey) return;
    lastKey = key;
    const hadFocus = page.contains(document.activeElement) && document.activeElement !== page.querySelector('h1');

    if (!items.length) {
      action.replaceChildren();
      body.replaceChildren(h('div', { class: 'empty' },
        h('strong', { text: "OptiWin n'a encore rien modifié" }),
        'Les réglages que vous activerez apparaîtront ici, avec un bouton pour les annuler.'));
    } else {
      const undoable = items.filter((t) => t.reversible);
      action.replaceChildren(...(undoable.length > 1
        ? [h('button', { class: 'btn', type: 'button', onclick: () => confirmUndoAll(undoable.map((t) => t.id)) }, 'Tout annuler')]
        : []));
      body.replaceChildren(h('div', { class: 'list' }, items.map((t) => {
        const where = [moduleOf(t.module).label, when(t.appliedAt)].filter(Boolean).join(', ');
        const extra = !t.reversible
          ? (t.kind === 'Appx' ? ' Réinstallable depuis le Microsoft Store.' : " Ne s'annule pas automatiquement.")
          : (isOff(t) ? ' Remis à sa valeur d’origine par Windows depuis.' : '');
        const busy = state.busy.has(t.id);
        const button = busy
          ? h('span', { class: 'row-control' }, spinner())
          : h('button', { class: 'btn', type: 'button', 'aria-label': `${t.reversible ? 'Annuler' : 'Retirer de la liste'} : ${t.title}`, onclick: () => undoMany([t.id]) },
            t.reversible ? 'Annuler' : 'Retirer de la liste');
        return h('div', { class: 'h-row' },
          h('div', null, h('strong', { text: historyLabel(t) }), h('span', { text: sentence(where) + extra })),
          button);
      })));
    }
    if (hadFocus && !page.contains(document.activeElement)) page.querySelector('h1').focus();
  }
  summaries.push(update);
  update();
  return page;
}

function confirmUndoAll(ids) {
  dialog({
    title: `Annuler ${ids.length} modifications ?`,
    text: "Windows retrouve les réglages qu'il avait avant OptiWin. Vous pourrez les réactiver ensuite.",
    confirm: 'Tout annuler',
    cancel: 'Garder mes réglages',
    danger: true,
    onConfirm: () => undoMany(ids),
  });
}

function renderRecherche(query) {
  const words = fold(query).split(/\s+/).filter(Boolean);
  const found = all().filter((t) => {
    if (isNA(t)) return false;
    const hay = fold([t.title, t.why, t.section || '', moduleOf(t.module).label].join(' '));
    return words.every((w) => hay.includes(w));
  });

  const page = h('div', { class: 'page' },
    h('header', { class: 'page-head' },
      h('div', null,
        h('h1', { tabindex: '-1', text: found.length ? `${found.length} ${plural(found.length, 'réglage trouvé', 'réglages trouvés')}` : 'Aucun réglage trouvé' }),
        h('p', { class: 'lede', text: `Recherche : « ${query.trim()} »` }))));

  if (!found.length) {
    page.append(h('div', { class: 'empty' },
      h('strong', { text: 'Essayez un autre mot' }),
      'Par exemple « pub », « clic droit », « clavier » ou « démarrer ».'));
    return page;
  }
  for (const [key, tweaks] of groupBy(found, (t) => t.module)) page.append(group(moduleOf(key).label, tweaks));
  queueChecks(found);
  return page;
}

/* ============================================================================
   Boîtes de dialogue, notifications, barre, info-bulle
============================================================================ */

function dialog({ title, text, body, confirm, cancel = 'Annuler', danger = false, onConfirm }) {
  const opener = document.activeElement;
  const ok = h('button', { class: 'btn primary', type: 'button' }, confirm);
  const no = h('button', { class: 'btn', type: 'button', autofocus: danger }, cancel);
  const dlg = h('dialog', { 'aria-labelledby': 'dlg-title' },
    h('div', { class: 'dlg-head' }, h('h2', { id: 'dlg-title', text: title }), text ? h('p', { text }) : null),
    body ? h('div', { class: 'dlg-body' }, body) : null,
    h('div', { class: 'dlg-foot' }, ok, no));
  document.body.append(dlg);

  no.addEventListener('click', () => dlg.close());
  ok.addEventListener('click', () => { dlg.close(); onConfirm(); });
  dlg.addEventListener('click', (event) => { if (event.target === dlg) dlg.close(); });
  dlg.addEventListener('close', () => {
    dlg.remove();
    if (opener && document.contains(opener)) opener.focus();
    else $('#main h1')?.focus();
  });
  dlg.showModal();
  return { dlg, ok };
}

function openReview(ids) {
  if (!ids.length) return;
  const boxes = new Map();
  const body = h('div');
  for (const [key, tweaks] of groupBy(ids.map(T), (t) => t.module)) {
    body.append(h('h3', { text: moduleOf(key).label }));
    for (const t of tweaks) {
      const box = h('input', { type: 'checkbox', checked: true });
      boxes.set(t.id, box);
      body.append(h('label', { class: 'check' }, box, h('span', { text: t.title }),
        t.admin && !state.app.isAdmin ? icon('shield') : null));
    }
  }
  const chosen = () => [...boxes].filter(([, box]) => box.checked).map(([id]) => id);
  const needAdmin = ids.map(T).filter((t) => t.admin && !state.app.isAdmin).length;

  const { ok } = dialog({
    title: `Activer ${ids.length} ${plural(ids.length, 'réglage', 'réglages')}`,
    text: 'Décochez ce que vous préférez garder tel quel.'
      + (needAdmin ? ` Windows demandera une autorisation administrateur pour ${needAdmin} ${plural(needAdmin, "réglage, marqué d'un bouclier", "réglages, marqués d'un bouclier")}.` : ''),
    body,
    confirm: `Activer (${ids.length})`,
    onConfirm: () => activateMany(chosen()),
  });
  body.addEventListener('change', () => {
    const count = chosen().length;
    ok.textContent = `Activer (${count})`;
    ok.disabled = count === 0;
  });
}

let toastTimer = 0;

function toast(message, { action, onAction, bad = false } = {}) {
  const host = $('#toasts');
  const dismiss = () => { clearTimeout(toastTimer); host.replaceChildren(); };
  const arm = () => { clearTimeout(toastTimer); toastTimer = setTimeout(dismiss, action ? 9000 : 5000); };
  const box = h('div', { class: bad ? 'toast bad' : 'toast', role: bad ? 'alert' : null },
    h('p', { text: message }),
    action ? h('button', { class: 'link', type: 'button', onclick: () => { dismiss(); onAction(); } }, action) : null,
    h('button', { class: 'close', type: 'button', 'aria-label': 'Fermer', onclick: dismiss }, icon('close')));
  box.addEventListener('mouseenter', () => clearTimeout(toastTimer));
  box.addEventListener('mouseleave', arm);
  box.addEventListener('focusin', () => clearTimeout(toastTimer));
  box.addEventListener('focusout', arm);
  host.replaceChildren(box);
  arm();
}

function renderBar() {
  const bar = $('#bar');
  const p = state.pending;
  const key = `${p.explorer}|${p.session}|${p.reboot}`;
  if (bar.dataset.key === key) return;
  bar.dataset.key = key;
  bar.replaceChildren();

  if (p.explorer > 0) {
    const button = h('button', { class: 'btn', type: 'button' }, "Redémarrer l'Explorateur");
    button.addEventListener('click', async () => {
      button.disabled = true;
      try {
        ingest(await api('/api/restart-explorer', {}));
        renderBar();
      } catch (error) {
        if (error instanceof ServerGone) showGone();
        else { button.disabled = false; toast(error.message, { bad: true }); }
      }
    });
    bar.append(
      h('p', { text: `Redémarrez l'Explorateur pour voir ${p.explorer} ${plural(p.explorer, 'changement', 'changements')}. La barre des tâches disparaît une seconde, vos fenêtres restent ouvertes.` }),
      button);
  } else if ((p.reboot || p.session) && state.barDismissed !== key) {
    bar.append(
      h('p', { text: p.reboot
        ? 'Certains changements apparaîtront au prochain redémarrage du PC.'
        : 'Certains changements apparaîtront à la prochaine ouverture de session.' }),
      h('button', { class: 'btn', type: 'button', onclick: () => { state.barDismissed = key; bar.dataset.key = ''; renderBar(); } }, 'Compris'));
  }
  bar.hidden = !bar.childNodes.length;
  document.body.classList.toggle('has-bar', !bar.hidden);
}

function tipFor(target, text) {
  const tip = $('#tip');
  const show = () => {
    tip.textContent = text();
    tip.hidden = false;
    const box = target.getBoundingClientRect();
    const left = Math.min(Math.max(8, box.left + box.width / 2 - tip.offsetWidth / 2), innerWidth - tip.offsetWidth - 8);
    const above = box.top - tip.offsetHeight - 6;
    tip.style.left = `${left}px`;
    tip.style.top = `${above < 8 ? box.bottom + 6 : above}px`;
  };
  const hide = () => { tip.hidden = true; };
  target.addEventListener('mouseenter', show);
  target.addEventListener('focus', show);
  target.addEventListener('mouseleave', hide);
  target.addEventListener('blur', hide);
  target.addEventListener('click', hide);
}

function showGone() {
  if (document.body.dataset.gone) return;
  document.body.dataset.gone = '1';
  clearInterval(heartbeat);
  document.body.replaceChildren(h('div', { class: 'gone', role: 'alert' },
    h('h1', { text: "OptiWin s'est arrêté" }),
    h('p', { text: 'Fermez cette fenêtre, puis relancez OptiWin.cmd. Les réglages déjà activés et leur historique sont conservés.' })));
}

/* ============================================================================
   Navigation
============================================================================ */

function parseHash() {
  const [path, query] = location.hash.replace(/^#\/?/, '').split('?');
  const parts = path.split('/').filter(Boolean);
  if (parts[0] === 'm' && moduleOf(parts[1])) {
    return { page: 'module', key: parts[1], focus: new URLSearchParams(query || '').get('focus') };
  }
  if (parts[0] === 'historique') return { page: 'historique' };
  return { page: 'accueil' };
}

const navLinks = [];

function buildRail() {
  $('#search-icon').replaceChildren(icon('search'));
  const item = (href, iconName, label, route) => {
    const count = h('span', { class: 'nav-count', hidden: true });
    const link = h('a', { class: 'nav-item', href }, icon(iconName), h('span', { class: 'nav-label', text: label }), count);
    link.addEventListener('click', () => {
      if (!state.query) return;
      clearSearch();
      if (location.hash === href) render({ focus: true });
    });
    navLinks.push({ link, count, route });
    return link;
  };
  $('#nav').replaceChildren(
    item('#/', 'home', 'Accueil', { page: 'accueil' }),
    ...state.modules.map((m) => item(`#/m/${m.key}`, MODULE_ICON[m.key] || 'folder', m.label, { page: 'module', key: m.key })));
  $('#nav-foot').replaceChildren(item('#/historique', 'history', 'Historique', { page: 'historique' }));
  $('#system').textContent = `${state.app.windows}, build ${state.app.build}`;
}

function updateRail() {
  if (!state.app) return;
  for (const { link, count, route } of navLinks) {
    const current = !state.query.trim() && route.page === state.route.page && route.key === state.route.key;
    if (current) link.setAttribute('aria-current', 'page'); else link.removeAttribute('aria-current');
    let n = 0;
    if (route.page === 'module' && !moduleOf(route.key).optIn) n = recs(route.key).filter((t) => !shownOn(t)).length;
    if (route.page === 'historique') n = 0;
    count.hidden = n === 0;
    count.textContent = n;
    if (n) count.setAttribute('aria-label', `${n} ${plural(n, 'réglage recommandé à activer', 'réglages recommandés à activer')}`);
  }
}

function focusRow(id) {
  const row = document.querySelector(`.row[data-id="${CSS.escape(id)}"]`);
  if (!row) return;
  const holder = row.closest('details');
  if (holder) holder.open = true;
  row.scrollIntoView({ block: 'center' });
  row.classList.add('flash');
  row.querySelector('.row-main').focus({ preventScroll: true });
}

function render({ focus = false } = {}) {
  live.clear();
  summaries.length = 0;
  $('#tip').hidden = true;
  const main = $('#main');
  state.route = state.app ? parseHash() : { page: 'accueil' };

  let page;
  if (!state.app) page = renderSkeleton();
  else if (state.query.trim()) page = renderRecherche(state.query);
  else if (state.route.page === 'module') page = renderModule(state.route.key);
  else if (state.route.page === 'historique') page = renderHistorique();
  else page = renderAccueil();

  main.replaceChildren(page);
  main.scrollTop = 0;
  updateRail();
  if (state.app && !state.query.trim() && state.route.focus) focusRow(state.route.focus);
  else if (focus) page.querySelector('h1')?.focus({ preventScroll: true });
}

const searchInput = $('#search');

function clearSearch() {
  searchInput.value = '';
  state.query = '';
}

searchInput.addEventListener('input', () => {
  state.query = searchInput.value;
  render();
});
searchInput.addEventListener('keydown', (event) => {
  if (event.key === 'Escape' && searchInput.value) {
    event.preventDefault();
    clearSearch();
    render();
  }
});

document.addEventListener('keydown', (event) => {
  const typing = /^(input|textarea|select)$/i.test(event.target.tagName);
  const shortcut = (event.ctrlKey && event.key.toLowerCase() === 'k') || (event.key === '/' && !typing);
  if (!shortcut || document.querySelector('dialog[open]')) return;
  event.preventDefault();
  searchInput.focus();
  searchInput.select();
});

window.addEventListener('hashchange', () => {
  clearSearch();
  render({ focus: true });
});

/* ============================================================================
   Démarrage
============================================================================ */

let heartbeat = 0;
let pinging = false;

async function boot() {
  render();
  try {
    const first = await api('/api/state');
    state.app = first.app;
    state.modules = first.modules;
    state.order = first.tweaks.map((t) => t.id);
    ingest(first);
  } catch {
    showGone();
    return;
  }
  applyAccent(state.app.accent);
  buildRail();
  render();
  renderBar();

  // Le moteur s'arrête seul quand la fenêtre est fermée : on lui signale qu'elle est toujours là.
  heartbeat = setInterval(async () => {
    if (pinging) return;
    pinging = true;
    try { await api('/api/ping', {}); } catch (error) { if (error instanceof ServerGone) showGone(); }
    pinging = false;
  }, 20000);
  window.addEventListener('pagehide', () => {
    navigator.sendBeacon(`/api/bye?t=${encodeURIComponent(TOKEN)}`);
  });
}

boot();
