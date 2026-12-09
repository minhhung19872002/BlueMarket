import { useEffect, useState, type ReactNode } from 'react';
import { Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { ApiError } from '@/lib/api';
import { useAuth } from '@/lib/auth';
import { formatDate, formatPrice } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { ProductTile } from '@/components/ProductGrid';
import { campaignApi, type CampaignBlock, type CampaignVoucher, type FlashBoard } from '@/features/comms/api';
import { openLink } from '@/features/comms/links';
import type { ProductCard } from '@/lib/types';
import type { TFunction } from 'i18next';
import { useTranslation } from '@/i18n';

// M87 (UC64): a landing page /lp/{slug} drawn natively from the same block JSON as the web (GET /api/campaigns/{slug},
// which also counts the view). Blocks: Banner, Vouchers, FlashSale, Products, Registered, Text, Image, Cta.
export default function LandingPageScreen() {
  const { t } = useTranslation();
  const { slug } = useLocalSearchParams<{ slug: string }>();
  const page = useQuery({ queryKey: ['campaign', slug], queryFn: () => campaignApi.get(slug), retry: false });
  const header = <Stack.Screen options={{ title: page.data?.name ?? t('comms.landing.defaultTitle') }} />;
  if (page.isPending) return <>{header}<Loading /></>;
  if (page.isError) {
    return (
      <>{header}
        {page.error instanceof ApiError && page.error.status === 404 ? (
          <Empty text={t('comms.landing.notFound')}>
            <Button title={t('comms.landing.home')} variant="outline" onPress={() => router.replace('/')} style={{ marginTop: space.md }} />
          </Empty>
        ) : <ErrorView error={page.error} onRetry={() => void page.refetch()} />}
      </>
    );
  }
  const data = page.data;
  // The end is the first moment after the programme: the last day shown is the one before it
  const lastDay = new Date(new Date(data.endAt).getTime() - 1).toISOString();
  return (
    <>
      {header}
      <ScrollView testID="campaign-page" contentContainerStyle={{ paddingBottom: space.xl }}>
        <View style={s.head}>
          <Text style={s.name}>{data.name}</Text>
          <Text style={ui.muted}>{t('comms.landing.period', { start: formatDate(data.startAt), end: formatDate(lastDay) })}</Text>
        </View>
        {data.blocks.map((b, i) => <Block key={i} b={b} />)}
      </ScrollView>
    </>
  );
}

function Block({ b }: { b: CampaignBlock }) {
  const { t } = useTranslation();
  switch (b.type) {
    case 'Banner':
      return (
        <Pressable onPress={() => openLink(b.link)} disabled={!b.link} accessibilityRole={b.link ? 'link' : 'image'}
          accessibilityLabel={b.title ?? t('comms.landing.banner')} testID="campaign-banner">
          {b.imageUrl
            ? <Image source={b.imageUrl} style={s.banner} contentFit="cover" cachePolicy="disk" />
            : <View style={[s.banner, s.bannerText]}><Text style={s.bannerTitle}>{b.title}</Text></View>}
          {/* An image-less banner shows its title; artwork carries its own unless the server says otherwise */}
          {b.imageUrl && b.hasTextInImage === false && b.title ? <Text style={s.overlay}>{b.title}</Text> : null}
        </Pressable>
      );
    case 'Vouchers':
      return (
        <Section title={b.title ?? t('comms.landing.vouchers')}>
          {(b.vouchers ?? []).map((v) => <VoucherTicket key={v.id} v={v} />)}
        </Section>
      );
    case 'FlashSale':
      return b.flashSale ? <FlashBlock board={b.flashSale} title={b.title} /> : null;
    case 'Text':
      return (
        <View style={s.section} testID="campaign-text">
          {b.title ? <Text style={s.sectionTitle}>{b.title}</Text> : null}
          {b.body ? <Text style={s.body}>{b.body}</Text> : null}
        </View>
      );
    case 'Image':
      return b.imageUrl ? (
        <Pressable onPress={() => openLink(b.link)} disabled={!b.link} accessibilityRole={b.link ? 'link' : 'image'} accessibilityLabel={b.title ?? t('comms.landing.image')}
          style={{ marginTop: space.sm }}>
          <Image source={b.imageUrl} style={s.image} contentFit="contain" cachePolicy="disk" />
        </Pressable>
      ) : null;
    case 'Cta':
      return b.link ? (
        <View style={s.section}>
          <Button title={b.title ?? t('comms.landing.cta')} onPress={() => openLink(b.link)} testID="campaign-cta" style={{ minHeight: 52 }} />
        </View>
      ) : null;
    case 'Products':
    case 'Registered': {
      const products = b.products ?? [];
      if (b.type === 'Registered' && products.length === 0) return null;
      return (
        <Section title={b.title ?? (b.type === 'Registered' ? t('comms.landing.registered') : t('comms.landing.products'))}>
          <Grid products={products} />
        </Section>
      );
    }
    default:
      // A block type added to the web later: skipped rather than breaking the page
      return null;
  }
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <View style={s.section}>
      <Text style={s.sectionTitle}>{title}</Text>
      {children}
    </View>
  );
}

