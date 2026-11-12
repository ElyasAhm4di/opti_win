// Tests de parcours de l'interface, dans un vrai navigateur, contre le faux moteur (tests/mock-server.mjs).
// Nécessite Playwright :  node tests/ui.test.cjs      (SHOTS=<dossier> enregistre aussi des captures)

const assert = require('node:assert/strict');
const { chromium } = require('playwright');

const shots = process.env.SHOTS;
let passed = 0;

async function withApp(options, run) {
  const { startMock } = await import('./mock-server.mjs');
  const mock = await startMock({ port: 0, ...options });
  const browser = await chromium.launch();
  const context = await browser.newContext({
    viewport: options.viewport || { width: 1120, height: 780 },
    colorScheme: options.colorScheme || 'light',
    reducedMotion: 'reduce',
  });
  const page = await context.newPage();
  const problems = [];
  page.on('console', (m) => { if (m.type() === 'error') problems.push(m.text()); });
  page.on('pageerror', (e) => problems.push(`Erreur de script : ${e.message}`));
  try {
    await page.goto(mock.url);
    await page.waitForSelector('.board');
    await run(page, mock);
    assert.deepEqual(problems, [], 'aucune erreur dans la console');
    const stray = await page.evaluate(() => (document.body.innerText.match(/\b(null|undefined|NaN|\[object Object\])/g) || []).join(', '));
    assert.equal(stray, '', 'aucune valeur brute affichée à l’écran');
  } finally {
    await browser.close();
    await mock.close();
  }
}

async function test(name, options, run) {
  try {
    await withApp(options, run);
    passed += 1;
    console.log(`ok   ${name}`);
  } catch (error) {
    console.log(`ÉCHEC ${name}\n     ${String(error.message).split('\n').join('\n     ')}`);
    process.exitCode = 1;
  }
}

const shot = async (page, name) => { if (shots) await page.screenshot({ path: `${shots}/${name}.png` }); };
const title = (page) => page.locator('#main h1').innerText();
const sw = (page, id) => page.locator(`.row[data-id="${id}"] .switch`);

