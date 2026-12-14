// Phase 17 close-out: items 14, 17 and 19 checked again on the live demo site after the deploy. Everything it makes is its
// own — a shop registered by a 099… number (OTP read through the demo's e2e key), its products, partners, stock documents,
// a 099… buyer and COD orders to that shop — and the shop is locked at the end so nothing of it shows on the market.
//
//   cd e2e
//   SH_E2E_BASE_URL=https://bluemarket.bluestar.com.vn SH_E2E_OTP_KEY=… \
//   SH_E2E_ADMIN_USER=… SH_E2E_ADMIN_PASSWORD=… npx playwright test live-p17.spec.cjs
//
// playwright.config.cjs runs it only against the live site (or SH_E2E_LIVE=1), like live-ab.spec.cjs.
// Covered by integration tests only: a parcel the carrier brings back (needs the simulator's failure rate turned to 100 %
// for the whole site) and a month dated back (needs a database update).
const fs = require('fs');
const path = require('path');
const { test, expect } = require('@playwright/test');
const { BASE, apiAs, shopWithProduct, registerViaApi, addAddressViaApi } = require('./helpers.cjs');
const { HAS_ADMIN, OTP_HEADERS, adminLogin, shopConfirms, deliverViaSimulator, uploadEvidence, vnToday, runId } = require('./f2-helpers.cjs');

test.describe.configure({ mode: 'serial', retries: 0 });
test.setTimeout(240_000);

const SAMPLE_PNG = path.join(__dirname, 'fixtures', 'sample.png');

