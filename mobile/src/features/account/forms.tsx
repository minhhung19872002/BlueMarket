import { useEffect, useState, type ReactNode } from 'react';
import { Alert, FlatList, Modal, Pressable, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { SafeAreaView } from 'react-native-safe-area-context';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useQuery } from '@tanstack/react-query';
import { ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { ApiError } from '@/lib/api';
import { passwordChecks, useAppConfig } from '@/lib/appConfig';
import { colors, space } from '@/lib/theme';
import { biometricAvailable } from '@/lib/auth';
import { session } from '@/lib/session';
import { directoryApi, type UnionOrganization } from './api';
import { t as translate, useTranslation } from '@/i18n';

// Form pieces shared by the account screens (M05, M06, M08, M11, M60): plain state, no form library.

/** Password input with a show / hide eye button */
export function PasswordInput({ value, onChangeText, testID, placeholder, newPassword }: {
  value: string; onChangeText: (v: string) => void; testID?: string; placeholder?: string; newPassword?: boolean;
}) {
  const [shown, setShown] = useState(false);
  const { t } = useTranslation();
  return (
    <View style={{ justifyContent: 'center' }}>
      <TextInput style={[ui.input, f.input, { paddingRight: 52 }]} value={value} onChangeText={onChangeText} secureTextEntry={!shown}
        autoCapitalize="none" autoCorrect={false} autoComplete={newPassword ? 'new-password' : 'password'}
        textContentType={newPassword ? 'newPassword' : 'password'} placeholder={placeholder} testID={testID} />
      <Pressable onPress={() => setShown(!shown)} style={f.eye} accessibilityRole="button"
        accessibilityLabel={shown ? t('common.forms.hidePassword') : t('common.forms.showPassword')} hitSlop={4}
        testID={testID ? `${testID}-eye` : undefined}>
        <Ionicons name={shown ? 'eye-off-outline' : 'eye-outline'} size={22} color={colors.muted} />
      </Pressable>
    </View>
  );
}

/** New password + confirmation, with the server's rules ticked green as they are met. Returns whether both are valid. */
export function useNewPassword() {
  const { data: config } = useAppConfig();
  const { t } = useTranslation();
  const [password, setPassword] = useState('');
  const [again, setAgain] = useState('');
  const checks = passwordChecks(config?.passwordRules, password);
  const valid = checks.every((c) => c.ok) && password === again;
  const fields = (prefix: string, label = t('common.forms.newPassword')) => (
    <>
      <Text style={[ui.label, f.label]}>{label}</Text>
      <PasswordInput value={password} onChangeText={setPassword} testID={`${prefix}-password`} newPassword />
      {checks.map((c) => (
        <Text key={c.label} style={{ color: c.ok ? colors.success : colors.muted, marginTop: 2, fontSize: 15 }}>{c.ok ? '✓' : '•'} {c.label}</Text>
      ))}
      <Text style={[ui.label, f.label]}>{t('common.forms.passwordAgain')}</Text>
      <PasswordInput value={again} onChangeText={setAgain} testID={`${prefix}-password-again`} newPassword />
      {again.length > 0 && again !== password && <Text style={f.error}>{t('common.forms.passwordMismatch')}</Text>}
    </>
  );
  return { password, valid, fields, reset: () => { setPassword(''); setAgain(''); } };
}

export function Checkbox({ checked, onChange, label, testID }: { checked: boolean; onChange: (v: boolean) => void; label: string; testID?: string }) {
  return (
    <Pressable onPress={() => onChange(!checked)} style={f.check} accessibilityRole="checkbox" accessibilityState={{ checked }} testID={testID}>
      <Ionicons name={checked ? 'checkbox' : 'square-outline'} size={24} color={colors.primary} />
      <Text style={{ flex: 1, fontSize: 16, color: colors.text }}>{label}</Text>
    </Pressable>
  );
}

export const FieldError = ({ text }: { text?: string | null }) => (text ? <Text style={f.error}>{text}</Text> : null);

/** A field that opens a picker: shows the chosen label or the placeholder */
export function PickerField({ label, value, placeholder, onPress, disabled, testID }: {
  label: string; value: string | null | undefined; placeholder: string; onPress: () => void; disabled?: boolean; testID?: string;
}) {
  return (
    <>
      <Text style={[ui.label, f.label]}>{label}</Text>
      <Pressable onPress={onPress} disabled={disabled} style={[ui.input, f.input, f.picker, disabled && { opacity: 0.5 }]} accessibilityRole="button"
        accessibilityLabel={`${label}: ${value ?? placeholder}`} testID={testID}>
        <Text style={{ flex: 1, fontSize: 16, color: value ? colors.text : colors.muted }} numberOfLines={2}>{value ?? placeholder}</Text>
        <Ionicons name="chevron-down" size={20} color={colors.muted} />
      </Pressable>
    </>
  );
}

export interface Choice { key: string; label: string; sub?: string | null; more?: boolean }

/** Full-screen list with a search box; `more` rows show a chevron (the caller drills in on pick) */
export function ChoiceModal({ visible, title, items, loading, error, onRetry, onPick, onClose, search, onSearch, searchPlaceholder, header, testID }: {
  visible: boolean; title: string; items: Choice[]; loading?: boolean; error?: unknown; onRetry?: () => void;
  onPick: (item: Choice) => void; onClose: () => void;
  /** Controlled search text; without onSearch the list is filtered locally (accent-insensitive) */
  search?: string; onSearch?: (q: string) => void; searchPlaceholder?: string; header?: ReactNode; testID?: string;
}) {
  const [local, setLocal] = useState('');
  const { t } = useTranslation();
  useEffect(() => { if (!visible) setLocal(''); }, [visible]);
  const q = onSearch ? (search ?? '') : local;
  const shown = onSearch || !q.trim() ? items : items.filter((i) => fold(i.label).includes(fold(q)));
  return (
    <Modal visible={visible} animationType="slide" onRequestClose={onClose}>
      <SafeAreaView style={{ flex: 1, backgroundColor: colors.surface }} testID={testID}>
        <View style={f.modalHead}>
          <Text style={[ui.title, { flex: 1, fontSize: 18 }]}>{title}</Text>
          <Pressable onPress={onClose} style={f.iconBtn} accessibilityRole="button" accessibilityLabel={t('common.actions.close')}>
            <Ionicons name="close" size={26} color={colors.text} />
          </Pressable>
        </View>
        <View style={{ paddingHorizontal: space.lg, paddingBottom: space.sm }}>
          <TextInput style={[ui.input, f.input]} value={q} onChangeText={onSearch ?? setLocal} placeholder={searchPlaceholder ?? t('common.actions.search')}
            autoCorrect={false} clearButtonMode="while-editing" testID={testID ? `${testID}-search` : undefined} />
        </View>
        {header}
        {loading ? <Loading /> : error ? <ErrorView error={error} onRetry={onRetry} /> : (
          <FlatList
            data={shown}
            keyExtractor={(i) => i.key}
            keyboardShouldPersistTaps="handled"
            ListEmptyComponent={<Text style={[ui.muted, { padding: space.xl, fontSize: 16 }]}>{t('common.errors.noResults')}</Text>}
            renderItem={({ item, index }) => (
              <Pressable onPress={() => onPick(item)} style={({ pressed }) => [f.row, pressed && { backgroundColor: colors.primarySoft }]} accessibilityRole="button"
                testID={testID ? `${testID}-item-${index}` : undefined}>
                <View style={{ flex: 1 }}>
                  <Text style={{ fontSize: 16, color: colors.text }}>{item.label}</Text>
                  {!!item.sub && <Text style={{ fontSize: 14, color: colors.muted }}>{item.sub}</Text>}
                </View>
                {item.more && <Ionicons name="chevron-forward" size={20} color={colors.muted} />}
              </Pressable>
            )}
          />
        )}
      </SafeAreaView>
    </Modal>
  );
}

/** Lower case without Vietnamese accents, for local search */
export const fold = (s: string) => s.normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'd').toLowerCase();