(async () => {
  await test("l'accueil compte les réglages recommandés et les montre un par un", {}, async (page) => {
    assert.equal(await title(page), '13 réglages à améliorer');
    assert.equal(await page.locator('.board-row').count(), 6);
    // 18 recommandés hors rubriques « au choix », plus 5 pour Développeur (Git absent sur ce PC simulé).
    assert.equal(await page.locator('.minis:not(.quiet) .mini').count(), 18);
    assert.equal(await page.locator('.minis:not(.quiet) .mini.on').count(), 5);
    assert.equal(await page.locator('.minis.quiet .mini').count(), 5);
    assert.equal(await page.url().includes('t='), false, "le jeton est retiré de l'adresse");
    await shot(page, 'accueil');
  });

  await test('passer en revue, décocher, activer, puis annuler depuis la notification', {}, async (page) => {
    await page.getByRole('button', { name: 'Passer en revue et activer' }).click();
    const dlg = page.locator('dialog[open]');
    assert.equal(await dlg.locator('input[type=checkbox]').count(), 13);
    await shot(page, 'revue');
    await dlg.getByLabel('Recherche sans illustrations du jour').uncheck();
    await dlg.getByRole('button', { name: 'Activer (12)' }).click();
    await page.waitForSelector('.toast');
    assert.equal(await title(page), '1 réglage à améliorer');
    assert.match(await page.locator('.toast').innerText(), /12 réglages activés/);
    assert.match(await page.locator('#bar').innerText(), /voir 3 changements/);
    await shot(page, 'apres-activation');
    await page.locator('.toast').getByRole('button', { name: 'Annuler' }).click();
    await page.waitForFunction(() => document.querySelector('#main h1').textContent.startsWith('13 '));
    assert.match(await page.locator('.toast').innerText(), /12 modifications annulées/);
  });

  await test('un interrupteur active puis annule un réglage, compteurs à jour', {}, async (page) => {
    await page.click('a[href="#/m/Bureau"]');
    const id = 'bureau.fin-de-tache';
    assert.equal(await sw(page, id).getAttribute('aria-checked'), 'false');
    assert.equal(await page.locator('a[href="#/m/Bureau"] .nav-count').innerText(), '4');
    await sw(page, id).click();
    await page.waitForFunction((i) => document.querySelector(`.row[data-id="${i}"] .switch`).getAttribute('aria-disabled') === 'false', id);
    assert.equal(await sw(page, id).getAttribute('aria-checked'), 'true');
    assert.equal(await page.locator(`.row[data-id="${id}"] .switch-label`).innerText(), 'Activé');
    assert.equal(await page.locator('a[href="#/m/Bureau"] .nav-count').innerText(), '3');
    assert.match(await page.locator('.head-action').innerText(), /Activer les 3 recommandés/);
    await sw(page, id).click();
    await page.waitForFunction((i) => document.querySelector(`.row[data-id="${i}"] .switch`).getAttribute('aria-checked') === 'false', id);
    assert.equal(await page.locator('a[href="#/m/Bureau"] .nav-count').innerText(), '4');
    await shot(page, 'bureau');
  });

  await test('au clavier : Tab jusqu’à un interrupteur, Espace le bascule, le focus reste', {}, async (page) => {
    await page.click('a[href="#/m/Explorateur"]');
    await sw(page, 'explorateur.extensions').focus();
    await page.keyboard.press('Space');
    await page.waitForFunction(() => document.querySelector('.row[data-id="explorateur.extensions"] .switch').getAttribute('aria-disabled') === 'false');
    assert.equal(await sw(page, 'explorateur.extensions').getAttribute('aria-checked'), 'true');
    assert.equal(await page.evaluate(() => document.activeElement.closest('.row')?.dataset.id), 'explorateur.extensions');
    await page.keyboard.press('Control+k');
    assert.equal(await page.evaluate(() => document.activeElement.id), 'search');
  });

  await test('un réglage déjà actif avant OptiWin est verrouillé et le dit', {}, async (page) => {
    await page.click('a[href="#/m/Explorateur"]');
    const row = page.locator('.row[data-id="explorateur.fichiers-caches"]');
    assert.equal(await row.locator('.switch').getAttribute('aria-disabled'), 'true');
    assert.equal(await row.locator('.switch-label').innerText(), 'Déjà en place');
  });

  await test('le détail se déplie : aperçu avant/après et clés de registre', {}, async (page) => {
    await page.click('a[href="#/m/Explorateur"]');
    const row = page.locator('.row[data-id="explorateur.extensions"]');
    await row.locator('.row-main').click();
    assert.equal(await row.locator('.row-main').getAttribute('aria-expanded'), 'true');
    assert.equal(await row.locator('.pv').count(), 2);
    assert.match(await row.locator('.tech').innerText(), /HideFileExt = 0/);
    await shot(page, 'detail');
  });

  await test('autorisation administrateur refusée : le réglage revient et explique pourquoi', { env: { MOCK_DENY_UAC: '1' } }, async (page) => {
    await page.click('a[href="#/m/Recherche"]');
    const id = 'recherche.sans-web';
    await sw(page, id).click();
    await page.waitForSelector(`.row[data-id="${id}"] .row-error:not([hidden])`);
    assert.equal(await sw(page, id).getAttribute('aria-checked'), 'false');
    assert.match(await page.locator(`.row[data-id="${id}"] .row-error`).innerText(), /autorisation administrateur a été refusée/);
    await shot(page, 'refus-admin');
  });

  await test('la recherche ignore les accents et se vide avec Échap', {}, async (page) => {
    await page.fill('#search', 'demarrer');
    assert.match(await title(page), /réglages? trouvés?/);
    assert.ok(await page.locator('.row[data-id="bureau.demarrer-sans-promotions"]').count());
    await shot(page, 'recherche');
    await page.fill('#search', 'zzzz');
    assert.equal(await title(page), 'Aucun réglage trouvé');
    await page.press('#search', 'Escape');
    assert.equal(await title(page), '13 réglages à améliorer');
  });

  await test("l'historique liste les modifications et les annule", {}, async (page) => {
    await page.click('a[href="#/historique"]');
    await page.waitForSelector('.empty');
    assert.match(await page.locator('.empty').innerText(), /n'a encore rien modifié/);
    await page.click('a[href="#/m/Tranquillite"]');
    await sw(page, 'tranquillite.ecran-verrouillage').click();
    await page.waitForFunction(() => document.querySelector('.row[data-id="tranquillite.ecran-verrouillage"] .switch').getAttribute('aria-disabled') === 'false');
    await page.click('a[href="#/historique"]');
    await page.waitForSelector('.h-row');
    assert.equal(await page.locator('.h-row').count(), 1);
    assert.match(await page.locator('.h-row').innerText(), /Écran de verrouillage sans messages/);
    assert.equal(await page.locator('.head-action').innerText(), '', 'pas de « Tout annuler » pour une seule ligne');
    await shot(page, 'historique');
    await page.locator('.h-row').getByRole('button').click();
    await page.waitForSelector('.empty');
    // Avec plusieurs modifications : « Tout annuler » demande confirmation puis vide la liste.
    await page.click('a[href="#/"]');
    await page.getByRole('button', { name: 'Passer en revue et activer' }).click();
    await page.locator('dialog[open]').getByRole('button', { name: /^Activer/ }).click();
    await page.waitForFunction(() => document.querySelector('#main h1').textContent === 'Tout est en ordre');
    await page.click('a[href="#/historique"]');
    await page.waitForSelector('.h-row');
    assert.equal(await page.locator('.h-row').count(), 13);
    await page.getByRole('button', { name: 'Tout annuler' }).click();
    assert.match(await page.locator('dialog[open]').innerText(), /Annuler 13 modifications \?/);
    await page.locator('dialog[open]').getByRole('button', { name: 'Tout annuler' }).click();
    await page.waitForSelector('.empty');
  });

  await test('applications : vérification à la demande, confirmation avant de désinstaller', {}, async (page) => {
    await page.click('a[href="#/m/Applications"]');
    const row = page.locator('.row[data-id="applications.clipchamp"]');
    await row.getByRole('button', { name: /Désinstaller/ }).waitFor();
    await page.locator('.row[data-id="applications.cortana"] .row-control', { hasText: 'Absente de ce PC' }).waitFor();
    await row.getByRole('button', { name: /Désinstaller/ }).click();
    const dlg = page.locator('dialog[open]');
    assert.match(await dlg.innerText(), /Désinstaller Clipchamp \?/);
    await shot(page, 'confirmation');
    await dlg.getByRole('button', { name: 'Désinstaller' }).click();
    await page.waitForFunction(() => /Désinstallée/.test(document.querySelector('.row[data-id="applications.clipchamp"] .row-control').textContent));
  });

  await test('développeur : installation, réglage indisponible expliqué, section Avancé repliée', {}, async (page) => {
    await page.click('a[href="#/m/Developpeur"]');
    const row = page.locator('.row[data-id="developpeur.installer-powershell7"]');
    await row.getByRole('button', { name: /Installer/ }).click();
    await page.waitForFunction(() => /Installé/.test(document.querySelector('.row[data-id="developpeur.installer-powershell7"] .row-control').textContent), null, { timeout: 10000 });
    assert.match(await page.locator('.fold', { hasText: 'Ne concerne pas ce PC' }).innerText(), /1 réglage/);
    assert.equal(await page.locator('.fold', { hasText: 'Avancé' }).getAttribute('open'), null);
    await shot(page, 'developpeur');
  });

  await test('Windows a remis un réglage à zéro : l’accueil le signale et le réactive', {}, async (page, mock) => {
    await page.click('a[href="#/m/Bureau"]');
    await sw(page, 'bureau.barres-defilement').click();
    await page.waitForFunction(() => document.querySelector('.row[data-id="bureau.barres-defilement"] .switch').getAttribute('aria-disabled') === 'false');
    mock.resetByWindows('bureau.barres-defilement');
    await page.reload();
    await page.waitForSelector('.row');
    await page.click('a[href="#/"]');
    await page.waitForSelector('.notice');
    assert.match(await page.locator('.notice').innerText(), /Windows a remis 1 réglage/);
    await shot(page, 'remise-a-zero');
    await page.locator('.notice').getByRole('button').click();
    await page.waitForFunction(() => !document.querySelector('.notice'));
  });

  await test("un mini-interrupteur de l'accueil mène au réglage correspondant", {}, async (page) => {
    await page.locator('.board-row', { hasText: 'Recherche' }).locator('.mini').first().click();
    await page.waitForSelector('.row.flash');
    assert.equal(await page.locator('.row.flash').getAttribute('data-id'), 'recherche.sans-web');
    assert.equal(await title(page), 'Recherche');
  });

  await test('tout activé : l’accueil le dit simplement', {}, async (page) => {
    await page.getByRole('button', { name: 'Passer en revue et activer' }).click();
    await page.locator('dialog[open]').getByRole('button', { name: /^Activer/ }).click();
    await page.waitForFunction(() => document.querySelector('#main h1').textContent === 'Tout est en ordre');
    assert.equal(await page.locator('.minis:not(.quiet) .mini:not(.on)').count(), 0);
    await shot(page, 'tout-en-ordre');
  });

  await test('thème sombre et fenêtre étroite : rien ne déborde', { colorScheme: 'dark', viewport: { width: 420, height: 800 } }, async (page) => {
    await page.click('a[href="#/m/Bureau"]');
    await page.waitForSelector('.row');
    const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    assert.ok(overflow <= 0, `débordement horizontal de ${overflow}px`);
    await shot(page, 'etroit-sombre');
  });

  console.log(`\n${passed} tests réussis${process.exitCode ? ', des échecs ci-dessus' : ''}.`);
})();
