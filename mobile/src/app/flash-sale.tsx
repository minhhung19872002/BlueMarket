import { useCallback, useEffect, useMemo, useState } from 'react';
import { Alert, Platform, Pressable, ScrollView, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { Stack, router, useFocusEffect } from 'expo-router';
import { FlashList } from '@shopify/flash-list';
import * as Notifications from 'expo-notifications';
import { useQuery } from '@tanstack/react-query';
import { colors, space } from '@/lib/theme';
import { formatDate, formatNumber, formatPrice } from '@/lib/format';
import { Empty, ErrorView, Loading, styles as ui } from '@/components/ui';
import { discovery, type FlashBoard, type FlashBoardItem, type FlashBoardSlot } from '@/features/discovery/api';
import { clock, countdown, useNow } from '@/features/discovery/hooks';
import { OfflineStrip } from '@/features/discovery/components';
import { t as translate, useTranslation } from '@/i18n';

const reminderId = (slot: FlashBoardSlot, item: FlashBoardItem) => `flash-${slot.id}-${item.itemId}`;

/** Local notification at the slot start, opening the product (data.link is read by the root layout) */
async function scheduleReminder(slot: FlashBoardSlot, item: FlashBoardItem): Promise<boolean> {
  let { status } = await Notifications.getPermissionsAsync();
  if (status !== 'granted') status = (await Notifications.requestPermissionsAsync()).status;
  if (status !== 'granted') {
    Alert.alert(translate('discovery.flash.notifOff'), translate('discovery.flash.notifOffBody'));
    return false;
  }
  if (Platform.OS === 'android') {
    await Notifications.setNotificationChannelAsync('promotions', { name: translate('discovery.flash.channel'), importance: Notifications.AndroidImportance.DEFAULT });
  }
  await Notifications.scheduleNotificationAsync({
    identifier: reminderId(slot, item),
    content: {
      title: translate('discovery.flash.reminderTitle'),
      body: translate('discovery.flash.reminderBody', { name: item.name, price: formatPrice(item.flashPrice) }),
      data: { link: `/product/${item.productId}` },
    },
    trigger: { type: Notifications.SchedulableTriggerInputTypes.DATE, date: new Date(slot.startAt), channelId: 'promotions' },
  });
  return true;
}

function SoldBar({ percent, sold }: { percent: number; sold: number }) {
  const { t } = useTranslation();
  const p = Math.max(0, Math.min(100, percent));
  return (
    <View style={s.barTrack} accessibilityLabel={t('discovery.common.soldPercent', { percent: p })}>
      <View style={[s.barFill, { width: `${p}%` }]} />
      <Text style={s.barText}>{p >= 100 ? t('discovery.flash.soldAll') : sold > 0 ? t('discovery.common.soldPercent', { percent: p }) : t('discovery.flash.justOpened')}</Text>
    </View>
  );
}

// M21 / UC59: Flash Sale slots (running / upcoming), flash price, % off, "Đã bán x%", countdown; "Nhắc tôi" for upcoming items
export default function FlashSaleScreen() {
  const { t } = useTranslation();
  const [slotId, setSlotId] = useState<string | undefined>(undefined);
  const first = useQuery({ queryKey: ['home', 'flash-sale'], queryFn: () => discovery.flashSale(), refetchInterval: 60_000 });
  const chosen = useQuery({ queryKey: ['flash-sale', slotId], queryFn: () => discovery.flashSale(slotId), enabled: !!slotId });
  const board: FlashBoard | undefined = slotId ? chosen.data : first.data;
  const offset = useMemo(() => (first.data ? new Date(first.data.serverTime).getTime() - Date.now() : 0), [first.data]);
  const now = useNow(1000, offset);

  const [reminders, setReminders] = useState<Set<string>>(new Set());
  const loadReminders = useCallback(() => {
    void Notifications.getAllScheduledNotificationsAsync()
      .then((list) => setReminders(new Set(list.map((n) => n.identifier).filter((id) => id.startsWith('flash-')))))
      .catch(() => undefined);
  }, []);
  useFocusEffect(loadReminders);

  // A running slot that just ended: refresh the board
  const slot = board?.slot ?? null;
  const ended = !!slot && new Date(slot.endAt).getTime() <= now;
  const refetchBoard = slotId ? chosen.refetch : first.refetch;
  useEffect(() => {
    if (ended) void refetchBoard();
  }, [ended, refetchBoard]);

  if (!first.data) return first.isError ? <ErrorView error={first.error} onRetry={() => void first.refetch()} /> : <Loading />;
  const slots = [first.data.slot, ...first.data.upcoming].filter((x): x is FlashBoardSlot => !!x)
    .filter((x, i, all) => all.findIndex((y) => y.id === x.id) === i);
  const activeId = slotId ?? first.data.slot?.id;
  const running = !!slot && new Date(slot.startAt).getTime() <= now && now < new Date(slot.endAt).getTime();

  const toggleReminder = async (item: FlashBoardItem) => {
    if (!slot) return;
    const id = reminderId(slot, item);
    if (reminders.has(id)) {
      await Notifications.cancelScheduledNotificationAsync(id);
      loadReminders();
      return;
    }
    try {
      if (await scheduleReminder(slot, item)) {
        Alert.alert(t('discovery.flash.reminderSet'), t('discovery.flash.reminderSetBody', { time: clock(slot.startAt), date: formatDate(slot.startAt) }));
        loadReminders();
      }
    } catch {
      Alert.alert(t('discovery.flash.reminderFailed'), t('discovery.flash.tryAgain'));
    }
  };

  const renderItem = ({ item }: { item: FlashBoardItem }) => {
    const reminded = !!slot && reminders.has(reminderId(slot, item));
    return (
      <Pressable style={s.row} onPress={() => router.push(`/product/${item.productId}`)} accessibilityLabel={item.name} testID={`flash-item-${item.itemId}`}>
        <View>
          <Image source={item.imageUrl} style={s.img} contentFit="cover" cachePolicy="disk" recyclingKey={item.itemId} />
          {item.discountPercent > 0 && <Text style={s.off}>-{item.discountPercent}%</Text>}
        </View>
        <View style={{ flex: 1, gap: 4 }}>
          <Text numberOfLines={2} style={{ fontSize: 15, color: colors.text }}>{item.name}</Text>
          <View style={{ flexDirection: 'row', alignItems: 'baseline', gap: space.sm }}>
            <Text style={[ui.price, { fontSize: 18 }]}>{formatPrice(item.flashPrice)}</Text>
            {item.basePrice > item.flashPrice && <Text style={s.strike}>{formatPrice(item.basePrice)}</Text>}
          </View>
          <Text style={s.meta}>{t('discovery.flash.left', { count: formatNumber(Math.max(0, item.quota - item.sold)) })}{item.perUserLimit > 0 ? ` · ${t('discovery.flash.perUser', { count: item.perUserLimit })}` : ''}</Text>
          <View style={s.rowEnd}>
            {running ? <View style={{ flex: 1 }}><SoldBar percent={item.soldPercent} sold={item.sold} /></View> : <View style={{ flex: 1 }} />}
            {running ? (
              <Pressable style={s.buy} onPress={() => router.push(`/product/${item.productId}`)} accessibilityRole="button" testID={`flash-buy-${item.itemId}`}>
                <Text style={s.buyText}>{item.soldPercent >= 100 ? t('discovery.flash.view') : t('discovery.flash.buyNow')}</Text>
              </Pressable>
            ) : (
              <Pressable style={[s.remind, reminded && s.remindOn]} onPress={() => void toggleReminder(item)} accessibilityRole="button"
                accessibilityLabel={reminded ? t('discovery.flash.cancelReminderA11y', { name: item.name }) : t('discovery.flash.remindA11y', { name: item.name })} testID={`flash-remind-${item.itemId}`}>
                <Text style={{ color: reminded ? colors.muted : colors.primary, fontWeight: '600' }}>{reminded ? t('discovery.flash.cancelReminder') : t('discovery.flash.remind')}</Text>
              </Pressable>
            )}
          </View>
        </View>
      </Pressable>
    );
  };

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: t('discovery.flash.title') }} />
      {first.isError && <OfflineStrip />}
      {slots.length > 0 && (
        <ScrollView horizontal showsHorizontalScrollIndicator={false} style={s.tabs} contentContainerStyle={{ flexGrow: 1 }}>
          {slots.map((x) => {
            const on = x.id === activeId;
            const live = new Date(x.startAt).getTime() <= now && now < new Date(x.endAt).getTime();
            return (
              <Pressable key={x.id} onPress={() => setSlotId(x.id === first.data.slot?.id ? undefined : x.id)} style={[s.tab, on && s.tabOn]}
                accessibilityRole="tab" accessibilityState={{ selected: on }} testID={`flash-slot-${x.id}`}>
                <Text style={[s.tabTime, on && { color: '#fff' }]}>{clock(x.startAt)}</Text>
                <Text style={[s.tabLabel, on && { color: '#fff' }]}>{live ? t('discovery.flash.live') : t('discovery.flash.upcoming')}</Text>
              </Pressable>
            );
          })}
        </ScrollView>
      )}
      {slot && (
        <View style={s.timer}>
          <Text style={{ color: colors.text }}>{running ? t('discovery.flash.endsIn') : t('discovery.flash.startsAt', { date: formatDate(slot.startAt), time: clock(slot.startAt) })}</Text>
          <Text style={s.clock} testID="flash-countdown">{countdown(running ? slot.endAt : slot.startAt, now)}</Text>
        </View>
      )}
      {!board ? (chosen.isError ? <ErrorView error={chosen.error} onRetry={() => void chosen.refetch()} /> : <Loading />) : (
        <FlashList
          data={board.items}
          keyExtractor={(i) => i.itemId}
          renderItem={renderItem}
          ListEmptyComponent={<Empty text={slots.length ? t('discovery.flash.emptySlot') : t('discovery.flash.none')} />}
          refreshing={first.isRefetching || chosen.isRefetching}
          onRefresh={() => { void first.refetch(); if (slotId) void chosen.refetch(); }}
          contentContainerStyle={{ paddingVertical: space.sm }}
        />
      )}
    </View>
  );
}