export interface DivisionValue { provinceCode: string | null; provinceName: string | null; wardCode: string | null; wardName: string | null }

/** Tỉnh / thành phố → xã / phường (the two-level list in force since 2025-07-01) */
export function DivisionFields({ value, onChange, testID = 'division' }: { value: DivisionValue; onChange: (v: DivisionValue) => void; testID?: string }) {
  const [open, setOpen] = useState<'province' | 'ward' | null>(null);
  const { t } = useTranslation();
  const provinces = useQuery({ queryKey: ['admin-divisions', null], queryFn: () => directoryApi.divisions(), staleTime: 24 * 3600_000, enabled: open === 'province' || !!value.provinceCode });
  const wards = useQuery({ queryKey: ['admin-divisions', value.provinceCode], queryFn: () => directoryApi.divisions(value.provinceCode), staleTime: 24 * 3600_000, enabled: !!value.provinceCode && open === 'ward' });
  const list = open === 'ward' ? wards : provinces;
  return (
    <>
      <PickerField label={t('common.forms.province')} value={value.provinceName} placeholder={t('common.forms.chooseProvince')} onPress={() => setOpen('province')} testID={`${testID}-province`} />
      <PickerField label={t('common.forms.ward')} value={value.wardName} placeholder={value.provinceCode ? t('common.forms.chooseWard') : t('common.forms.provinceFirst')}
        disabled={!value.provinceCode} onPress={() => setOpen('ward')} testID={`${testID}-ward`} />
      <ChoiceModal
        visible={open !== null}
        title={open === 'ward' ? t('common.forms.chooseWard') : t('common.forms.chooseProvince')}
        items={(list.data ?? []).map((d) => ({ key: d.code, label: d.name }))}
        loading={list.isPending && list.fetchStatus !== 'idle'}
        error={list.error}
        onRetry={() => void list.refetch()}
        onClose={() => setOpen(null)}
        testID={`${testID}-modal`}
        onPick={(item) => {
          if (open === 'province') {
            if (item.key !== value.provinceCode) onChange({ provinceCode: item.key, provinceName: item.label, wardCode: null, wardName: null });
            setOpen('ward');
          } else {
            onChange({ ...value, wardCode: item.key, wardName: item.label });
            setOpen(null);
          }
        }}
      />
    </>
  );
}

