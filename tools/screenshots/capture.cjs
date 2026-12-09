// Screenshots for the bid file (spec 13.1): one image per screen of UC01–UC64, desktop 1440 px for every app and
// mobile 390 px for the buyer site (phân hệ C), then screenshots/INDEX.md (UC code → images, plus the codes left without
// an image). The screens and their UC codes come from the apps themselves — the UC_BY_PATH maps of web, seller and admin
// (components/UcBadge.tsx) — so this list never drifts from the badges shown on screen.
//
// Run against a Demo stack (SITE.MODE = demo, so every image carries its UC badge), from the repository root:
//   cd e2e && npm ci && npx playwright install chromium && cd ..
//   SHOT_BASE_URL=http://localhost:18000 \
//   SHOT_BUYER_USER=0900000001 SHOT_BUYER_PASSWORD=... \
//   SHOT_SELLER_USER=0900000101 SHOT_SELLER_PASSWORD=... \
//   SHOT_ADMIN_USER=admin SHOT_ADMIN_PASSWORD=... \
//   [SHOT_OFFICER_USER=... SHOT_OFFICER_PASSWORD=...]  # cán bộ công đoàn, for UC53 mua hộ
//   node tools/screenshots/capture.cjs
// Seed passwords are printed once by the API (docker compose logs api | grep SEED). Missing credentials skip that app.
const fs = require('fs');
const path = require('path');

const ROOT = path.resolve(__dirname, '..', '..');
// Playwright is installed with the e2e suite: no second copy
const { chromium } = require(require.resolve('@playwright/test', { paths: [path.join(ROOT, 'e2e')] }));

const BASE = (process.env.SHOT_BASE_URL || 'http://localhost:18000').replace(/\/$/, '');
const OUT = path.resolve(process.env.SHOT_OUT || path.join(ROOT, 'screenshots'));
const env = (k) => process.env[k] || null;

/** UC_BY_PATH of one app, read from its UcBadge.tsx: { '/path': 'UC31 · UC32' }. */
function ucMap(app) {
  const src = fs.readFileSync(path.join(ROOT, app, 'src', 'components', 'UcBadge.tsx'), 'utf8');
  const block = src.slice(src.indexOf('UC_BY_PATH'), src.indexOf('}', src.indexOf('UC_BY_PATH')));
  const map = {};
  for (const m of block.matchAll(/'([^']+)':\s*'([^']+)'/g)) map[m[1]] = m[2];
  if (Object.keys(map).length === 0) throw new Error(`No UC_BY_PATH in ${app}`);
  return map;
}

/** 'UC44 – UC48' → [UC44…UC48]; 'UC31 · UC32' → [UC31, UC32]; 'Mục 8' → ['Mục 8']. */
function codes(label) {
  const out = [];
  for (const part of label.split('·').map((s) => s.trim())) {
    const range = part.match(/^UC(\d+)\s*[–-]\s*UC(\d+)$/);
    if (range) for (let n = Number(range[1]); n <= Number(range[2]); n++) out.push(`UC${String(n).padStart(2, '0')}`);
    else out.push(part);
  }
  return out;
}

