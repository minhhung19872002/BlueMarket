import { useEffect, useState } from 'react';
import { FlatList, Pressable, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { router } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useQuery } from '@tanstack/react-query';
import { account, union } from '@/lib/endpoints';
import { formatPrice } from '@/lib/format';
import { proxyMember, useProxyMember } from '@/lib/proxyMember';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, styles as ui } from '@/components/ui';
import { DEFAULT_RECEIVER, loadReceiver, RECEIVER_MODES, receiverLabel, saveReceiver, type ProxyReceiver } from '@/features/orders/proxyReceiver';
import { useTranslation } from '@/i18n';

// UC53 on the app: a union officer finds a member of their organisation, then fills the cart and pays for them
// (address of the member or of the officer, the member's e-gift vouchers with the OTP sent to the member's phone).
// M70 find the member · M71 who receives (kept for next time) · links to M73 (several members) and M74 (orders placed)
export default function UnionBuyScreen() {
  const { t } = useTranslation();
  const current = useProxyMember();
  const [keyword, setKeyword] = useState('');
  const [search, setSearch] = useState('');
  const [receiver, setReceiver] = useState<ProxyReceiver>(DEFAULT_RECEIVER);
  const me = useQuery({ queryKey: ['union-me'], queryFn: union.me });
  const members = useQuery({
    queryKey: ['union-members', search], queryFn: () => union.members(search, 1), enabled: me.data?.isOfficer === true,
  });
  const myAddresses = useQuery({ queryKey: ['addresses'], queryFn: account.addresses, enabled: receiver.mode !== 'member' });
  useEffect(() => { void loadReceiver().then(setReceiver); }, []);
  const choose = (r: ProxyReceiver) => { setReceiver(r); void saveReceiver(r); };

  if (me.isPending) return <Loading />;
  if (me.isError) return <ErrorView error={me.error} onRetry={() => void me.refetch()} />;
  if (!me.data.isOfficer) return <Empty text={t('orders.proxyBuy.officerOnly')} />;

  const header = (
    <>
      <View style={ui.card}>
        <Text>{t('orders.proxyBuy.unit')}<Text style={{ fontWeight: '700' }}>{me.data.unionName}</Text>{t('orders.proxyBuy.memberCount', { count: me.data.memberCount })}</Text>
        <View style={s.links}>
          <Pressable style={s.link} onPress={() => router.push('/mua-ho/danh-sach')} accessibilityRole="button" testID="union-batch">
            <Ionicons name="people-outline" size={22} color={colors.primary} />
            <Text style={s.linkText}>{t('orders.proxyBuy.batch')}</Text>
          </Pressable>
          <Pressable style={s.link} onPress={() => router.push('/mua-ho/don-da-dat')} accessibilityRole="button" testID="union-orders">
            <Ionicons name="receipt-outline" size={22} color={colors.primary} />
            <Text style={s.linkText}>{t('orders.proxyOrders.title')}</Text>
          </Pressable>
        </View>
        {current && (
          <View style={s.current}>
            <Text>{t('orders.cart.proxyBuyingFor')}<Text style={{ fontWeight: '700' }}>{current.fullName}</Text></Text>
            <Button title={t('orders.proxyBuy.stop')} variant="outline" onPress={() => proxyMember.set(null)} style={{ marginTop: space.sm }} testID="proxy-clear" />
          </View>
        )}
      </View>

      <View style={ui.card}>
        <Text style={ui.title}>{t('orders.proxyBuy.receiver')}</Text>
        {RECEIVER_MODES.map((mode) => {
          const on = receiver.mode === mode;
          return (
            <Pressable key={mode} onPress={() => choose({ mode, addressId: mode === receiver.mode ? receiver.addressId : null, label: mode === receiver.mode ? receiver.label : null })}
              style={[s.choice, on && s.choiceOn]} accessibilityRole="radio" accessibilityState={{ selected: on }} testID={`receiver-${mode}`}>
              <Text style={{ fontWeight: '600' }}>{receiverLabel(mode)}</Text>
              <Text style={s.small}>
                {t(`orders.receiver.${mode}Hint`)}
              </Text>
            </Pressable>
          );
        })}
        {receiver.mode !== 'member' && (
          <View style={{ marginTop: space.sm }}>
            {myAddresses.isPending ? <Loading /> : (myAddresses.data ?? []).map((a) => {
              const on = receiver.addressId === a.id;
              return (
                <Pressable key={a.id} onPress={() => choose({ ...receiver, addressId: a.id, label: a.receiverName })} style={[s.address, on && s.choiceOn]}
                  accessibilityRole="radio" accessibilityState={{ selected: on }}>
                  <Ionicons name={on ? 'radio-button-on' : 'radio-button-off'} size={20} color={colors.primary} />
                  <View style={{ flex: 1 }}>
                    <Text style={{ fontWeight: '600' }}>{a.receiverName} · {a.phone}</Text>
                    <Text style={s.small}>{[a.street, a.wardName, a.provinceName].filter(Boolean).join(', ')}</Text>
                  </View>
                </Pressable>
              );
            })}
            <Button title={t('orders.checkout.addAddress')} variant="outline" onPress={() => router.push('/so-dia-chi/sua' as never)} style={{ marginTop: space.sm, minHeight: 48 }} />
          </View>
        )}
      </View>

      <View style={[ui.card, { marginBottom: 0 }]}>
        <Text style={ui.title}>{t('orders.proxyBuy.chooseMember')}</Text>
        <View style={s.search}>
          <TextInput style={[ui.input, { flex: 1 }]} value={keyword} onChangeText={setKeyword} placeholder={t('orders.proxyBuy.searchPlaceholder')}
            returnKeyType="search" onSubmitEditing={() => setSearch(keyword.trim())} accessibilityLabel={t('orders.proxyBuy.searchA11y')} testID="union-search-input" />
          <Button title={t('orders.hub.search')} onPress={() => setSearch(keyword.trim())} style={{ minHeight: 48 }} testID="union-search" />
        </View>
      </View>
    </>
  );

  return (
    <View style={{ flex: 1 }}>
      <FlatList
        data={members.data?.items ?? []}
        keyExtractor={(m) => m.userId}
        keyboardShouldPersistTaps="handled"
        ListHeaderComponent={header}
        ListEmptyComponent={members.isPending ? <Loading /> : members.isError
          ? <ErrorView error={members.error} onRetry={() => void members.refetch()} /> : <Empty text={t('orders.proxyBuy.noMember')} />}
        renderItem={({ item: m }) => (
          <Pressable style={s.row} accessibilityRole="button" testID="union-buy-for"
            onPress={() => {
              proxyMember.set({ userId: m.userId, fullName: m.fullName, maskedPhone: m.maskedPhone, unionName: m.unionName });
              router.push('/gio-hang');
            }}>
            <View style={{ flex: 1 }}>
              <Text style={{ fontWeight: '600' }}>{m.fullName}</Text>
              <Text style={ui.muted}>{[m.maskedPhone, m.memberCode, m.unionName].filter(Boolean).join(' · ')}</Text>
              <Text style={ui.muted}>{m.giftCount > 0 ? t('orders.proxyBuy.gifts', { amount: formatPrice(m.giftBalance), count: m.giftCount }) : t('orders.proxyBuy.noGifts')}</Text>
            </View>
            <Text style={{ color: colors.primary, fontWeight: '600' }}>{t('orders.proxyBuy.buyFor')}</Text>
          </Pressable>
        )}
      />
    </View>
  );
}

