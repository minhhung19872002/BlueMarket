import { useState } from 'react';
import { Dimensions, FlatList, Modal, Pressable, ScrollView, StyleSheet } from 'react-native';
import { Text } from '@/components/AppText';
import { SafeAreaView } from 'react-native-safe-area-context';
import { Image } from '@/components/AppImage';
import Ionicons from '@expo/vector-icons/Ionicons';
import { space } from '@/lib/theme';
import { useTranslation } from '@/i18n';

const WIDTH = Dimensions.get('window').width;

/** Full-screen photo viewer: swipe between photos, pinch-zoom (iOS ScrollView zoom; Android shows the photo fitted) */
export function PhotoViewer({ urls, start, onClose }: { urls: string[]; start: number; onClose: () => void }) {
  const { t } = useTranslation();
  const [index, setIndex] = useState(start);
  return (
    <Modal visible animationType="fade" onRequestClose={onClose}>
      <SafeAreaView style={{ flex: 1, backgroundColor: '#000' }}>
        <Pressable onPress={onClose} style={s.close} accessibilityLabel={t('discovery.photo.close')} testID="photo-close">
          <Ionicons name="close" size={28} color="#fff" />
        </Pressable>
        <FlatList
          horizontal pagingEnabled data={urls} initialScrollIndex={start} keyExtractor={(u, i) => `${i}-${u}`}
          getItemLayout={(_, i) => ({ length: WIDTH, offset: WIDTH * i, index: i })} showsHorizontalScrollIndicator={false}
          onMomentumScrollEnd={(e) => setIndex(Math.round(e.nativeEvent.contentOffset.x / WIDTH))}
          renderItem={({ item }) => (
            <ScrollView style={{ width: WIDTH }} contentContainerStyle={{ flex: 1, justifyContent: 'center' }} maximumZoomScale={3} minimumZoomScale={1} centerContent>
              <Image full source={item} style={{ width: WIDTH, height: '100%' }} contentFit="contain" />
            </ScrollView>
          )}
        />
        {urls.length > 1 && <Text style={s.counter}>{index + 1}/{urls.length}</Text>}
      </SafeAreaView>
    </Modal>
  );
}

const s = StyleSheet.create({
  close: { position: 'absolute', top: 40, right: space.md, zIndex: 2, width: 48, height: 48, alignItems: 'center', justifyContent: 'center' },
  counter: { color: '#fff', textAlign: 'center', padding: space.md },
});