/** Two products a row (ProductGrid's FlatList cannot sit inside this ScrollView). */
function Grid({ products }: { products: ProductCard[] }) {
  const rows: ProductCard[][] = [];
  for (let i = 0; i < products.length; i += 2) rows.push(products.slice(i, i + 2));
  return (
    <View style={{ gap: space.sm }}>
      {rows.map((row) => (
        <View key={row[0].id} style={{ flexDirection: 'row', gap: space.sm }}>
          {row.map((p) => <ProductTile key={p.id} p={p} />)}
          {row.length === 1 && <View style={{ flex: 1 }} />}
        </View>
      ))}
    </View>
  );
}

const describe = (v: CampaignVoucher, t: TFunction) =>
  v.type === 'FreeShipping' ? t('comms.landing.voucher.freeShipping', { max: formatPrice(v.maxDiscount ?? 0) })
    : v.type === 'Amount' ? t('comms.landing.voucher.amount', { value: formatPrice(v.discountValue) })
      : v.maxDiscount ? t('comms.landing.voucher.percentMax', { percent: v.discountPercentBp / 100, max: formatPrice(v.maxDiscount) })
        : t('comms.landing.voucher.percent', { percent: v.discountPercentBp / 100 });

/** "Lưu" puts the voucher in the wallet (UC35); a guest signs in first. */
function VoucherTicket({ v }: { v: CampaignVoucher }) {
  const { t } = useTranslation();
  const { status } = useAuth();
  const [saved, setSaved] = useState(false);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState('');
  const claim = async () => {
    if (status !== 'signedIn') {
      router.push('/dang-nhap');
      return;
    }
    setBusy(true);
    try {
      setMessage((await campaignApi.claimVoucher(v.id)).message);
      setSaved(true);
    } catch (e) {
      setMessage(errorMessage(e));
    } finally {
      setBusy(false);
    }
  };
  return (
    <View style={s.ticket} testID="campaign-voucher">
      <View style={s.stub}><Text style={s.stubText}>{v.type === 'FreeShipping' ? t('comms.landing.voucher.stubFreeShipping') : t('comms.landing.voucher.stubVoucher')}</Text></View>
      <View style={{ flex: 1, padding: space.sm, gap: 2 }}>
        <Text style={{ fontWeight: '700', color: colors.text, fontSize: 15 }}>{describe(v, t)}</Text>
        {v.minOrder > 0 && <Text style={s.small}>{t('comms.landing.voucher.minOrder', { value: formatPrice(v.minOrder) })}</Text>}
        <Text style={s.small}>{t('comms.landing.voucher.codeExpiry', { code: v.code, date: formatDate(v.endAt) })}</Text>
        {message ? <Text style={[s.small, { color: colors.primary }]}>{message}</Text> : null}
      </View>
      <Button title={saved ? t('comms.landing.voucher.saved') : t('comms.landing.voucher.save')} onPress={() => void claim()} disabled={saved} loading={busy}
        style={{ alignSelf: 'center', marginRight: space.sm, minHeight: 48 }} testID="campaign-voucher-save" />
    </View>
  );
}

