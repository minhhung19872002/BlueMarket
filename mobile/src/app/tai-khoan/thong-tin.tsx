import { useEffect, useState } from 'react';
import { ActivityIndicator, Alert, KeyboardAvoidingView, Platform, Pressable, ScrollView, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Stack } from 'expo-router';
import { Image } from '@/components/AppImage';
import * as ImagePicker from 'expo-image-picker';
import { ImageManipulator, SaveFormat } from 'expo-image-manipulator';
import Ionicons from '@expo/vector-icons/Ionicons';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { colors, space } from '@/lib/theme';
import { Button, ErrorView, Loading, styles as ui } from '@/components/ui';
import { passwordApi, profileApi, type Gender, type Me } from '@/features/account/api';
import { formatPhone } from '@/features/account/OtpInput';
import { FieldError, PasswordInput, f, useNewPassword, formError } from '@/features/account/forms';
import { useTranslation } from '@/i18n';

// label = key under common.profile.genders (translated at render time)
const GENDERS: { value: Gender; label: string }[] = [
  { value: 'Male', label: 'male' },
  { value: 'Female', label: 'female' },
  { value: 'Other', label: 'other' },
];

const MAX_AVATAR_BYTES = 300 * 1024;

/** yyyy-MM-dd → dd/MM/yyyy */
const toDisplay = (iso: string | null) => (iso ? iso.slice(0, 10).split('-').reverse().join('/') : '');

/** dd/MM/yyyy → yyyy-MM-dd; '' → null; undefined when not a real past date */
function toIso(text: string): string | null | undefined {
  const t = text.trim();
  if (!t) return null;
  const m = /^(\d{1,2})\/(\d{1,2})\/(\d{4})$/.exec(t);
  if (!m) return undefined;
  const [d, mo, y] = [Number(m[1]), Number(m[2]), Number(m[3])];
  const date = new Date(Date.UTC(y, mo - 1, d));
  if (date.getUTCMonth() !== mo - 1 || date.getUTCDate() !== d || y < 1900 || date.getTime() > Date.now()) return undefined;
  return `${y}-${String(mo).padStart(2, '0')}-${String(d).padStart(2, '0')}`;
}

/** Square crop from the picker → at most 512 px → JPEG, compressed until it fits in 300 KB */
async function shrink(uri: string, width: number): Promise<string> {
  const ctx = ImageManipulator.manipulate(uri);
  if (width > 512) ctx.resize({ width: 512 });
  const image = await ctx.renderAsync();
  let last = uri;
  for (const compress of [0.8, 0.65, 0.5, 0.35]) {
    const out = await image.saveAsync({ compress, format: SaveFormat.JPEG, base64: true });
    last = out.uri;
    if (!out.base64 || (out.base64.length * 3) / 4 <= MAX_AVATAR_BYTES) break;
  }
  return last;
}

// M11 / UC41: họ tên, ngày sinh, giới tính, ảnh đại diện, đổi mật khẩu. SĐT, email and the union are read-only here.
export default function Profile() {
  const queryClient = useQueryClient();
  const { t } = useTranslation();
  const me = useQuery({ queryKey: ['me'], queryFn: profileApi.me });
  const membership = useQuery({ queryKey: ['union-membership'], queryFn: profileApi.membership });

  if (me.isPending) return <><Stack.Screen options={{ title: t('common.profile.title') }} /><Loading /></>;
  if (me.isError) return <><Stack.Screen options={{ title: t('common.profile.title') }} /><ErrorView error={me.error} onRetry={() => void me.refetch()} /></>;
  return (
    <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined}>
      <Stack.Screen options={{ title: t('common.profile.title') }} />
      <ScrollView contentContainerStyle={{ paddingBottom: 48 }} keyboardShouldPersistTaps="handled">
        <AvatarBlock me={me.data} onChanged={() => void queryClient.invalidateQueries({ queryKey: ['me'] })} />
        <ProfileForm me={me.data} onSaved={() => void queryClient.invalidateQueries({ queryKey: ['me'] })} />
        <View style={s.section}>
          <Text style={[ui.title, s.heading]}>{t('common.profile.contact')}</Text>
          <ReadOnly label={t('common.account.phone')} value={formatPhone(me.data.phone) || t('common.profile.none')} />
          <ReadOnly label={t('common.profile.email')} value={me.data.email ?? t('common.profile.none')} />
          <ReadOnly label={t('common.profile.union')} value={membership.data?.unionPath ?? (membership.isPending ? '…' : t('common.profile.notChosen'))} />
          <Text style={s.hint}>{t('common.profile.contactHint')}</Text>
        </View>
        <ChangePassword />
      </ScrollView>
    </KeyboardAvoidingView>
  );
}

