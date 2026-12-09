import { Alert, Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import * as ImagePicker from 'expo-image-picker';
import Ionicons from '@expo/vector-icons/Ionicons';
import { colors, space } from '@/lib/theme';
import type { PickedMedia } from './api';

// Photos / videos for a review or a return request (M53, M54): picked from the library or the camera, shown as thumbnails
export function MediaPicker({ value, onChange, max, testID }: { value: PickedMedia[]; onChange: (v: PickedMedia[]) => void; max: number; testID?: string }) {
  const toPicked = (a: ImagePicker.ImagePickerAsset): PickedMedia => ({
    uri: a.uri,
    type: a.type === 'video' ? 'video' : 'image',
    mimeType: a.mimeType ?? (a.type === 'video' ? 'video/mp4' : 'image/jpeg'),
    width: a.width,
  });

  const pick = async (camera: boolean) => {
    const permission = camera ? await ImagePicker.requestCameraPermissionsAsync() : await ImagePicker.requestMediaLibraryPermissionsAsync();
    if (!permission.granted) {
      Alert.alert('Chưa có quyền', camera ? 'Vui lòng cho phép ứng dụng dùng máy ảnh trong Cài đặt.' : 'Vui lòng cho phép ứng dụng xem ảnh trong Cài đặt.');
      return;
    }
    const left = max - value.length;
    const result = camera
      ? await ImagePicker.launchCameraAsync({ mediaTypes: ['images'], quality: 0.8 })
      : await ImagePicker.launchImageLibraryAsync({ mediaTypes: ['images', 'videos'], allowsMultipleSelection: true, selectionLimit: left, quality: 0.8, videoMaxDuration: 30 });
    if (result.canceled) return;
    onChange([...value, ...result.assets.slice(0, left).map(toPicked)]);
  };

  const add = () => Alert.alert('Thêm ảnh / video', undefined, [
    { text: 'Chụp ảnh', onPress: () => void pick(true) },
    { text: 'Chọn từ thư viện', onPress: () => void pick(false) },
    { text: 'Đóng', style: 'cancel' },
  ]);

  return (
    <View style={s.grid} testID={testID}>
      {value.map((m, i) => (
        <View key={`${m.uri}-${i}`} style={s.cell}>
          {m.type === 'image'
            ? <Image source={m.uri} style={s.thumb} />
            : <View style={[s.thumb, s.video]}><Ionicons name="videocam" size={28} color="#fff" /></View>}
          <Pressable style={s.remove} onPress={() => onChange(value.filter((_, j) => j !== i))} hitSlop={8}
            accessibilityRole="button" accessibilityLabel={`Bỏ ${m.type === 'image' ? 'ảnh' : 'video'} thứ ${i + 1}`}>
            <Ionicons name="close-circle" size={24} color={colors.primary} />
          </Pressable>
        </View>
      ))}
      {value.length < max && (
        <Pressable style={[s.thumb, s.add]} onPress={add} accessibilityRole="button" accessibilityLabel="Thêm ảnh hoặc video" testID={testID ? `${testID}-add` : undefined}>
          <Ionicons name="camera-outline" size={26} color={colors.primary} />
          <Text style={{ color: colors.primary, fontSize: 12 }}>{value.length}/{max}</Text>
        </Pressable>
      )}
    </View>
  );
}

const s = StyleSheet.create({
  grid: { flexDirection: 'row', flexWrap: 'wrap', gap: space.sm, marginTop: space.sm },
  cell: { position: 'relative' },
  thumb: { width: 76, height: 76, borderRadius: 4, backgroundColor: colors.bg },
  video: { alignItems: 'center', justifyContent: 'center', backgroundColor: '#555' },
  add: { borderWidth: 1, borderStyle: 'dashed', borderColor: colors.primary, alignItems: 'center', justifyContent: 'center' },
  remove: { position: 'absolute', top: -8, right: -8, backgroundColor: colors.surface, borderRadius: 12 },
});
