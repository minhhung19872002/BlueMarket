import { useEffect, useMemo, useRef, useState } from 'react';
import { Link, Navigate, useNavigate } from 'react-router-dom';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { checkoutApi, type CheckoutRequest, type PaymentMethod, type ShippingOption, type PaymentOption } from '../api/commerce';
import VoucherPicker from '../components/VoucherPicker';
import QueryState from '../components/QueryState';
import { useShopVouchers } from '../stores/shopVouchers';
import { accountApi, type Address } from '../api/account';
import { ApiError } from '../api/http';
import { useAuth } from '../context/AuthContext';
import { CART_KEY } from '../context/CartContext';
import { formatCount, formatPrice } from '../lib/money';
import { formatDate } from '../lib/datetime';
import { goTo } from '../lib/navigation';
import { handleImgError, sizedImage } from '../lib/image';
import { AddressForm } from './account/AddressesPage';
import './account/Account.css';
import './Checkout.css';
import { Banknote, Check, Coins, CreditCard, Gift, MapPin, QrCode, Store, Truck, Wallet, X, type LucideIcon } from 'lucide-react';
import { Badge } from '../components/ui';
import '../components/VoucherPicker.css';
import { usePageTitle } from '../lib/pageTitle';
import { useCoinChoice } from '../stores/coinChoice';
import { usePlatformVoucher } from '../stores/platformVoucher';
import { useProxyMember } from '../stores/proxyMember';
import { giftApi, unionApi } from '../api/gift';
import { ProxyReceiverForm, type TypedReceiver } from '../components/ProxyReceiverForm';

const METHOD_ICONS: Partial<Record<PaymentMethod, LucideIcon>> = { Cod: Banknote, Wallet, Simulated: QrCode, VnPay: QrCode, MoMo: Wallet, ZaloPay: Wallet, GiftVoucher: Gift };

const newKey = () => (typeof crypto !== 'undefined' && 'randomUUID' in crypto ? crypto.randomUUID() : `${Date.now()}-${Math.random()}`);

