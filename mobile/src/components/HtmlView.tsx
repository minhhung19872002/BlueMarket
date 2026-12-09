import { useState } from 'react';
import { Linking } from 'react-native';
import { WebView, type WebViewMessageEvent } from 'react-native-webview';
import { colors } from '@/lib/theme';

// Server HTML (CMS pages, news, product descriptions) shown read-only: no script of its own runs (the server sanitises it too),
// links open in the browser, and the view grows to the content's height so it sits inside a ScrollView.
const page = (html: string, fontSize: number) => `<!DOCTYPE html><html><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1,maximum-scale=1">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src https: data:; style-src 'unsafe-inline'; script-src 'unsafe-inline'">
<style>body{margin:0;padding:0 2px;font-family:-apple-system,Roboto,sans-serif;font-size:${fontSize}px;line-height:1.55;color:${colors.text};word-wrap:break-word}
img,video{max-width:100%;height:auto}table{max-width:100%;border-collapse:collapse}a{color:${colors.primary}}</style></head>
<body>${html}<script>
function h(){window.ReactNativeWebView.postMessage(String(document.documentElement.scrollHeight))}
window.addEventListener('load',h);new ResizeObserver(h).observe(document.body);h();
</script></body></html>`;

export function HtmlView({ html, fontSize = 15, testID }: { html: string; fontSize?: number; testID?: string }) {
  const [height, setHeight] = useState(60);
  const onMessage = (e: WebViewMessageEvent) => {
    const h = Number(e.nativeEvent.data);
    if (Number.isFinite(h) && h > 0) setHeight(Math.ceil(h));
  };
  return (
    <WebView
      testID={testID}
      originWhitelist={['*']}
      source={{ html: page(html, fontSize) }}
      style={{ height, backgroundColor: 'transparent' }}
      scrollEnabled={false}
      onMessage={onMessage}
      javaScriptEnabled
      // The only script is our height probe; any navigation away (a tapped link) goes to the browser instead
      onShouldStartLoadWithRequest={(r) => {
        if (r.url === 'about:blank' || r.url.startsWith('data:')) return true;
        void Linking.openURL(r.url);
        return false;
      }}
    />
  );
}