const ReadOnly = ({ label, value }: { label: string; value: string }) => (
  <View style={{ marginTop: space.md }}>
    <Text style={{ fontSize: 14, color: colors.muted }}>{label}</Text>
    <Text style={{ fontSize: 16, color: colors.text }}>{value}</Text>
  </View>
);

function AvatarBlock({ me, onChanged }: { me: Me; onChanged: () => void }) {
  const [busy, setBusy] = useState(false);
  const { t } = useTranslation();

  const pick = async (source: 'camera' | 'library') => {
    if (source === 'camera' && !(await ImagePicker.requestCameraPermissionsAsync()).granted) {
      Alert.alert(t('common.profile.cameraDeniedTitle'), t('common.profile.cameraDeniedText'));
      return;
    }
    const options: ImagePicker.ImagePickerOptions = { mediaTypes: ['images'], allowsEditing: true, aspect: [1, 1], quality: 1 };
    const r = source === 'camera' ? await ImagePicker.launchCameraAsync(options) : await ImagePicker.launchImageLibraryAsync(options);
    if (r.canceled || !r.assets[0]) return;
    setBusy(true);
    try {
      const uri = await shrink(r.assets[0].uri, r.assets[0].width);
      const asset = await profileApi.uploadAvatar(uri);
      await profileApi.setAvatar(asset.id);
      onChanged();
    } catch (e) {
      Alert.alert(t('common.profile.avatarFailed'), formError(e));
    } finally { setBusy(false); }
  };

  const choose = () => Alert.alert(t('common.profile.avatar'), undefined, [
    { text: t('common.profile.takePhoto'), onPress: () => void pick('camera') },
    { text: t('common.profile.fromLibrary'), onPress: () => void pick('library') },
    { text: t('common.actions.cancel'), style: 'cancel' },
  ]);

  return (
    <View style={s.avatarBox}>
      <Pressable onPress={choose} disabled={busy} accessibilityRole="button" accessibilityLabel={t('common.profile.changeAvatar')} testID="profile-avatar">
        {me.avatarUrl
          ? <Image source={{ uri: me.avatarUrl }} style={s.avatar} contentFit="cover" />
          : <View style={[s.avatar, s.avatarEmpty]}><Ionicons name="person" size={48} color="#fff" /></View>}
        <View style={s.camera}>{busy ? <ActivityIndicator color="#fff" size="small" /> : <Ionicons name="camera" size={18} color="#fff" />}</View>
      </Pressable>
      <Pressable onPress={choose} disabled={busy} style={f.link} accessibilityRole="button">
        <Text style={f.linkText}>{busy ? t('common.profile.uploading') : t('common.profile.changeAvatar')}</Text>
      </Pressable>
    </View>
  );
}