// Keys under common.forms.unionLevels
const LEVEL_KEY: Record<UnionOrganization['level'], string> = {
  Confederation: 'confederation',
  Provincial: 'provincial',
  Grassroots: 'grassroots',
};

/** Công đoàn cơ sở: browse the tree (TLĐ → tỉnh / ngành → cơ sở) or search by name / code */
export function UnionPicker({ value, provinceCode, onChange, testID = 'union' }: {
  value: { id: string; name: string } | null; provinceCode: string | null; onChange: (v: { id: string; name: string } | null) => void; testID?: string;
}) {
  const [open, setOpen] = useState(false);
  const { t } = useTranslation();
  const [path, setPath] = useState<UnionOrganization[]>([]);
  const [q, setQ] = useState('');
  const [debounced, setDebounced] = useState('');
  useEffect(() => {
    const t = setTimeout(() => setDebounced(q.trim()), 350);
    return () => clearTimeout(t);
  }, [q]);
  const searching = debounced.length >= 2;
  const parent = path.length ? path[path.length - 1] : null;
  const list = useQuery({
    queryKey: ['union-organizations', searching ? debounced : null, searching ? null : parent?.id ?? null, provinceCode],
    queryFn: () => directoryApi.unions(searching ? { q: debounced, provinceCode } : { parentId: parent?.id ?? null }),
    enabled: open,
    staleTime: 600_000,
  });
  const close = () => { setOpen(false); setQ(''); setPath([]); };
  const pick = (u: UnionOrganization) => { onChange({ id: u.id, name: u.name }); close(); };

  return (
    <>
      <PickerField label={t('common.forms.unionField')} value={value?.name} placeholder={t('common.forms.unionPlaceholder')} onPress={() => setOpen(true)} testID={`${testID}-field`} />
      {value && (
        <Pressable onPress={() => onChange(null)} style={f.link} accessibilityRole="button"><Text style={f.linkText}>{t('common.forms.unionClear')}</Text></Pressable>
      )}
      <ChoiceModal
        visible={open}
        title={t('common.forms.unionTitle')}
        search={q}
        onSearch={setQ}
        searchPlaceholder={t('common.forms.unionSearch')}
        items={(list.data ?? []).map((u) => ({ key: u.id, label: u.name, sub: `${LEVEL_KEY[u.level] ? t(`common.forms.unionLevels.${LEVEL_KEY[u.level]}`) : u.level} · ${u.code}`, more: !searching && u.hasChildren }))}
        loading={list.isPending}
        error={list.error}
        onRetry={() => void list.refetch()}
        onClose={close}
        testID={`${testID}-modal`}
        header={!searching && parent ? (
          <View style={{ paddingHorizontal: space.lg, paddingBottom: space.sm, gap: space.sm }}>
            <Pressable onPress={() => setPath(path.slice(0, -1))} style={f.link} accessibilityRole="button">
              <Text style={f.linkText}>{t('common.forms.backTo', { name: path.length > 1 ? path[path.length - 2].name : t('common.forms.topList') })}</Text>
            </Pressable>
            <Pressable onPress={() => pick(parent)} style={[ui.btn, ui.btnOutline, { minHeight: 48 }]} accessibilityRole="button">
              <Text style={{ color: colors.primary, fontSize: 16, fontWeight: '600' }} numberOfLines={2}>{t('common.forms.pick', { name: parent.name })}</Text>
            </Pressable>
          </View>
        ) : null}
        onPick={(item) => {
          const u = list.data?.find((x) => x.id === item.key);
          if (!u) return;
          if (!searching && u.hasChildren) setPath([...path, u]);
          else pick(u);
        }}
      />
    </>
  );
}