const Checkout = () => {
  usePageTitle('Thanh toán');
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { isLoggedIn, isChecking } = useAuth();
  const idempotencyKey = useRef(newKey());

  const [addressId, setAddressId] = useState<string | null>(null);
  // Thêm địa chỉ ngay tại trang (II.7): the new one is picked for this order
  const [adding, setAdding] = useState(false);
  const [picking, setPicking] = useState(false);
  const [carriers, setCarriers] = useState<Record<string, string>>({});
  // One carrier line per shop; "Thay đổi" opens the list of that shop (#216)
  const [carrierOpen, setCarrierOpen] = useState<Record<string, boolean>>({});
  // Shared with the cart (E6): a shop voucher picked there is the one used here, and the other way round
  const shopVouchers = useShopVouchers((st) => st.codes);
  const setShopVoucher = useShopVouchers((st) => st.set);
  const [notes, setNotes] = useState<Record<string, string>>({});
  // Shared with the cart's total bar (G8 C)
  const platformCode = usePlatformVoucher((st) => st.code);
  const setPlatformCode = usePlatformVoucher((st) => st.setCode);
  const [freeshipCode, setFreeshipCode] = useState<string | null>(null);
  // The cart's total bar sets it too (#221)
  const useCoins = useCoinChoice((st) => st.useCoins);
  const setUseCoins = useCoinChoice((st) => st.setUseCoins);
  const [method, setMethod] = useState<PaymentMethod>('Cod');
  const [option, setOption] = useState<PaymentOption>('Default');
  const [walletPin, setWalletPin] = useState('');
  // SPEC 7.1: e-gift vouchers chosen (null = every usable one) and the OTP sent to their owner
  const [giftIds, setGiftIds] = useState<string[] | null>(null);
  const [giftOtp, setGiftOtp] = useState('');
  const [giftOtpInfo, setGiftOtpInfo] = useState('');
  const [sendingOtp, setSendingOtp] = useState(false);
  // UC53: buying for a member of the officer's union
  const proxy = useProxyMember((st) => st.member);
  const setProxy = useProxyMember((st) => st.setMember);
  // UC53 / Q45: "người nhận hộ" typed in for this order only (kept in memory, never in an address book)
  const [receiver, setReceiver] = useState<TypedReceiver | null>(null);
  const [typingReceiver, setTypingReceiver] = useState(false);
  const [placing, setPlacing] = useState(false);
  const [error, setError] = useState('');

  const addresses = useQuery({ queryKey: ['addresses'], queryFn: accountApi.addresses, enabled: isLoggedIn });
  const memberAddresses = useQuery({
    queryKey: ['union-member-addresses', proxy?.userId],
    queryFn: () => unionApi.addresses(proxy!.userId),
    enabled: isLoggedIn && !!proxy,
  });

  const request: CheckoutRequest = useMemo(
    () => ({
      addressId,
      shops: Array.from(new Set([...Object.keys(carriers), ...Object.keys(shopVouchers)])).map((shopId) => ({
        shopId,
        carrierCode: carriers[shopId] ?? null,
        voucherCode: shopVouchers[shopId] ?? null,
      })),
      platformVoucherCode: platformCode,
      freeshipVoucherCode: freeshipCode,
      useCoins,
      paymentMethod: method,
      paymentOption: option,
      giftVoucherIds: method === 'GiftVoucher' ? giftIds : null,
      proxyForUserId: proxy?.userId ?? null,
      receiver: proxy && receiver ? receiver : null,
    }),
    [addressId, carriers, shopVouchers, platformCode, freeshipCode, useCoins, method, option, giftIds, proxy, receiver],
  );

  const quoteQuery = useQuery({
    queryKey: ['checkout-quote', request],
    queryFn: () => checkoutApi.quote(request),
    enabled: isLoggedIn,
    placeholderData: keepPreviousData,
    staleTime: 0,
  });

  if (isChecking) return <div className="page-loader"><div className="loading-spinner" /></div>;
  if (!isLoggedIn) return <Navigate to="/dang-nhap" replace state={{ from: '/thanh-toan' }} />;
  const quote = quoteQuery.data;
  // First quote still loading, or it failed: spinner or the error with "Thử lại" (F3)
  if (!quote) return <div className="container"><QueryState query={quoteQuery}>{() => null}</QueryState></div>;

  if (quote.shops.length === 0) {
    return (
      <div className="checkout-page">
        <div className="container checkout-empty">
          <p>{quote.problems[0] ?? 'Không có sản phẩm để thanh toán.'}</p>
          <Link to="/gio-hang" className="checkout-empty-btn">Về giỏ hàng</Link>
        </div>
      </div>
    );
  }

  const place = async () => {
    setError('');
    setPlacing(true);
    try {
      const body: CheckoutRequest = {
        ...request,
        // A typed receiver has no address id: the receiver itself is sent again
        addressId: request.receiver ? null : request.addressId ?? quote.address?.id ?? null,
        shops: quote.shops.map((s) => ({
          shopId: s.shopId,
          carrierCode: s.carrierCode,
          voucherCode: shopVouchers[s.shopId] ?? null,
          note: notes[s.shopId]?.trim() || null,
        })),
      };
      // The OTP is turned into a one-time ticket right before placing (it proves the voucher owner agreed)
      const giftTicket = method === 'GiftVoucher' ? (await giftApi.verifyOtp(proxy?.userId ?? null, giftOtp)).ticket : undefined;
      const result = await checkoutApi.place(idempotencyKey.current, body, quote.grandTotal, method === 'Wallet' ? walletPin : undefined, giftTicket);
      void queryClient.invalidateQueries({ queryKey: CART_KEY });
      if (result.payment?.redirectUrl) goTo(navigate, result.payment.redirectUrl);
      else navigate(`/dat-hang-thanh-cong?checkout=${result.checkoutId}`);
    } catch (e) {
      if (e instanceof ApiError && e.status === 409) {
        // Prices / vouchers moved (or a wrong wallet PIN): show the new numbers and let the buyer confirm again
        setWalletPin('');
        setGiftOtp('');
        await quoteQuery.refetch();
        idempotencyKey.current = newKey();
      }
      setError(e instanceof ApiError ? e.message : 'Không đặt được hàng, vui lòng thử lại.');
      window.scrollTo(0, 0);
    } finally {
      setPlacing(false);
    }
  };

  const payOptions = quote.paymentMethods.find((m) => m.code === method)?.options;
  const itemCount = quote.shops.reduce((n, s) => n + s.lines.reduce((m, l) => m + l.quantity, 0), 0);
  const savings = quote.shippingDiscount + quote.comboDiscount + quote.shopDiscount + quote.platformDiscount + quote.coinUsed;
  const placeDisabled = !quote.canPlace || placing || quoteQuery.isFetching || (method === 'Wallet' && walletPin.length !== 6)
    || (method === 'GiftVoucher' && giftOtp.length !== 6);
  const chosenGifts = quote.gift?.vouchers.filter((v) => v.selected).map((v) => v.id) ?? [];
  const toggleGift = (id: string) =>
    setGiftIds(chosenGifts.includes(id) ? chosenGifts.filter((x) => x !== id) : [...chosenGifts, id]);
  const sendGiftOtp = async () => {
    setSendingOtp(true);
    try {
      setGiftOtpInfo((await giftApi.sendOtp(proxy?.userId ?? null)).message);
    } catch (e) {
      setGiftOtpInfo(e instanceof ApiError ? e.message : 'Không gửi được mã xác thực.');
    } finally {
      setSendingOtp(false);
    }
  };

  return (
    <div className="checkout-page">
      <div className="container">
        <h1 className="checkout-title">Thanh toán</h1>

        {error && <div className="checkout-error" role="alert" data-testid="checkout-error">{error}</div>}
        {quote.problems.length > 0 && (
          <ul className="checkout-problems" data-testid="checkout-problems">
            {quote.problems.map((p) => <li key={p}>{p}</li>)}
          </ul>
        )}

        <div className="checkout-layout">
          <div className="checkout-main">
            {quote.proxyFor && (
              <div className="checkout-box checkout-proxy" data-testid="checkout-proxy">
                <h2 className="checkout-box-title">Mua hộ, nhận hộ cho đoàn viên</h2>
                <p>
                  <strong>{quote.proxyFor.fullName}</strong>
                  {quote.proxyFor.maskedPhone && ` · ${quote.proxyFor.maskedPhone}`}
                  {quote.proxyFor.memberCode && ` · Mã ĐV ${quote.proxyFor.memberCode}`}
                  {quote.proxyFor.unionName && ` · ${quote.proxyFor.unionName}`}
                </p>
                {(memberAddresses.data?.length ?? 0) > 0 && (
                  <div className="checkout-proxy-addresses">
                    <span>Giao tới địa chỉ của đoàn viên:</span>
                    {memberAddresses.data!.map((a) => (
                      <button key={a.id} type="button" className={`checkout-proxy-address ${!request.receiver && quote.address?.id === a.id ? 'active' : ''}`}
                        onClick={() => { setReceiver(null); setAddressId(a.id); }} data-testid="proxy-address">
                        {a.receiverName} · {[a.street, a.wardName, a.provinceName].filter(Boolean).join(', ')}
                      </button>
                    ))}
                  </div>
                )}
                {receiver && (
                  <div className="checkout-proxy-addresses">
                    <span>Người nhận hộ khác:</span>
                    <button type="button" className={`checkout-proxy-address ${request.receiver ? 'active' : ''}`} onClick={() => setTypingReceiver(true)}
                      data-testid="proxy-receiver-current">
                      {receiver.receiverName} · {receiver.phone} · {receiver.street}
                    </button>
                  </div>
                )}
                {typingReceiver && (
                  <ProxyReceiverForm initial={receiver} onCancel={() => setTypingReceiver(false)}
                    onDone={(r) => { setReceiver(r); setTypingReceiver(false); }} />
                )}
                <span className="checkout-address-actions">
                  {!typingReceiver && (
                    <button type="button" className="checkout-address-manage" onClick={() => setTypingReceiver(true)} data-testid="proxy-receiver-add">
                      {receiver ? 'Sửa người nhận hộ' : '+ Nhập người nhận khác'}
                    </button>
                  )}
                  <Link to="/tai-khoan/mua-ho" className="checkout-address-manage">Đổi đoàn viên</Link>
                  <button type="button" className="checkout-address-manage"
                    onClick={() => { setProxy(null); setAddressId(null); setGiftIds(null); setReceiver(null); setTypingReceiver(false); }}
                    data-testid="proxy-clear">Mua cho chính tôi</button>
                </span>
              </div>
            )}

            {/* Envelope-striped address card (G2-B4); "Thay đổi" opens the address book */}
            <div className="checkout-box checkout-address" data-testid="checkout-address">
              <h2 className="checkout-box-title"><MapPin size={18} aria-hidden /> Địa chỉ nhận hàng</h2>
              {quote.address ? (
                <div className="checkout-address-current">
                  <strong>{quote.address.receiverName} · {quote.address.phone}</strong>
                  <span>{quote.address.fullAddress}</span>
                  {(addresses.data?.length ?? 0) > 1 && (
                    <button type="button" className="checkout-address-change" onClick={() => setPicking(true)} data-testid="address-change">Thay đổi</button>
                  )}
                </div>
              ) : (
                <p>Bạn chưa có địa chỉ nhận hàng.</p>
              )}
              {adding ? (
                <div className="checkout-address-form" data-testid="checkout-address-form">
                  <AddressForm initial={null} onDone={(saved) => { setAdding(false); if (saved) { setReceiver(null); setAddressId(saved.id); } }} />
                </div>
              ) : (
                <span className="checkout-address-actions">
                  <button type="button" className="checkout-address-manage" onClick={() => setAdding(true)} data-testid="checkout-address-add">+ Thêm địa chỉ mới</button>
                  <Link to="/tai-khoan/dia-chi" className="checkout-address-manage">Sửa sổ địa chỉ</Link>
                </span>
              )}
            </div>
            {picking && addresses.data && (
              <AddressDialog addresses={addresses.data} current={quote.address?.id ?? null}
                onPick={(id) => { setReceiver(null); setAddressId(id); setPicking(false); }} onClose={() => setPicking(false)} />
            )}

            {quote.shops.map((shop) => (
              <div key={shop.shopId} className="checkout-box" data-testid="checkout-shop">
                {/* The shop, then the column names of its lines on wide screens (G-VIS round 4) */}
                <div className="checkout-shop-head">
                  <div className="checkout-shop-name">
                    {shop.isMall && <Badge tone="mall">Mall</Badge>} <Store size={16} aria-hidden /> {shop.shopName}
                  </div>
                  <span className="cp-col-price">Đơn giá</span>
                  <span className="cp-col-qty">Số lượng</span>
                  <span className="cp-col-total">Thành tiền</span>
                </div>
                {shop.lines.map((it) => (
                  <div key={it.skuId} className="checkout-product" data-testid="checkout-item">
                    <div className="cp-col-product">
                      <img src={sizedImage(it.imageUrl, 200)} alt={it.name} onError={handleImgError} />
                      <div>
                        <div className="checkout-product-name">{it.name}</div>
                        {it.variant && <div className="checkout-product-variant">Phân loại: {it.variant}</div>}
                        {it.priceLabel && <span className="checkout-price-label">{it.priceLabel}</span>}
                      </div>
                    </div>
                    <span className="cp-col-price">{formatPrice(it.unitPrice)}</span>
                    <span className="cp-col-qty">x{it.quantity}</span>
                    <span className="cp-col-total checkout-product-total">{formatPrice(it.lineTotal)}</span>
                  </div>
                ))}

                {(shop.gifts ?? []).map((g) => (
                  <div key={g.skuId} className="checkout-product checkout-gift" data-testid="checkout-gift">
                    <div className="cp-col-product"><div className="checkout-product-name"><Gift size={14} aria-hidden /> Quà tặng: {g.name}{g.variant && ` (${g.variant})`}</div></div>
                    <span className="cp-col-price">{formatPrice(0)}</span>
                    <span className="cp-col-qty">x{g.quantity}</span>
                    <span className="cp-col-total">{formatPrice(0)}</span>
                  </div>
                ))}
                {shop.comboDiscount > 0 && (
                  <div className="checkout-combo" data-testid="checkout-combo">Ưu đãi combo của shop: −{formatPrice(shop.comboDiscount)}</div>
                )}
                {(shop.parcels?.length ?? 0) > 1 && (
                  <div className="checkout-parcels" data-testid="checkout-parcels">
                    Đơn của shop được gửi thành {shop.parcels!.length} kiện từ các kho khác nhau:
                    <ul>
                      {shop.parcels!.map((p) => (
                        <li key={p.no}>
                          Kiện {p.no} — {p.warehouseName}: {shop.lines.filter((l) => p.productIds.includes(l.productId)).map((l) => l.name).join(', ')}
                          {' '}· phí vận chuyển {formatPrice(p.shippingFee)}
                        </li>
                      ))}
                    </ul>
                  </div>
                )}

                <div className="checkout-shop-options">
                  <VoucherPicker
                    title="Voucher của shop"
                    options={shop.shopVoucherOptions}
                    value={shopVouchers[shop.shopId] ?? null}
                    onChange={(code) => setShopVoucher(shop.shopId, code)}
                    testId="shop-voucher"
                  />
                  <label className="checkout-note">
                    <span>Lời nhắn:</span>
                    <input
                      value={notes[shop.shopId] ?? ''}
                      maxLength={200}
                      onChange={(e) => setNotes({ ...notes, [shop.shopId]: e.target.value })}
                      placeholder="Lưu ý cho người bán…"
                      aria-label={`Lời nhắn cho ${shop.shopName}`}
                    />
                  </label>
                  <CarrierChoice
                    shipBy={shop.expectedShipDate}
                    shopId={shop.shopId}
                    shopName={shop.shopName}
                    options={shop.shippingOptions}
                    value={shop.carrierCode}
                    open={carrierOpen[shop.shopId] ?? false}
                    onOpen={() => setCarrierOpen({ ...carrierOpen, [shop.shopId]: true })}
                    onPick={(code) => {
                      setCarriers({ ...carriers, [shop.shopId]: code });
                      setCarrierOpen({ ...carrierOpen, [shop.shopId]: false });
                    }}
                  />
                </div>
                <div className="checkout-shop-total">
                  Tổng số tiền ({shop.lines.reduce((s, l) => s + l.quantity, 0)} sản phẩm): <strong>{formatPrice(shop.total)}</strong>
                </div>
              </div>
            ))}

            <div className="checkout-box">
              <VoucherPicker title="Voucher Chợ Tết" options={quote.platformVouchers} value={platformCode} onChange={setPlatformCode} testId="platform-voucher" />
              <VoucherPicker title="Mã miễn phí vận chuyển" options={quote.freeshipVouchers} value={freeshipCode} onChange={setFreeshipCode} testId="freeship-voucher" />
              <label className="checkout-coins">
                <span><Coins size={18} aria-hidden /> Xu Chợ Tết <small>(có {formatCount(quote.coins.balance)} xu)</small></span>
                <span>
                  {useCoins && quote.coins.used > 0 && <span className="checkout-coins-used">−{formatPrice(quote.coins.used)}</span>}
                  <input type="checkbox" role="switch" checked={useCoins} onChange={(e) => setUseCoins(e.target.checked)} disabled={quote.coins.balance === 0}
                    aria-label="Dùng Xu Chợ Tết" data-testid="use-coins" />
                </span>
              </label>
            </div>

            <div className="checkout-box">
              <h2 className="checkout-box-title"><CreditCard size={18} aria-hidden /> Phương thức thanh toán</h2>
              <div className="checkout-methods" role="radiogroup" aria-label="Phương thức thanh toán">
                {quote.paymentMethods.map((m) => {
                  const Icon = METHOD_ICONS[m.code] ?? CreditCard;
                  return (
                    <label key={m.code} className={`checkout-method ${method === m.code ? 'active' : ''} ${m.available ? '' : 'disabled'}`} data-testid={`method-${m.code}`}>
                      <input type="radio" name="payment" checked={method === m.code} disabled={!m.available} onChange={() => { setMethod(m.code); setOption('Default'); }} />
                      <Icon size={22} aria-hidden className="checkout-method-icon" />
                      <span className="checkout-method-text">
                        {m.name}
                        {!m.available && m.reason && <small>{m.reason}</small>}
                      </span>
                      {method === m.code && <span className="checkout-method-tick" aria-hidden><Check size={10} strokeWidth={3} /></span>}
                    </label>
                  );
                })}
              </div>
              {payOptions && payOptions.length >= 2 && (
                <div className="checkout-options" data-testid="payment-options">
                  <span className="checkout-options-title">Hình thức tại cổng:</span>
                  {payOptions.map((o) => (
                    <label key={o.code} className={`checkout-method ${option === o.code ? 'active' : ''} ${o.available ? '' : 'disabled'}`} data-testid={`option-${o.code}`}>
                      <input type="radio" name="payment-option" checked={option === o.code} disabled={!o.available} onChange={() => setOption(o.code)} />
                      <span className="checkout-method-text">
                        {o.name}
                        {!o.available && o.reason && <small>{o.reason}</small>}
                      </span>
                    </label>
                  ))}
                  {(option === 'Installment' || option === 'PayLater') && (
                    <small className="checkout-options-note">Kỳ hạn, lãi suất và việc duyệt khoản do cổng thanh toán và đối tác tài chính quyết định; Chợ Tết Công đoàn không cấp tín dụng.</small>
                  )}
                </div>
              )}
            </div>

          {/* The totals close the page under the payment method, figures to the right, like the reference marketplace
              (G-VIS round 5, #222); on phones "Đặt hàng" and the total stick to the bottom of the screen */}
          <section className="checkout-box checkout-summary" data-testid="checkout-summary" aria-label="Tóm tắt đơn hàng">
            <h2 className="checkout-box-title">Chi tiết thanh toán</h2>
            <div className="checkout-summary-row"><span>Tổng tiền hàng ({itemCount} sản phẩm)</span><span>{formatPrice(quote.subtotal)}</span></div>
            <div className="checkout-summary-row"><span>Tổng tiền phí vận chuyển</span><span data-testid="checkout-shipping-fee">{formatPrice(quote.shippingFee)}</span></div>
            {quote.shippingDiscount > 0 && <div className="checkout-summary-row"><span>Giảm giá phí vận chuyển</span><span data-testid="checkout-shipping-discount">−{formatPrice(quote.shippingDiscount)}</span></div>}
            {quote.comboDiscount > 0 && <div className="checkout-summary-row"><span>Ưu đãi combo</span><span>−{formatPrice(quote.comboDiscount)}</span></div>}
            {quote.shopDiscount > 0 && <div className="checkout-summary-row"><span>Voucher của shop</span><span>−{formatPrice(quote.shopDiscount)}</span></div>}
            {quote.platformDiscount > 0 && <div className="checkout-summary-row"><span>Voucher Chợ Tết</span><span>−{formatPrice(quote.platformDiscount)}</span></div>}
            {quote.coinUsed > 0 && <div className="checkout-summary-row"><span>Xu Chợ Tết</span><span>−{formatPrice(quote.coinUsed)}</span></div>}
            {quote.coinCashback > 0 && <div className="checkout-summary-row"><span>Hoàn xu sau khi nhận hàng</span><span>+{formatCount(quote.coinCashback)} xu</span></div>}
            <div className="checkout-summary-row checkout-summary-total">
              <span>Tổng thanh toán</span>
              <span data-testid="checkout-total">{formatPrice(quote.grandTotal)}</span>
            </div>
            {savings > 0 && <div className="checkout-summary-saving">Tiết kiệm {formatPrice(savings)}</div>}
            {method === 'Wallet' && (
              <label className="checkout-wallet-pin">
                Mật khẩu Ví Chợ Tết
                <input type="password" inputMode="numeric" autoComplete="off" maxLength={6} value={walletPin}
                  onChange={(e) => setWalletPin(e.target.value.replace(/\D/g, ''))} data-testid="wallet-pin" />
              </label>
            )}
            {method === 'GiftVoucher' && quote.gift && (
              <div className="checkout-gift-pay" data-testid="checkout-gift-pay">
                <strong>Phiếu quà tặng Công đoàn của {quote.gift.ownerName}</strong>
                {quote.gift.vouchers.map((v) => (
                  <label key={v.id} className={`checkout-gift-voucher ${v.applies ? '' : 'disabled'}`}>
                    <input type="checkbox" checked={v.selected} disabled={!v.applies} onChange={() => toggleGift(v.id)} data-testid="gift-voucher" />
                    <span>{v.batchName} · {v.code} · còn {formatPrice(v.balance)} · HSD {formatDate(v.expiresAt)}</span>
                    {v.reason && <small>{v.reason}</small>}
                  </label>
                ))}
                <span>Phiếu chi trả {formatPrice(quote.gift.covered)}{quote.gift.missing > 0 && ` · còn thiếu ${formatPrice(quote.gift.missing)}`}</span>
                <div className="checkout-gift-otp">
                  <button type="button" className="checkout-address-manage" onClick={sendGiftOtp} disabled={sendingOtp} data-testid="gift-otp-send">
                    Gửi mã OTP tới {quote.gift.maskedPhone ?? 'số điện thoại chủ phiếu'}
                  </button>
                  <input inputMode="numeric" autoComplete="one-time-code" maxLength={6} placeholder="Mã OTP 6 số" value={giftOtp}
                    onChange={(e) => setGiftOtp(e.target.value.replace(/\D/g, ''))} data-testid="gift-otp" aria-label="Mã OTP" />
                </div>
                {giftOtpInfo && <small role="status">{giftOtpInfo}</small>}
              </div>
            )}
            <div className="checkout-summary-foot">
              <p className="checkout-terms">Nhấn "Đặt hàng" đồng nghĩa với việc bạn đồng ý tuân theo <Link to="/trang/dieu-khoan-su-dung">Điều khoản Chợ Tết Công đoàn</Link>.</p>
              <div className="checkout-place-bar">
                <span className="checkout-place-bar-total">Tổng: <strong>{formatPrice(quote.grandTotal)}</strong></span>
                <button type="button" className="checkout-place" onClick={place} disabled={placeDisabled} data-testid="place-order">
                  {placing ? 'Đang đặt hàng…' : 'Đặt hàng'}
                </button>
              </div>
            </div>
          </section>
          </div>
        </div>
      </div>
    </div>
  );
};

