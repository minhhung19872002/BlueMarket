// Keeps the bottom of a screen (the chat / comment box) above the keyboard on both platforms. Android draws edge to
// edge (gradle edgeToEdgeEnabled): adjustResize no longer shrinks the window, so with no behavior on Android the
// keyboard covered the composer and the newest messages — the buyer could not see what was typed (L233). The offset is
// the screen's own top in the window (status bar + header), measured rather than guessed (it was 100 on iOS, 0 on Android).
import { useRef, useState, type ComponentRef, type ReactNode } from 'react';
import { KeyboardAvoidingView, View, type StyleProp, type ViewStyle } from 'react-native';

export function KeyboardAvoider({ children, style }: { children: ReactNode; style?: StyleProp<ViewStyle> }) {
  const ref = useRef<ComponentRef<typeof View>>(null);
  const [top, setTop] = useState(0);
  return (
    <KeyboardAvoidingView style={[{ flex: 1 }, style]} behavior="padding" keyboardVerticalOffset={top}>
      <View ref={ref} style={{ flex: 1 }} collapsable={false}
        onLayout={() => ref.current?.measureInWindow((_x: number, y: number) => { if (Number.isFinite(y)) setTop(Math.max(0, Math.round(y))); })}>
        {children}
      </View>
    </KeyboardAvoidingView>
  );
}
