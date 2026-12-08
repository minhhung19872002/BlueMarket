import { useState } from 'react';
import { StyleSheet, Text, View } from 'react-native';
import { Image } from 'expo-image';
import * as ImagePicker from 'expo-image-picker';
import { useMutation } from '@tanstack/react-query';
import { catalog } from '@/lib/endpoints';
import { colors, space } from '@/lib/theme';
import { ProductGrid } from '@/components/ProductGrid';
import { Button, Empty, ErrorView, Loading, styles as ui } from '@/components/ui';

// UC29 tìm kiếm theo ảnh: take or pick a photo (resized and compressed on the phone, light on 3G) → similar products
export default function ImageSearch() {
  const [photo, setPhoto] = useState<string | null>(null);
  const search = useMutation({ mutationFn: (a: { uri: string; type: string }) => catalog.searchByImage(a.uri, a.type) });

  const pick = async (camera: boolean) => {
    const permission = camera ? await ImagePicker.requestCameraPermissionsAsync() : await ImagePicker.requestMediaLibraryPermissionsAsync();
    if (!permission.granted) return;
    const options: ImagePicker.ImagePickerOptions = { mediaTypes: ['images'], quality: 0.6, allowsEditing: true, aspect: [1, 1] };
    const result = camera ? await ImagePicker.launchCameraAsync(options) : await ImagePicker.launchImageLibraryAsync(options);
    if (result.canceled || !result.assets[0]) return;
    const asset = result.assets[0];
    setPhoto(asset.uri);
    search.mutate({ uri: asset.uri, type: asset.mimeType === 'image/png' ? 'image/png' : 'image/jpeg' });
  };

  const header = (
    <View style={s.head}>
      {photo ? <Image source={photo} style={s.preview} /> : <Text style={[ui.muted, { marginBottom: space.md }]}>Chụp hoặc chọn ảnh sản phẩm để tìm các sản phẩm có hình ảnh tương tự trên sàn.</Text>}
      <View style={s.actions}>
        <Button title="Chụp ảnh" onPress={() => void pick(true)} style={{ flex: 1 }} testID="image-search-camera" />
        <Button title="Chọn từ thư viện" variant="outline" onPress={() => void pick(false)} style={{ flex: 1 }} />
      </View>
      {search.isSuccess && <Text style={[ui.title, { marginTop: space.lg }]}>Sản phẩm tương tự</Text>}
    </View>
  );

  if (search.isPending) return <View style={{ flex: 1 }}>{header}<Loading /></View>;
  if (search.isError) return <View style={{ flex: 1 }}>{header}<ErrorView error={search.error} /></View>;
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
  preview: { width: 140, height: 140, borderRadius: 4, alignSelf: 'center', marginBottom: space.md },
  actions: { flexDirection: 'row', gap: space.md },
});