/** Time left until `endIso`, ticking every second, against the server clock. */
function useCountdown(endIso: string, serverTime: string) {
  const [offset] = useState(() => new Date(serverTime).getTime() - Date.now());
  const [now, setNow] = useState(() => Date.now() + offset);
  useEffect(() => {
    const t = setInterval(() => setNow(Date.now() + offset), 1_000);
    return () => clearInterval(t);
  }, [offset]);
  const ms = Math.max(0, new Date(endIso).getTime() - now);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${pad(Math.floor(ms / 3_600_000))}:${pad(Math.floor((ms % 3_600_000) / 60_000))}:${pad(Math.floor((ms % 60_000) / 1_000))}`;
}

function FlashBlock({ board, title }: { board: FlashBoard; title: string | null }) {
  const { t } = useTranslation();
  const slot = board.slot;
  const target = slot ? (slot.running ? slot.endAt : slot.startAt) : board.serverTime;
  const left = useCountdown(target, board.serverTime);
  return (
    <View style={s.section} testID="campaign-flash-sale">
      <View style={{ flexDirection: 'row', alignItems: 'center', gap: space.sm }}>
        <Text style={[s.sectionTitle, { color: colors.primary, marginBottom: 0 }]}>{title ?? t('comms.landing.flash.title')}</Text>
        {slot && <Text style={s.clock} accessibilityLabel={`${slot.running ? t('comms.landing.flash.endsIn') : t('comms.landing.flash.startsIn')} ${left}`}>{slot.running ? t('comms.landing.flash.endsIn') : t('comms.landing.flash.startsIn')} {left}</Text>}
        <View style={{ flex: 1 }} />
        <Pressable onPress={() => router.push('/flash-sale' as never)} style={s.more} accessibilityRole="link" testID="campaign-flash-more">
          <Text style={{ color: colors.primary }}>{t('comms.landing.flash.seeAll')}</Text>
        </Pressable>
      </View>
      {board.items.length === 0 ? <Text style={ui.muted}>{t('comms.landing.flash.empty')}</Text> : (
        <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: space.sm }}>
          {board.items.map((it) => (
            <Pressable key={it.itemId} style={s.flashItem} onPress={() => router.push(`/product/${it.productId}` as never)} accessibilityLabel={it.name}>
              <Image source={it.imageUrl} style={s.flashImg} contentFit="cover" cachePolicy="disk" />
              <Text style={ui.price}>{formatPrice(it.flashPrice)}</Text>
              {it.basePrice > it.flashPrice && <Text style={s.strike}>{formatPrice(it.basePrice)}</Text>}
              <View style={s.bar}><View style={[s.barFill, { width: `${Math.min(100, Math.max(0, it.soldPercent))}%` }]} /></View>
              <Text style={s.small}>{it.soldPercent >= 100 ? t('comms.landing.flash.soldOut') : t('comms.landing.flash.sold', { percent: it.soldPercent })}</Text>
            </Pressable>
          ))}
        </ScrollView>
      )}
    </View>
  );
}

const s = StyleSheet.create({
  head: { backgroundColor: colors.surface, padding: space.md, gap: 4 },
  name: { fontSize: 20, fontWeight: '700', color: colors.text },
  banner: { width: '100%', aspectRatio: 2.4, backgroundColor: colors.primarySoft },
  bannerText: { alignItems: 'center', justifyContent: 'center', padding: space.lg },
  bannerTitle: { fontSize: 20, fontWeight: '700', color: colors.primary, textAlign: 'center' },
  overlay: { position: 'absolute', left: space.md, bottom: space.md, color: '#fff', fontSize: 18, fontWeight: '700', textShadowColor: '#000', textShadowRadius: 4 },
  section: { backgroundColor: colors.surface, padding: space.md, marginTop: space.sm },
  sectionTitle: { fontSize: 16, fontWeight: '700', color: colors.text, marginBottom: space.sm, textTransform: 'uppercase' },
  body: { fontSize: 16, lineHeight: 24, color: colors.text },
  image: { width: '100%', aspectRatio: 16 / 9, backgroundColor: colors.surface },
  ticket: { flexDirection: 'row', borderWidth: 1, borderColor: colors.border, borderRadius: 6, marginBottom: space.sm, overflow: 'hidden', backgroundColor: colors.surface },
  stub: { width: 72, backgroundColor: colors.primary, alignItems: 'center', justifyContent: 'center' },
  stubText: { color: '#fff', fontWeight: '700', fontSize: 11 },
  small: { fontSize: 13, color: colors.muted },
  clock: { backgroundColor: colors.text, color: '#fff', fontSize: 13, paddingHorizontal: 6, borderRadius: 3, overflow: 'hidden' },
  more: { minHeight: 48, justifyContent: 'center' },
  flashItem: { width: 130, gap: 2 },
  flashImg: { width: 130, height: 130, borderRadius: 4, backgroundColor: colors.bg },
  strike: { fontSize: 12, color: colors.muted, textDecorationLine: 'line-through' },
  bar: { height: 8, borderRadius: 4, backgroundColor: colors.primarySoft, overflow: 'hidden', marginTop: 2 },
  barFill: { height: 8, backgroundColor: colors.primary },
});