const s = StyleSheet.create({
  current: { marginTop: space.md, padding: space.md, backgroundColor: colors.primarySoft, borderRadius: 4 },
  links: { flexDirection: 'row', gap: space.sm, marginTop: space.md },
  link: { flex: 1, flexDirection: 'row', alignItems: 'center', gap: space.sm, minHeight: 48, paddingHorizontal: space.md, borderWidth: 1,
    borderColor: colors.primary, borderRadius: 4 },
  linkText: { color: colors.primary, fontWeight: '600', flexShrink: 1 },
  choice: { borderWidth: 1, borderColor: colors.border, borderRadius: 4, padding: space.md, marginTop: space.sm, minHeight: 48 },
  choiceOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
  address: { flexDirection: 'row', alignItems: 'center', gap: space.sm, padding: space.md, marginTop: space.sm, borderWidth: 1, borderColor: colors.border, borderRadius: 4 },
  small: { color: colors.muted, fontSize: 13 },
  search: { flexDirection: 'row', gap: space.sm, marginTop: space.md, alignItems: 'center' },
  row: { flexDirection: 'row', alignItems: 'center', gap: space.md, padding: space.md, backgroundColor: colors.surface, minHeight: 64,
    borderBottomWidth: 1, borderBottomColor: colors.border },
});
