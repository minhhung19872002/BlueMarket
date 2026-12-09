import { useState } from 'react';
import { Alert, Linking, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import * as ImagePicker from 'expo-image-picker';
import { ImageManipulator, SaveFormat } from 'expo-image-manipulator';
import { useMutation } from '@tanstack/react-query';
import { catalog } from '@/lib/endpoints';
import { colors, space } from '@/lib/theme';
import { ProductGrid } from '@/components/ProductGrid';
import { Button, Empty, ErrorView, Loading, styles as ui } from '@/components/ui';
import { t as translate, useTranslation } from '@/i18n';

const LONG_SIDE = 1024;

type Source = 'camera' | 'library';

/** Why the permission is needed, in the current language */
const why = (source: Source) => ({
  title: translate(`discovery.imageSearch.${source}.title`),
  body: translate(`discovery.imageSearch.${source}.body`),
});

/** Asks only when needed, after saying in plain words why; a refused permission points to the phone's settings */
async function askPermission(source: Source): Promise<boolean> {
  const current = source === 'camera' ? await ImagePicker.getCameraPermissionsAsync() : await ImagePicker.getMediaLibraryPermissionsAsync();
  if (current.granted) return true;
  const { title, body } = why(source);
  if (!current.canAskAgain) {
    Alert.alert(title, `${body}\n\n${translate('discovery.imageSearch.permissionOff')}`, [
      { text: translate('discovery.imageSearch.later'), style: 'cancel' },
      { text: translate('discovery.imageSearch.openSettings'), onPress: () => void Linking.openSettings() },
    ]);
    return false;
  }
  const agreed = await new Promise<boolean>((resolve) =>
    Alert.alert(title, body, [
      { text: translate('discovery.imageSearch.later'), style: 'cancel', onPress: () => resolve(false) },
      { text: translate('discovery.imageSearch.agree'), onPress: () => resolve(true) },
    ], { cancelable: true, onDismiss: () => resolve(false) }));
  if (!agreed) return false;
  const r = source === 'camera' ? await ImagePicker.requestCameraPermissionsAsync() : await ImagePicker.requestMediaLibraryPermissionsAsync();
  return r.granted;
}

/** Long side at most 1024 px, JPEG 80% — light on 3G (SPEC_MOBILE M25) */
async function compress(asset: ImagePicker.ImagePickerAsset): Promise<string> {
  const context = ImageManipulator.manipulate(asset.uri);
  if (Math.max(asset.width, asset.height) > LONG_SIDE) {
    context.resize(asset.width >= asset.height ? { width: LONG_SIDE } : { height: LONG_SIDE });
  }
  const image = await context.renderAsync();
  const saved = await image.saveAsync({ compress: 0.8, format: SaveFormat.JPEG });
  return saved.uri;
}

// M25 / UC29 tìm kiếm theo ảnh: take or pick a photo → crop the object (system editor) → compress → similar products
export default function ImageSearch() {
  const { t } = useTranslation();
  const [photo, setPhoto] = useState<string | null>(null);
  const [preparing, setPreparing] = useState(false);
  const search = useMutation({ mutationFn: (uri: string) => catalog.searchByImage(uri, 'image/jpeg') });

  const pick = async (source: Source) => {
    if (!(await askPermission(source))) return;
    // allowsEditing opens the system crop so the buyer frames just the product
    const options: ImagePicker.ImagePickerOptions = { mediaTypes: ['images'], quality: 1, allowsEditing: true };
    const result = source === 'camera' ? await ImagePicker.launchCameraAsync(options) : await ImagePicker.launchImageLibraryAsync(options);
    if (result.canceled || !result.assets[0]) return;
    setPreparing(true);
    try {
      const uri = await compress(result.assets[0]);
      setPhoto(uri);
      search.mutate(uri);
    } catch {
      Alert.alert(t('discovery.imageSearch.processFailed'), t('discovery.imageSearch.tryOther'));
    } finally {
      setPreparing(false);
    }
  };

  const header = (
    <View style={s.head}>
      {photo ? (
        <View style={{ alignItems: 'center', marginBottom: space.md }}>
          <Text style={[ui.muted, { marginBottom: space.sm }]}>{t('discovery.imageSearch.yourPhoto')}</Text>
          <Image source={photo} style={s.preview} contentFit="contain" accessibilityLabel={t('discovery.imageSearch.photoA11y')} testID="image-search-photo" />
        </View>
      ) : (
        <Text style={[s.intro, { marginBottom: space.md }]}>
          {t('discovery.imageSearch.intro')}
        </Text>
      )}
      <View style={s.actions}>
        <Button title={photo ? t('discovery.imageSearch.takeAnother') : t('discovery.imageSearch.take')} onPress={() => void pick('camera')} style={s.btn} disabled={preparing || search.isPending}
          testID="image-search-camera" />
        <Button title={t('discovery.imageSearch.pickLibrary')} variant="outline" onPress={() => void pick('library')} style={s.btn} disabled={preparing || search.isPending}
          testID="image-search-library" />
      </View>
      {search.isSuccess && <Text style={[ui.title, { marginTop: space.lg }]}>{t('discovery.imageSearch.similar')}</Text>}
    </View>
  );

  if (preparing || search.isPending) return <View style={{ flex: 1 }}>{header}<Loading /></View>;
  if (search.isError) {
    return <View style={{ flex: 1 }}>{header}<ErrorView error={search.error} onRetry={photo ? () => search.mutate(photo) : undefined} /></View>;
  }
  return (
    <ProductGrid
      products={search.data ?? []}
      header={header}
      empty={search.isSuccess ? <Empty text={t('discovery.imageSearch.empty')} /> : null}
    />
  );
}

const s = StyleSheet.create({
  head: { backgroundColor: colors.surface, padding: space.lg, marginBottom: space.sm },
  intro: { color: colors.text, fontSize: 16, lineHeight: 22, textAlign: 'center' },
  preview: { width: 180, height: 180, borderRadius: 4, backgroundColor: colors.bg },
  actions: { flexDirection: 'row', gap: space.md },
  btn: { flex: 1, minHeight: 48 },
});