test.describe('Phase 17 mục 14, 17, 19 trên trang thật', () => {
  test.skip(!HAS_ADMIN || !OTP_HEADERS['X-E2E-Key'], 'needs SH_E2E_ADMIN_USER / SH_E2E_ADMIN_PASSWORD and SH_E2E_OTP_KEY');

  let admin, shop, b, supplier;
  const run = runId();

  /** Another approved product of the test shop, with no opening stock. */
  async function product(request, name) {
    const res = await request.post(`${BASE}/api/media/product`, {
      headers: { Authorization: `Bearer ${shop.token}` },
      multipart: { file: { name: 'sample.png', mimeType: 'image/png', buffer: fs.readFileSync(SAMPLE_PNG) } },
    });
    expect(res.ok(), await res.text()).toBe(true);
    const photo = (await res.json()).data;
    const input = {
      ...shop.input, name, media: [{ assetId: photo.id, optionValue: null }],
      skus: [{ ...shop.input.skus[0], sellerSku: `P17-${run}-${name.length}`, stock: 0 }],
    };
    const id = await apiAs(request, shop.token, 'POST', `${b}/products`, input);
    await apiAs(request, shop.token, 'POST', `${b}/products/${id}/actions/submit`);
    await apiAs(request, admin.accessToken, 'POST', `/admin/products/${id}/approve`);
    const sku = (await apiAs(request, shop.token, 'GET', `${b}/stock-documents/skus?q=${encodeURIComponent(name)}`)).find((s) => s.name === name);
    expect(sku, `SKU của ${name}`).toBeTruthy();
    return sku.skuId;
  }

  const skuNow = async (request, skuId, name) =>
    (await apiAs(request, shop.token, 'GET', `${b}/stock-documents/skus?q=${encodeURIComponent(name)}`)).find((s) => s.skuId === skuId);
  const doc = (request, body) => apiAs(request, shop.token, 'POST', `${b}/stock-documents`, body);
  const approve = (request, id) => request.post(`${BASE}/api${b}/stock-documents/${id}/approve`, { headers: { Authorization: `Bearer ${shop.token}` } });

  /** Three approvals of one document at the same moment: exactly one goes through, none fails on the server. */
  async function approveThrice(request, id) {
    const results = await Promise.all([0, 1, 2].map(() => approve(request, id)));
    expect(results.every((r) => r.status() < 500), `không lỗi máy chủ: ${results.map((r) => r.status())}`).toBe(true);
    expect(results.filter((r) => r.ok()).length, `một lần duyệt thành công: ${results.map((r) => r.status())}`).toBe(1);
  }

  test.beforeAll(async ({ request }) => {
    admin = await adminLogin(request);
    shop = await shopWithProduct(request, admin, { stock: 50, price: 150_000 });
    b = `/seller/shops/${shop.shopId}`;
    supplier = await apiAs(request, shop.token, 'POST', `${b}/partners`, { name: `NCC thử Phase 17 ${run}`, type: 'Supplier' });
  });

  test.afterAll(async ({ request }) => {
    if (shop) await apiAs(request, admin.accessToken, 'POST', `/admin/shops/${shop.shopId}/lock`, { reason: `Dữ liệu thử Phase 17 (${run}) trên trang demo — đã kiểm xong` });
  });

  test('Mục 14: duyệt phiếu kho ba lần cùng lúc chỉ có hiệu lực một lần; giá vốn bình quân tính trên mọi phiếu nhập', async ({ request }) => {
    const name = `Hộp mứt thử P17 ${run}`;
    const sku = await product(request, name);

    // Three receipts of one SKU approved at once: 30 in stock, average of 100.000 / 200.000 / 300.000
    const receipts = [];
    for (const price of [100_000, 200_000, 300_000])
      receipts.push(await doc(request, { kind: 'Receipt', partnerId: supplier, lines: [{ skuId: sku, quantity: 10, unitPrice: price }] }));
    const all = await Promise.all(receipts.map((id) => approve(request, id)));
    expect(all.map((r) => r.status())).toEqual([200, 200, 200]);
    let now = await skuNow(request, sku, name);
    expect([now.stock, Number(now.averageCost)]).toEqual([30, 200_000]);

    // A receipt with a zero total (hàng tặng)
    await approveThrice(request, await doc(request, { kind: 'Receipt', partnerId: supplier, lines: [{ skuId: sku, quantity: 5, unitPrice: 0 }] }));
    now = await skuNow(request, sku, name);
    expect(now.stock).toBe(35);

    // A retail sale without a partner
    const sale = await doc(request, { kind: 'SalesInvoice', lines: [{ skuId: sku, quantity: 4, unitPrice: 300_000 }] });
    await approveThrice(request, sale);
    expect((await skuNow(request, sku, name)).stock).toBe(31);

    // A customer return without a partner, naming the sale
    await approveThrice(request, await doc(request, { kind: 'CustomerReturn', sourceDocumentId: sale, lines: [{ skuId: sku, quantity: 3, unitPrice: 300_000 }] }));
    expect((await skuNow(request, sku, name)).stock).toBe(34);
  });

  test('Mục 19: XNT tính giá trị theo giá vốn lúc chứng từ phát sinh, khớp với chứng từ đã duyệt', async ({ request }) => {
    const name = `Hộp trà thử P17 ${run}`;
    const sku = await product(request, name);
    const approved = async (body) => {
      const id = await doc(request, body);
      expect((await approve(request, id)).status()).toBe(200);
      return id;
    };
    // 10 at 100.000, 5 sold (cost 100.000), then 10 at 200.000 — today's average is 166.666,67
    await approved({ kind: 'Receipt', partnerId: supplier, lines: [{ skuId: sku, quantity: 10, unitPrice: 100_000 }] });
    const sale = await approved({ kind: 'SalesInvoice', lines: [{ skuId: sku, quantity: 5, unitPrice: 250_000 }] });
    await approved({ kind: 'Receipt', partnerId: supplier, lines: [{ skuId: sku, quantity: 10, unitPrice: 200_000 }] });

    const today = vnToday();
    const report = await apiAs(request, shop.token, 'GET', `${b}/books/xnt?from=${today}&to=${today}&q=${encodeURIComponent(name)}`);
    const row = report.rows.items.find((r) => r.name === name);
    expect(row, 'dòng XNT của hàng thử').toBeTruthy();
    const values = ['openingQty', 'openingValue', 'inQty', 'inValue', 'outQty', 'outValue', 'closingQty', 'closingValue'].map((k) => Number(row[k]));
    // At today's average the 5 sold would read 833.333 and the closing 2.500.000 would not add up
    expect(values).toEqual([0, 0, 20, 3_000_000, 5, 500_000, 15, 2_500_000]);

    // Independent check: the sale's own line, as the document stores it
    const sold = await apiAs(request, shop.token, 'GET', `${b}/stock-documents/${sale}`);
    expect(sold.lines[0].quantity * Number(sold.lines[0].unitCost)).toBe(values[5]);
  });

  test('Mục 17: đơn sàn đã có phiếu xuất — shop huỷ, hoặc hoàn tiền không lấy hàng — đều sinh chứng từ đảo đã duyệt', async ({ request }) => {
    const buyer = await registerViaApi(request, `Người Mua Thử P17 ${run}`);
    const { token } = await addAddressViaApi(request, buyer);
    const product = await apiAs(request, token, 'GET', `/products/${shop.productId}`);

    async function order(quantity) {
      await apiAs(request, token, 'POST', '/cart/items', { skuId: product.skus[0].id, quantity });
      const checkout = {
        addressId: null, shops: [{ shopId: shop.shopId, carrierCode: null, voucherCode: null, note: `P17-${run}` }],
        platformVoucherCode: null, freeshipVoucherCode: null, useCoins: false, paymentMethod: 'Cod',
      };
      const quote = await apiAs(request, token, 'POST', '/checkout/quote', checkout);
      const res = await request.post(`${BASE}/api/checkout`, {
        headers: { Authorization: `Bearer ${token}`, 'Idempotency-Key': `p17-${run}-${quantity}-${Date.now()}` },
        data: { checkout, expectedGrandTotal: quote.grandTotal },
      });
      expect(res.ok(), res.ok() ? '' : await res.text()).toBe(true);
      const placed = (await res.json()).data.orders[0];
      await shopConfirms(request, shop, placed.id);
      return placed;
    }
    async function copies(code) {
      const rows = (await apiAs(request, shop.token, 'GET', `${b}/stock-documents?q=${code}&pageSize=20`)).items.filter((r) => r.orderCode === code);
      return Promise.all(rows.map((r) => apiAs(request, shop.token, 'GET', `${b}/stock-documents/${r.id}`)));
    }
    async function reversal(code, quantity, number) {
      let docs = [];
      await expect(async () => {
        docs = await copies(code);
        expect(docs.map((d) => d.kind).sort()).toEqual(['CustomerReturn', 'SalesInvoice']);
      }).toPass({ timeout: 30_000 });
      const sale = docs.find((d) => d.kind === 'SalesInvoice');
      const back = docs.find((d) => d.kind === 'CustomerReturn');
      expect(back.status).toBe('Approved');
      expect(back.isOnline).toBe(true);
      expect(back.sourceDocumentId).toBe(sale.id);
      expect(back.number).toBe(number);
      expect(back.lines.reduce((s, l) => s + l.quantity, 0)).toBe(quantity);
      return { sale, back };
    }

    // 1. Cancelled by the shop while waiting for pickup: the goods never left, the cost goes back as sold
    const first = await order(3);
    expect((await copies(first.code)).map((d) => d.kind)).toEqual(['SalesInvoice']);
    await apiAs(request, shop.token, 'POST', `${b}/orders/${first.id}/cancel`, { reason: 'Hết hàng (thử Phase 17)' });
    const cancelled = await reversal(first.code, 3, `TH${first.code}`);
    expect(cancelled.back.total).toBe(cancelled.sale.total);
    expect(Number(cancelled.back.lines[0].unitCost)).toBe(Number(cancelled.sale.lines[0].unitCost));

    // 2. Refund without the goods: revenue down, cost untouched
    const second = await order(2);
    await deliverViaSimulator(request, admin, token, second.code);
    await apiAs(request, token, 'POST', `/orders/${second.code}/received`);
    const evidence = await uploadEvidence(request, token);
    const item = (await apiAs(request, token, 'GET', `/orders/${second.code}`)).items[0];
    const asked = await apiAs(request, token, 'POST', `/orders/${second.code}/returns`, {
      type: 'RefundOnly', reason: 'Damaged', description: 'Hộp bị móp, có ảnh (thử Phase 17)',
      lines: [{ orderItemId: item.id, quantity: 1 }], evidenceAssetIds: [evidence],
    });
    await apiAs(request, shop.token, 'POST', `${b}/returns/${asked.id}/actions`, { action: 'Approve' });
    // A return is numbered after the return request (an order may be returned more than once)
    const refunded = await reversal(second.code, 1, `TH${asked.code}`);
    expect(refunded.back.total).toBeGreaterThan(0);
    expect(Number(refunded.back.lines[0].unitCost)).toBe(0);
  });
});
