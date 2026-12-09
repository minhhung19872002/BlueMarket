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

const LONG_SIDE = 1024;

type Source = 'camera' | 'library';

const WHY: Record<Source, { title: string; body: string }> = {
  camera: {
    title: 'Cho phép dùng máy ảnh',
    body: 'Ứng dụng cần dùng máy ảnh để bạn chụp sản phẩm muốn tìm. Ảnh chỉ dùng để tìm sản phẩm giống, không lưu lại.',
  },
  library: {
    title: 'Cho phép chọn ảnh',
    body: 'Ứng dụng cần xem thư viện ảnh để bạn chọn ảnh sản phẩm muốn tìm. Chỉ ảnh bạn chọn được gửi đi.',
  },
};

/** Asks only when needed, after saying in plain words why; a refused permission points to the phone's settings */
async function askPermission(source: Source): Promise<boolean> {
  const current = source === 'camera' ? await ImagePicker.getCameraPermissionsAsync() : await ImagePicker.getMediaLibraryPermissionsAsync();
  if (current.granted) return true;
  if (!current.canAskAgain) {
    Alert.alert(WHY[source].title, `${WHY[source].body}\n\nBạn đã tắt quyền này. Vui lòng bật lại trong Cài đặt của điện thoại.`, [
      { text: 'Để sau', style: 'cancel' },
      { text: 'Mở Cài đặt', onPress: () => void Linking.openSettings() },
    ]);
    return false;
  }
  const agreed = await new Promise<boolean>((resolve) =>
    Alert.alert(WHY[source].title, WHY[source].body, [
      { text: 'Để sau', style: 'cancel', onPress: () => resolve(false) },
      { text: 'Đồng ý', onPress: () => resolve(true) },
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
      Alert.alert('Không xử lý được ảnh', 'Vui lòng thử lại với ảnh khác.');
    } finally {
      setPreparing(false);
    }
  };

  const header = (
    <View style={s.head}>
      {photo ? (
        <View style={{ alignItems: 'center', marginBottom: space.md }}>
          <Text style={[ui.muted, { marginBottom: space.sm }]}>Ảnh bạn đã gửi</Text>
          <Image source={photo} style={s.preview} contentFit="contain" accessibilityLabel="Ảnh đã gửi để tìm" testID="image-search-photo" />
        </View>
      ) : (
        <Text style={[s.intro, { marginBottom: space.md }]}>
          Chụp hoặc chọn ảnh sản phẩm, khoanh vùng đúng sản phẩm, ứng dụng sẽ tìm các sản phẩm có hình ảnh giống trên sàn.
        </Text>
      )}
      <View style={s.actions}>
        <Button title={photo ? 'Chụp ảnh khác' : 'Chụp ảnh'} onPress={() => void pick('camera')} style={s.btn} disabled={preparing || search.isPending}
          testID="image-search-camera" />
        <Button title="Chọn từ thư viện" variant="outline" onPress={() => void pick('library')} style={s.btn} disabled={preparing || search.isPending}
          testID="image-search-library" />
      </View>
      {search.isSuccess && <Text style={[ui.title, { marginTop: space.lg }]}>Sản phẩm tương tự</Text>}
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
      empty={search.isSuccess ? <Empty text="Chưa thấy sản phẩm giống ảnh này. Hãy thử ảnh rõ hơn, chụp chính diện sản phẩm." /> : null}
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
