import { useRef, useState } from 'react';
import { StyleSheet, View } from 'react-native';
import { Text } from '@/components/AppText';
import { CameraView, useCameraPermissions } from 'expo-camera';
import { router } from 'expo-router';
import { productIdFromQr } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Loading, styles as ui } from '@/components/ui';
import { useTranslation } from '@/i18n';

// Spec 9: scan the QR printed on a product (UC09) → open it in the app
export default function ScanQr() {
  const { t } = useTranslation();
  const [permission, requestPermission] = useCameraPermissions();
  const [message, setMessage] = useState<string | null>(null);
  const handled = useRef(false);

  if (!permission) return <Loading />;
  if (!permission.granted) {
    return (
      <View style={ui.center}>
        <Text style={[ui.muted, { marginBottom: space.md }]}>{t('discovery.qr.needPermission')}</Text>
        <Button title={t('discovery.qr.allow')} onPress={() => void requestPermission()} />
      </View>
    );
  }
  return (
    <View style={{ flex: 1, backgroundColor: '#000' }}>
      <CameraView
        style={StyleSheet.absoluteFill}
        facing="back"
        barcodeScannerSettings={{ barcodeTypes: ['qr'] }}
        onBarcodeScanned={({ data }) => {
          if (handled.current) return;
          const id = productIdFromQr(data);
          if (!id) return setMessage(t('discovery.qr.notOurs'));
          handled.current = true;
          router.replace(`/product/${id}`);
        }}
      />
      <View style={s.frame} pointerEvents="none" />
      <Text style={s.hint}>{message ?? t('discovery.qr.hint')}</Text>
    </View>
  );
}

const s = StyleSheet.create({
  frame: { position: 'absolute', top: '25%', alignSelf: 'center', width: 240, height: 240, borderWidth: 3, borderColor: colors.primary, borderRadius: 8 },
  hint: { position: 'absolute', bottom: 80, alignSelf: 'center', color: '#fff', backgroundColor: 'rgba(0,0,0,0.6)', padding: space.sm, borderRadius: 4 },
});