/** A shop's carrier as on the reference marketplace (#216): the chosen one on a line with "Thay đổi", the list only while changing. */
const CarrierChoice = ({ shopId, shopName, options, value, open, onOpen, onPick, shipBy }: {
  shopId: string; shopName: string; options: ShippingOption[]; value: string | null; open: boolean; onOpen: () => void; onPick: (code: string) => void;
  shipBy?: string | null;
}) => {
  const current = options.find((o) => o.code === value);
  const eta = (o: ShippingOption) => `Nhận dự kiến ${formatDate(`${o.expectedDate}T12:00:00+07:00`)}`;
  return (
    <div className="checkout-carriers">
      {/* "Thay đổi" on the title line: the chosen carrier keeps its whole row, even on a phone */}
      <span className="checkout-carriers-title">
        <Truck size={16} aria-hidden /> Đơn vị vận chuyển
        {current && !open && options.length > 1 && (
          <button type="button" className="checkout-carrier-change" onClick={onOpen} data-testid="carrier-change"
            aria-label={`Thay đổi đơn vị vận chuyển của ${shopName}`}>Thay đổi</button>
        )}
      </span>
      {current && !open ? (
        <div className="checkout-carrier checkout-carrier-current active" data-testid="carrier-current">
          <span className="checkout-carrier-name"><strong>{current.name}</strong> {eta(current)}</span>
          <span className="checkout-carrier-fee">{formatPrice(current.fee)}</span>
        </div>
      ) : (
        <div className="checkout-carrier-list" role="radiogroup" aria-label={`Đơn vị vận chuyển của ${shopName}`}>
          {options.map((o) => (
            <label key={o.code} className={`checkout-carrier ${value === o.code ? 'active' : ''}`} data-testid="carrier-option">
              <input type="radio" name={`carrier-${shopId}`} checked={value === o.code} onChange={() => onPick(o.code)}
                onClick={() => { if (value === o.code) onPick(o.code); }} />
              <span className="checkout-carrier-name"><strong>{o.name}</strong> {eta(o)}</span>
              <span className="checkout-carrier-fee">{formatPrice(o.fee)}</span>
            </label>
          ))}
        </div>
      )}
      {shipBy && (
        <span className="checkout-ship-by" data-testid="checkout-ship-by">
          Shop gửi hàng dự kiến trước {formatDate(`${shipBy}T12:00:00+07:00`)}
        </span>
      )}
    </div>
  );
};