export const f = StyleSheet.create({
  input: { minHeight: 48, fontSize: 16 },
  label: { fontSize: 16 },
  eye: { position: 'absolute', right: 0, width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  check: { flexDirection: 'row', alignItems: 'center', gap: space.sm, minHeight: 48, marginTop: space.sm },
  error: { color: colors.primary, marginTop: space.xs, fontSize: 15 },
  picker: { flexDirection: 'row', alignItems: 'center', gap: space.sm },
  modalHead: { flexDirection: 'row', alignItems: 'center', paddingLeft: space.lg, paddingRight: space.xs, minHeight: 56 },
  iconBtn: { width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  row: { flexDirection: 'row', alignItems: 'center', minHeight: 56, paddingHorizontal: space.lg, paddingVertical: space.sm, borderBottomWidth: 1, borderBottomColor: colors.border },
  link: { minHeight: 48, justifyContent: 'center', alignSelf: 'flex-start' },
  linkText: { color: colors.primary, fontSize: 16 },
  banner: { backgroundColor: colors.primarySoft, padding: space.md, borderRadius: 6, marginBottom: space.md },
});

/** M10: after a first sign-in on this phone, offer Face ID / vân tay for the next ones */
export async function offerBiometric() {
  if (!(await biometricAvailable()) || (await session.biometricEnabled())) return;
  Alert.alert(translate('common.forms.biometricTitle'), translate('common.forms.biometricText'), [
    { text: translate('common.actions.later'), style: 'cancel' },
    { text: translate('common.actions.enable'), onPress: () => void session.setBiometric(true) },
  ]);
}

/** The server's own words: field messages of a 400 ("Mật khẩu không đúng.") rather than "Dữ liệu gửi lên chưa hợp lệ." */
export function formError(e: unknown): string {
  if (e instanceof ApiError && e.fieldErrors.length > 0) return [...new Set(e.fieldErrors.map((x) => x.message))].join('\n');
  return errorMessage(e);
}
