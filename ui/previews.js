// Aperçus « avant / après » : de petits schémas dessinés en HTML, pas des captures d'écran.
// Chaque scène renvoie deux cadres ; les styles sont dans app.css (classes pv-*).

function el(tag, cls, ...kids) {
  const node = document.createElement(tag);
  if (cls) node.className = cls;
  for (const kid of kids.flat()) {
    if (kid == null) continue;
    node.append(kid.nodeType ? kid : document.createTextNode(kid));
  }
  return node;
}

const bars = (n) => Array.from({ length: n }, () => el('i'));

function file(name, danger) {
  return el('div', 'pv-file', el('span', '', name, danger ? el('b', '', danger) : null));
}

function taskbar(center, items) {
  return el('div', center ? 'pv-taskbar center' : 'pv-taskbar', items);
}

function result(web) {
  return el('div', 'pv-result', el('i'), web ? el('em', '', 'Web') : null);
}

const SCENES = {
  extensions: () => [
    el('div', 'pv-files', file('facture.pdf'), file('vacances')),
    el('div', 'pv-files', file('facture.pdf', '.exe'), file('vacances.jpg')),
  ],
  menu: () => [
    el('div', 'pv-menu', bars(3), el('i', 'more', "Afficher plus d'options")),
    el('div', 'pv-menu', bars(8)),
  ],
  compact: () => [
    el('div', 'pv-rows loose', bars(5)),
    el('div', 'pv-rows tight', bars(8)),
  ],
  barre: () => {
    const icons = () => [el('i', 'win'), ...bars(4)];
    return [taskbar(true, icons()), taskbar(false, icons())];
  },
  combiner: () => [
    taskbar(false, [el('i', 'win'), ...bars(3)]),
    taskbar(false, [el('i', 'win'), el('span', '', 'Budget'), el('span', '', 'Photos')]),
  ],
  defilement: () => [
    el('div', 'pv-pane', el('div', 'pv-rows', bars(5)), el('i', 'pv-scroll thin')),
    el('div', 'pv-pane', el('div', 'pv-rows', bars(5)), el('i', 'pv-scroll thick')),
  ],
  recherche: () => [
    el('div', 'pv-search', el('div', 'box'), result(false), result(true), result(true), result(false)),
    el('div', 'pv-search', el('div', 'box'), result(false), result(false)),
  ],
};

export function hasPreview(name) {
  return Object.prototype.hasOwnProperty.call(SCENES, name);
}

export function renderPreview(name) {
  if (!hasPreview(name)) return null;
  const [before, after] = SCENES[name]();
  const frame = (content, caption) =>
    el('figure', 'pv', el('div', 'pv-frame', content), el('figcaption', '', caption));
  const wrap = el('div', 'preview', frame(before, 'Avant'), frame(after, 'Après'));
  wrap.setAttribute('role', 'img');
  wrap.setAttribute('aria-label', 'Schéma avant et après');
  return wrap;
}