const s = StyleSheet.create({
  tabs: { flexGrow: 0, backgroundColor: colors.surface },
  tab: { minWidth: 104, minHeight: 56, alignItems: 'center', justifyContent: 'center', paddingHorizontal: space.md },
  tabOn: { backgroundColor: colors.primary },
  tabTime: { fontSize: 17, fontWeight: '700', color: colors.text },
  tabLabel: { fontSize: 12, color: colors.muted },
  timer: { flexDirection: 'row', alignItems: 'center', justifyContent: 'center', gap: space.sm, padding: space.sm, backgroundColor: colors.primarySoft, flexWrap: 'wrap' },
  clock: { fontVariant: ['tabular-nums'], fontWeight: '700', color: '#fff', backgroundColor: colors.text, paddingHorizontal: 6, borderRadius: 3 },
  row: { flexDirection: 'row', gap: space.md, backgroundColor: colors.surface, padding: space.sm, marginBottom: space.sm },
  img: { width: 112, height: 112, borderRadius: 4, backgroundColor: colors.bg },
  off: { position: 'absolute', top: 0, right: 0, backgroundColor: '#F5A623', color: '#fff', fontSize: 12, fontWeight: '700', paddingHorizontal: 4 },
  strike: { color: colors.muted, textDecorationLine: 'line-through', fontSize: 12 },
  meta: { color: colors.muted, fontSize: 12 },
  rowEnd: { flexDirection: 'row', alignItems: 'center', gap: space.sm },
  barTrack: { height: 18, borderRadius: 9, backgroundColor: '#F7C6B8', overflow: 'hidden', justifyContent: 'center' },
  barFill: { position: 'absolute', left: 0, top: 0, bottom: 0, backgroundColor: colors.primary },
  barText: { color: '#fff', fontSize: 11, fontWeight: '700', textAlign: 'center' },
  buy: { backgroundColor: colors.primary, borderRadius: 4, minHeight: 48, paddingHorizontal: space.md, justifyContent: 'center' },
  buyText: { color: '#fff', fontWeight: '600' },
  remind: { borderWidth: 1, borderColor: colors.primary, borderRadius: 4, minHeight: 48, paddingHorizontal: space.md, justifyContent: 'center' },
  remindOn: { borderColor: colors.border },
});
