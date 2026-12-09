import { useEffect, useState } from 'react';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import { useQueryClient } from '@tanstack/react-query';
import { useAuth } from '@/lib/auth';
import { useFeature } from '@/lib/appConfig';
import { Empty, ErrorView, Loading } from '@/components/ui';
import { CONVERSATIONS_KEY, chatApi } from '@/features/comms/api';
import { useTranslation } from '@/i18n';

// "Chat ngay" (product / shop page): opens — or creates — the conversation with the shop, then shows it.
// Linked as /chat/shop/{shopId} or /chat/shop/{shopId}?productId={id} (the product is then offered as a card).
export default function OpenShopChat() {
  const { t } = useTranslation();
  const { shopId, productId } = useLocalSearchParams<{ shopId: string; productId?: string }>();
  const { status } = useAuth();
  const chatOn = useFeature('chat');
  const queryClient = useQueryClient();
  const [error, setError] = useState<unknown>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    if (status === 'checking' || !chatOn) return;
    if (status !== 'signedIn') {
      router.replace('/dang-nhap');
      return;
    }
    let alive = true;
    setError(null);
    chatApi.start(shopId).then((c) => {
      if (!alive) return;
      void queryClient.invalidateQueries({ queryKey: CONVERSATIONS_KEY });
      router.replace((productId ? `/chat/${c.id}?productId=${encodeURIComponent(productId)}` : `/chat/${c.id}`) as never);
    }).catch((e: unknown) => {
      if (alive) setError(e);
    });
    return () => {
      alive = false;
    };
  }, [status, chatOn, shopId, productId, attempt, queryClient]);

  const header = <Stack.Screen options={{ title: t('comms.thread.defaultTitle') }} />;
  if (!chatOn) return <>{header}<Empty text={t('comms.chat.disabled')} /></>;
  if (error) return <>{header}<ErrorView error={error} onRetry={() => setAttempt((n) => n + 1)} /></>;
  return <>{header}<Loading /></>;
}
