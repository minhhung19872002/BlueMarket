import { Alert, FlatList, Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack, router } from 'expo-router';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading } from '@/components/ui';
import { addressApi, type AddressDetail } from '@/features/account/api';
import { formatPhone } from '@/features/account/OtpInput';
import { formError } from '@/features/account/forms';
import { useTranslation } from '@/i18n';

// Keys under common.address.types
const ADDRESS_TYPE_KEY: Record<AddressDetail['type'], string> = { Home: 'home', Office: 'office', Union: 'union' };

// M60 / UC42: sổ địa chỉ — xem, thêm, sửa, xoá, đặt mặc định
export default function AddressBook() {
  const queryClient = useQueryClient();
  const { t } = useTranslation();
  const list = useQuery({ queryKey: ['address-book'], queryFn: addressApi.list });
  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: ['address-book'] });
    // Checkout keeps its own copy of the addresses
    void queryClient.invalidateQueries({ queryKey: ['addresses'] });
  };
  const setDefault = useMutation({ mutationFn: addressApi.setDefault, onSuccess: refresh, onError: (e) => Alert.alert(t('common.address.title'), formError(e)) });
  const remove = useMutation({ mutationFn: addressApi.remove, onSuccess: refresh, onError: (e) => Alert.alert(t('common.address.deleteFailed'), formError(e)) });

  const confirmRemove = (a: AddressDetail) => Alert.alert(t('common.address.deleteConfirm'), `${a.receiverName} — ${a.street}, ${a.wardName}, ${a.provinceName}`, [
    { text: t('common.actions.no'), style: 'cancel' },
    { text: t('common.actions.delete'), style: 'destructive', onPress: () => remove.mutate(a.id) },
  ]);

  const add = <Button title={t('common.address.addNew')} onPress={() => router.push('/so-dia-chi/sua')} style={{ margin: space.lg, minHeight: 48 }} testID="address-add" />;

  return (
    <View style={{ flex: 1 }}>
      <Stack.Screen options={{ title: t('common.address.title') }} />
      {list.isPending ? <Loading /> : list.isError ? <ErrorView error={list.error} onRetry={() => void list.refetch()} /> : (
        <FlatList
          data={list.data}
          keyExtractor={(a) => a.id}
          onRefresh={() => void list.refetch()}
          refreshing={list.isRefetching}
          ListEmptyComponent={<Empty text={t('common.address.empty')} />}
          ListFooterComponent={add}
          renderItem={({ item: a }) => (
            <View style={s.card} testID={`address-${a.id}`}>
              <View style={{ flexDirection: 'row', alignItems: 'center', gap: space.sm, flexWrap: 'wrap' }}>
                <Text style={s.name}>{a.receiverName}</Text>
                <Text style={s.phone}>{formatPhone(a.phone)}</Text>
              </View>
              <Text style={s.text}>{a.street}</Text>
              <Text style={s.text}>{[a.wardName, a.provinceName].filter(Boolean).join(', ')}</Text>
              <View style={{ flexDirection: 'row', gap: space.sm, marginTop: space.xs, flexWrap: 'wrap' }}>
                {a.isDefault && <Text style={[s.badge, s.badgeMain]}>{t('common.address.default')}</Text>}
                <Text style={s.badge}>{ADDRESS_TYPE_KEY[a.type] ? t(`common.address.types.${ADDRESS_TYPE_KEY[a.type]}`) : a.type}</Text>
              </View>
              {a.needsUpdate && (
                <Text style={s.warn}>
                  <Ionicons name="alert-circle-outline" size={16} color={colors.warning} /> {t('common.address.needsUpdate')}
                </Text>
              )}
              <View style={s.actions}>
                <Pressable style={s.action} onPress={() => router.push({ pathname: '/so-dia-chi/sua', params: { id: a.id } })} accessibilityRole="button" testID={`address-edit-${a.id}`}>
                  <Text style={s.actionText}>{t('common.actions.edit')}</Text>
                </Pressable>
                {!a.isDefault && (
                  <Pressable style={s.action} onPress={() => setDefault.mutate(a.id)} disabled={setDefault.isPending} accessibilityRole="button" testID={`address-default-${a.id}`}>
                    <Text style={s.actionText}>{t('common.address.setDefault')}</Text>
                  </Pressable>
                )}
                <Pressable style={s.action} onPress={() => confirmRemove(a)} disabled={remove.isPending} accessibilityRole="button" testID={`address-delete-${a.id}`}>
                  <Text style={[s.actionText, { color: colors.muted }]}>{t('common.actions.delete')}</Text>
                </Pressable>
              </View>
            </View>
          )}
        />
      )}
    </View>
  );
}

const s = StyleSheet.create({
  card: { backgroundColor: colors.surface, padding: space.lg, marginTop: space.sm },
  name: { fontSize: 16, fontWeight: '700', color: colors.text },
  phone: { fontSize: 16, color: colors.muted },
  text: { fontSize: 16, color: colors.text, marginTop: 2 },
  badge: { fontSize: 13, color: colors.muted, borderWidth: 1, borderColor: colors.border, borderRadius: 4, paddingHorizontal: space.sm, paddingVertical: 2 },
  badgeMain: { color: colors.primary, borderColor: colors.primary },
  warn: { fontSize: 15, color: colors.warning, marginTop: space.sm },
  actions: { flexDirection: 'row', gap: space.sm, marginTop: space.sm, flexWrap: 'wrap' },
  action: { minHeight: 48, justifyContent: 'center', paddingHorizontal: space.sm },
  actionText: { fontSize: 16, color: colors.primary, fontWeight: '600' },
});