const slugOf = (p) => (p === '/' ? 'trang-chu' : p.replace(/^\//, '').replace(/[/:]+/g, '-'));
const fileCode = (label) => codes(label)[0].replace(/\s+/g, '').replace('Mục', 'Muc');

// Screens shown to signed-out visitors only (a signed-in buyer is sent away from them)
const WEB_ANON = ['/dang-nhap', '/dang-ky', '/quen-mat-khau', '/kich-hoat'];
// Prefixes that are detail pages only: captured through a real link found on another page
const WEB_DETAIL_ONLY = ['/san-pham', '/shop', '/lp', '/trang'];

const VIEWPORTS = { desktop: { width: 1440, height: 900 }, mobile: { width: 390, height: 844 } };
const shots = []; // { codes, app, path, file }
const problems = [];

async function settle(page) {
  await page.waitForLoadState('networkidle', { timeout: 20_000 }).catch(() => {});
  // Lazy images below the fold: scroll once so the full-page capture is complete
  await page.evaluate(async () => {
    for (let y = 0; y < document.body.scrollHeight; y += 600) { window.scrollTo(0, y); await new Promise((r) => setTimeout(r, 80)); }
    window.scrollTo(0, 0);
  });
  await page.waitForTimeout(400);
}

async function capture(page, app, label, urlPath, variant, routeKey) {
  const url = `${BASE}${app === 'web' ? '' : `/${app}`}${urlPath}`;
  try {
    await page.goto(url, { waitUntil: 'domcontentloaded', timeout: 30_000 });
    await settle(page);
    if (!(await page.getByTestId('uc-badge').isVisible().catch(() => false)))
      problems.push(`${app}${urlPath}: không thấy nhãn UC (SITE.MODE chưa là demo, hoặc trang chuyển hướng)`);
    const file = `${fileCode(label)}_${app}-${slugOf(routeKey)}_${variant}.png`;
    await page.screenshot({ path: path.join(OUT, file), fullPage: true });
    shots.push({ codes: codes(label), app, path: urlPath, file });
    return true;
  } catch (e) {
    problems.push(`${app}${urlPath}: ${e.message.split('\n')[0]}`);
    return false;
  }
}

async function signIn(browser, app, user, password, viewport) {
  const context = await browser.newContext({ viewport, locale: 'vi-VN', timezoneId: 'Asia/Ho_Chi_Minh' });
  // Returning visitor: the home popup does not cover the screens
  await context.addInitScript(() => localStorage.setItem('sh_popup_seen', JSON.stringify({ at: Date.now() })));
  const page = await context.newPage();
  await page.goto(app === 'web' ? `${BASE}/dang-nhap` : `${BASE}/${app}/`);
  await page.locator('input[aria-label="Tên đăng nhập"], input#username, input[name="username"]').first().fill(user);
  await page.locator('input[aria-label="Mật khẩu"], input[type="password"]').first().fill(password);
  await page.getByTestId('login-submit').click();
  await page.waitForURL((u) => !u.pathname.endsWith('/dang-nhap'), { timeout: 20_000 }).catch(() => {});
  await settle(page);
  return page;
}

async function webScreens(browser, variant) {
  const map = ucMap('web');
  const viewport = VIEWPORTS[variant];
  const anon = await (await browser.newContext({ viewport, locale: 'vi-VN' })).newPage();
  for (const p of WEB_ANON) if (map[p]) await capture(anon, 'web', map[p], p, variant, p);

  const user = env('SHOT_BUYER_USER');
  const page = user ? await signIn(browser, 'web', user, env('SHOT_BUYER_PASSWORD'), viewport) : anon;
  if (!user) problems.push('web: thiếu SHOT_BUYER_USER — trang tài khoản chụp ở trạng thái chưa đăng nhập');
  const links = new Set();
  const harvest = async () => {
    for (const href of await page.$$eval('a[href^="/"]', (as) => as.map((a) => a.getAttribute('href')))) links.add(href.split('?')[0]);
  };
  for (const [p, label] of Object.entries(map)) {
    if (WEB_ANON.includes(p) || WEB_DETAIL_ONLY.includes(p)) continue;
    if (p === '/tai-khoan/mua-ho' && env('SHOT_OFFICER_USER')) continue; // taken with the union officer below
    if (await capture(page, 'web', label, p, variant, p)) await harvest();
  }
  // Detail pages (product, shop, landing page, footer page): the first real link of each kind seen on the way
  for (const prefix of [...WEB_DETAIL_ONLY, '/tin-tuc', '/danh-muc']) {
    // The landing page is reached from campaigns / notifications, not always from a page on the way: fall back to the seeded one
    const href = [...links].find((h) => h.startsWith(`${prefix}/`)) ?? (prefix === '/lp' ? '/lp/cho-tet-cong-doan-2027' : undefined);
    if (href) {
      await capture(page, 'web', map[prefix], href, variant, `${prefix}-chi-tiet`);
      if (prefix === '/san-pham') await harvest(); // the product page links its shop
    } else if (WEB_DETAIL_ONLY.includes(prefix)) problems.push(`web${prefix}/…: không tìm thấy liên kết nào để chụp trang chi tiết`);
  }
  const shopHref = [...links].find((h) => h.startsWith('/shop/'));
  if (shopHref && !shots.some((s) => s.path === shopHref && s.file.endsWith(`_${variant}.png`))) await capture(page, 'web', map['/shop'], shopHref, variant, '/shop-chi-tiet');

  if (env('SHOT_OFFICER_USER')) {
    const officer = await signIn(browser, 'web', env('SHOT_OFFICER_USER'), env('SHOT_OFFICER_PASSWORD'), viewport);
    await capture(officer, 'web', map['/tai-khoan/mua-ho'], '/tai-khoan/mua-ho', variant, '/tai-khoan/mua-ho');
  }
}

async function backOffice(browser, app, userVar, passVar) {
  const map = ucMap(app);
  const viewport = VIEWPORTS.desktop;
  const anon = await (await browser.newContext({ viewport, locale: 'vi-VN' })).newPage();
  if (map['/dang-nhap']) await capture(anon, app, map['/dang-nhap'], '/dang-nhap', 'desktop', '/dang-nhap');
  if (app === 'seller' && map['/dang-ky-ban-hang']) await capture(anon, app, map['/dang-ky-ban-hang'], '/dang-ky-ban-hang', 'desktop', '/dang-ky-ban-hang');
  if (!env(userVar)) { problems.push(`${app}: thiếu ${userVar} — bỏ qua các màn hình sau đăng nhập`); return; }
  const page = await signIn(browser, app, env(userVar), env(passVar), viewport);
  for (const [p, label] of Object.entries(map)) {
    if (p === '/dang-nhap' || p === '/dang-ky-ban-hang') continue;
    await capture(page, app, label, p, 'desktop', p);
  }
}

function writeIndex() {
  const byCode = new Map();
  for (const s of shots) for (const c of s.codes) (byCode.get(c) || byCode.set(c, []).get(c)).push(s);
  const all = [];
  for (let n = 1; n <= 64; n++) if (n !== 12) all.push(`UC${String(n).padStart(2, '0')}`); // HSMT has no UC12
  const extra = [...byCode.keys()].filter((c) => !all.includes(c)).sort();
  const lines = [
    '# Ảnh minh hoạ chức năng — Chương V HSMT',
    '',
    `Chụp tự động bằng \`tools/screenshots/capture.cjs\` lúc ${new Date().toLocaleString('vi-VN', { timeZone: 'Asia/Ho_Chi_Minh' })}, máy chủ ${BASE}.`,
    'Desktop 1440 px cho mọi phân hệ; mobile 390 px cho sàn (phân hệ C). Góc mỗi ảnh hiện mã UC (chế độ Demo).',
    '',
    '| Mã | Màn hình | Ảnh |',
    '|---|---|---|',
  ];
  for (const c of [...all, ...extra]) {
    const list = byCode.get(c) || [];
    const screens = [...new Set(list.map((s) => `${s.app}${s.path}`))].join('<br>') || '—';
    const files = list.map((s) => `[${s.file}](${s.file})`).join('<br>') || '**chưa có ảnh**';
    lines.push(`| ${c} | ${screens} | ${files} |`);
  }
  const missing = all.filter((c) => !byCode.has(c));
  lines.push('', `Tổng: ${shots.length} ảnh, ${all.length - missing.length}/${all.length} mã UC có ảnh.`);
  if (missing.length) lines.push('', `Chưa có ảnh tự động (chụp tay hoặc bổ sung vào UC_BY_PATH): ${missing.join(', ')}.`);
  if (problems.length) lines.push('', '## Cảnh báo khi chụp', '', ...problems.map((p) => `- ${p}`));
  fs.writeFileSync(path.join(OUT, 'INDEX.md'), `${lines.join('\n')}\n`);
  return missing;
}

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  const browser = await chromium.launch();
  try {
    await webScreens(browser, 'desktop');
    await webScreens(browser, 'mobile');
    await backOffice(browser, 'seller', 'SHOT_SELLER_USER', 'SHOT_SELLER_PASSWORD');
    await backOffice(browser, 'admin', 'SHOT_ADMIN_USER', 'SHOT_ADMIN_PASSWORD');
  } finally {
    await browser.close();
  }
  const missing = writeIndex();
  console.log(`${shots.length} ảnh → ${OUT}; UC chưa có ảnh: ${missing.join(', ') || 'không'}; cảnh báo: ${problems.length}`);
})().catch((e) => { console.error(e); process.exit(1); });