function ProfileForm({ me, onSaved }: { me: Me; onSaved: () => void }) {
  const [fullName, setFullName] = useState(me.fullName);
  const [gender, setGender] = useState<Gender | null>(me.gender);
  const [dob, setDob] = useState(toDisplay(me.dateOfBirth));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const { t } = useTranslation();
  useEffect(() => { setFullName(me.fullName); setGender(me.gender); setDob(toDisplay(me.dateOfBirth)); }, [me]);

  const iso = toIso(dob);
  const dirty = fullName.trim() !== me.fullName || gender !== me.gender || (iso ?? null) !== (me.dateOfBirth?.slice(0, 10) ?? null);
  const save = async () => {
    if (iso === undefined) return;
    setBusy(true); setError('');
    try {
      const r = await profileApi.update({ fullName: fullName.trim(), gender, dateOfBirth: iso });
      onSaved();
      Alert.alert(t('common.profile.title'), r.message || t('common.profile.saved'));
    } catch (e) { setError(formError(e)); } finally { setBusy(false); }
  };

  return (
    <View style={s.section}>
      <Text style={[ui.title, s.heading]}>{t('common.profile.section')}</Text>
      <Text style={[ui.label, f.label]}>{t('common.account.fullName')}</Text>
      <TextInput style={[ui.input, f.input]} value={fullName} onChangeText={setFullName} maxLength={100} testID="profile-name" />
      <Text style={[ui.label, f.label]}>{t('common.profile.dob')}</Text>
      <TextInput style={[ui.input, f.input]} value={dob} onChangeText={setDob} placeholder={t('common.profile.dobPlaceholder')} keyboardType="numbers-and-punctuation"
        maxLength={10} testID="profile-dob" />
      {iso === undefined && <FieldError text={t('common.profile.dobInvalid')} />}
      <Text style={[ui.label, f.label]}>{t('common.profile.gender')}</Text>
      <View style={{ flexDirection: 'row', gap: space.sm }}>
        {GENDERS.map((g) => {
          const on = gender === g.value;
          return (
            <Pressable key={g.value} onPress={() => setGender(g.value)} style={[s.chip, on && s.chipOn]} accessibilityRole="radio" accessibilityState={{ selected: on }}
              testID={`profile-gender-${g.value.toLowerCase()}`}>
              <Text style={{ fontSize: 16, color: on ? colors.primary : colors.text, fontWeight: on ? '700' : '400' }}>{t(`common.profile.genders.${g.label}`)}</Text>
            </Pressable>
          );
        })}
      </View>
      <FieldError text={error} />
      <Button title={t('common.profile.saveChanges')} disabled={!dirty || iso === undefined || fullName.trim().length === 0} loading={busy} onPress={() => void save()}
        style={{ marginTop: space.lg, minHeight: 48 }} testID="profile-save" />
    </View>
  );
}

function ChangePassword() {
  const [current, setCurrent] = useState('');
  const pw = useNewPassword();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const { t } = useTranslation();
  const submit = async () => {
    setBusy(true); setError('');
    try {
      const r = await passwordApi.change(current, pw.password);
      setCurrent(''); pw.reset();
      Alert.alert(t('common.profile.changePassword'), r.message || t('common.profile.passwordChanged'));
    } catch (e) { setError(formError(e)); } finally { setBusy(false); }
  };
  return (
    <View style={s.section}>
      <Text style={[ui.title, s.heading]}>{t('common.profile.changePassword')}</Text>
      <Text style={[ui.label, f.label]}>{t('common.profile.currentPassword')}</Text>
      <PasswordInput value={current} onChangeText={setCurrent} testID="profile-current-password" />
      {pw.fields('profile')}
      <FieldError text={error} />
      <Button title={t('common.profile.changePassword')} disabled={!current || !pw.valid} loading={busy} onPress={() => void submit()} style={{ marginTop: space.lg, minHeight: 48 }}
        testID="profile-change-password" />
    </View>
  );
}

const s = StyleSheet.create({
  section: { backgroundColor: colors.surface, padding: space.lg, marginTop: space.sm },
  heading: { fontSize: 17 },
  hint: { fontSize: 15, color: colors.muted, marginTop: space.md },
  avatarBox: { alignItems: 'center', backgroundColor: colors.surface, paddingTop: space.lg },
  avatar: { width: 96, height: 96, borderRadius: 48 },
  avatarEmpty: { backgroundColor: colors.primary, alignItems: 'center', justifyContent: 'center' },
  camera: { position: 'absolute', right: 0, bottom: 0, width: 32, height: 32, borderRadius: 16, backgroundColor: colors.primaryDark, alignItems: 'center', justifyContent: 'center' },
  chip: { minHeight: 48, minWidth: 72, paddingHorizontal: space.lg, borderWidth: 1, borderColor: colors.border, borderRadius: 24, alignItems: 'center', justifyContent: 'center' },
  chipOn: { borderColor: colors.primary, backgroundColor: colors.primarySoft },
});
