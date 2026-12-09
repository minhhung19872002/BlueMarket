import { useEffect } from 'react';
import { Linking, Platform, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack } from 'expo-router';
import { useQuery } from '@tanstack/react-query';
import { useAppConfig } from '@/lib/appConfig';
import { formatNumber } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { ErrorView, Loading } from '@/components/ui';
import { contentApi } from '@/features/comms/api';
import { MenuRow, SectionTitle } from '@/features/comms/MenuRow';
import { recordAppVisit } from '@/features/comms/visits';

// M95 (UC56): address (opens the map — on the configured pin when SITE.MAP_LATITUDE / _LONGITUDE are set), phone (call), email (mail),
// số lượt truy cập (total, today, online now)
function openMap(address: string, lat?: number | null, lng?: number | null) {
  const q = encodeURIComponent(address);
  const pin = lat != null && lng != null ? `${lat},${lng}` : null;
  const native = pin
    ? (Platform.OS === 'ios' ? `maps:0,0?ll=${pin}&q=${q}` : `geo:${pin}?q=${pin}(${q})`)
    : (Platform.OS === 'ios' ? `maps:0,0?q=${q}` : `geo:0,0?q=${q}`);
  void Linking.openURL(native).catch(() => Linking.openURL(`https://www.google.com/maps/search/?api=1&query=${pin ? encodeURIComponent(pin) : q}`));
}

export default function ContactScreen() {
  const config = useAppConfig();
  const site = useQuery({ queryKey: ['site'], queryFn: contentApi.site, staleTime: 10 * 60_000 });
  const visits = useQuery({ queryKey: ['site-visits'], queryFn: contentApi.visits, refetchInterval: 60_000 });
  // Counted once per app launch; also here in case the app shell did not do it yet
  useEffect(() => { void recordAppVisit().then(() => void visits.refetch()); }, []); // eslint-disable-line react-hooks/exhaustive-deps

  const header = <Stack.Screen options={{ title: 'Liên hệ' }} />;
  if (site.isPending) return <>{header}<Loading /></>;
  if (site.isError) return <>{header}<ErrorView error={site.error} onRetry={() => void site.refetch()} /></>;
  const info = site.data;
  const hotline = info.hotline || config.data?.hotline || '';
  const email = info.supportEmail || config.data?.supportEmail || '';
  const zalo = info.zaloOaId ?? config.data?.zaloOaId ?? null;

  return (
    <ScrollView testID="contact-screen">
      {header}
      <View style={s.head}>
        <Text style={s.name}>{info.platformName}</Text>
        {info.legalName ? <Text style={[s.small, { textAlign: 'left' }]}>{info.legalName}</Text> : null}
        {info.taxCode ? <Text style={[s.small, { textAlign: 'left' }]}>Mã số thuế: {info.taxCode}</Text> : null}
      </View>
      <SectionTitle text="Thông tin liên hệ" />
      {info.legalAddress ? <MenuRow icon="location-outline" label="Địa chỉ" detail={info.legalAddress} onPress={() => openMap(info.legalAddress, info.latitude, info.longitude)} testID="contact-address" /> : null}
      {hotline ? <MenuRow icon="call-outline" label="Điện thoại" detail={hotline} onPress={() => void Linking.openURL(`tel:${hotline.replace(/[^\d+]/g, '')}`)} testID="contact-phone" /> : null}
      {email ? <MenuRow icon="mail-outline" label="Email" detail={email} onPress={() => void Linking.openURL(`mailto:${email}`)} testID="contact-email" /> : null}
      {zalo ? <MenuRow icon="chatbubbles-outline" label="Zalo OA" detail="Nhắn tin qua Zalo" onPress={() => void Linking.openURL(`https://zalo.me/${encodeURIComponent(zalo)}`)} testID="contact-zalo" /> : null}
      {info.social.map((n) => (
        <MenuRow key={n.url} icon="globe-outline" label={n.name} onPress={() => void Linking.openURL(n.url)} />
      ))}

      <SectionTitle text="Số lượt truy cập" />
      <View style={s.stats} testID="contact-visits">
        <Stat label="Tổng lượt truy cập" value={visits.data?.total} />
        <Stat label="Hôm nay" value={visits.data?.today} />
        <Stat label="Đang trực tuyến" value={visits.data?.online} />
      </View>
    </ScrollView>
  );
}

const Stat = ({ label, value }: { label: string; value: number | undefined }) => (
  <View style={s.stat} accessible accessibilityLabel={`${label}: ${value ?? 'đang tải'}`}>
    <Text style={s.statValue}>{value === undefined ? '…' : formatNumber(value)}</Text>
    <Text style={s.small}>{label}</Text>
  </View>
);

const s = StyleSheet.create({
  head: { backgroundColor: colors.surface, padding: space.md, gap: 2 },
  name: { fontSize: 20, fontWeight: '700', color: colors.text },
  small: { fontSize: 13, color: colors.muted, textAlign: 'center' },
  stats: { flexDirection: 'row', gap: space.sm, paddingHorizontal: space.md, paddingBottom: space.xl },
  stat: { flex: 1, backgroundColor: colors.surface, borderRadius: 6, padding: space.md, alignItems: 'center', gap: 4 },
  statValue: { fontSize: 20, fontWeight: '700', color: colors.primary },
});