/** The address book as a dialog (G2-B4): one radio card per saved address, the default one marked. */
const AddressDialog = ({ addresses, current, onPick, onClose }: { addresses: Address[]; current: string | null; onPick: (id: string) => void; onClose: () => void }) => {
  const [draft, setDraft] = useState(current);
  const panel = useRef<HTMLDivElement>(null);
  useEffect(() => {
    panel.current?.querySelector<HTMLInputElement>('input:checked, input')?.focus();
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose(); };
    document.addEventListener('keydown', onKey);
    return () => document.removeEventListener('keydown', onKey);
  }, [onClose]);
  return (
    <div className="voucher-dialog" role="presentation">
      <button type="button" className="voucher-dialog-backdrop" aria-label="Đóng" tabIndex={-1} onClick={onClose} />
      <div className="voucher-dialog-panel" role="dialog" aria-modal="true" aria-labelledby="address-dialog-title" ref={panel} data-testid="address-dialog">
        <div className="voucher-dialog-head">
          <h2 id="address-dialog-title">Địa chỉ của tôi</h2>
          <button type="button" className="voucher-dialog-close" onClick={onClose} aria-label="Đóng"><X size={20} aria-hidden /></button>
        </div>
        <div className="voucher-dialog-list" role="radiogroup" aria-label="Địa chỉ nhận hàng">
          {addresses.map((a) => (
            <label key={a.id} className={`checkout-address-option ${draft === a.id ? 'is-checked' : ''}`} data-testid="address-option">
              <input type="radio" name="checkout-address" checked={draft === a.id} onChange={() => setDraft(a.id)} />
              <span>
                <strong>{a.receiverName}</strong> | {a.phone}
                <span className="checkout-address-option-line">{[a.street, a.wardName, a.districtName, a.provinceName].filter(Boolean).join(', ')}</span>
                {a.isDefault && <Badge tone="outline">Mặc định</Badge>}
              </span>
            </label>
          ))}
        </div>
        <div className="voucher-dialog-foot">
          <button type="button" className="voucher-dialog-none" data-confirm="dialog" onClick={onClose}>Huỷ</button>
          <button type="button" className="voucher-dialog-ok" onClick={() => draft && onPick(draft)} disabled={!draft} data-testid="address-confirm">Xác nhận</button>
        </div>
      </div>
    </div>
  );
};

export default Checkout;
