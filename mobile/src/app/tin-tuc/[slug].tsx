import { useEffect, useRef, useState } from 'react';
import { KeyboardAvoidingView, Platform, ScrollView, StyleSheet, TextInput, View } from 'react-native';
import { Text } from '@/components/AppText';
import { Image } from '@/components/AppImage';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import { useInfiniteQuery, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '@/lib/api';
import { useAuth } from '@/lib/auth';
import { formatDateTime, formatNumber } from '@/lib/format';
import { colors, space } from '@/lib/theme';
import { Button, Empty, ErrorView, Loading, errorMessage, styles as ui } from '@/components/ui';
import { HtmlView } from '@/components/HtmlView';
import { ProductTile } from '@/components/ProductGrid';
import { postsApi } from '@/features/comms/api';
import { useTranslation } from '@/i18n';

// M86 (UC36): the article (HTML), author, time, views, comments + write a comment (signed in), attached products
export default function PostScreen() {
  const { t } = useTranslation();
  const { slug } = useLocalSearchParams<{ slug: string }>();
  const { status } = useAuth();
  const queryClient = useQueryClient();
  const detail = useQuery({ queryKey: ['post', slug], queryFn: () => postsApi.detail(slug), retry: false });
  const postId = detail.data?.post.id;
  const comments = useInfiniteQuery({
    queryKey: ['post-comments', postId],
    queryFn: ({ pageParam }) => postsApi.comments(postId ?? '', pageParam),
    initialPageParam: 1,
    enabled: !!postId,
    getNextPageParam: (last) => (last.page * last.pageSize < last.totalCount ? last.page + 1 : undefined),
  });
  const [draft, setDraft] = useState('');
  const [sending, setSending] = useState(false);
  const [notice, setNotice] = useState('');

  // One view per opening (UC36 lượt xem)
  const counted = useRef<string | null>(null);
  useEffect(() => {
    if (!postId || counted.current === postId) return;
    counted.current = postId;
    void postsApi.view(postId).catch(() => undefined);
  }, [postId]);

  const header = <Stack.Screen options={{ title: detail.data?.post.title ?? t('comms.post.defaultTitle') }} />;
  if (detail.isPending) return <>{header}<Loading /></>;
  if (detail.isError) {
    return (
      <>{header}
        {detail.error instanceof ApiError && detail.error.status === 404
          ? <Empty text={t('comms.post.notFound')} />
          : <ErrorView error={detail.error} onRetry={() => void detail.refetch()} />}
      </>
    );
  }
  const { post, contentHtml, products, commentsEnabled, tags } = detail.data;
  const list = comments.data?.pages.flatMap((p) => p.items) ?? [];
  const total = comments.data?.pages[0]?.totalCount ?? post.commentCount;

  const send = async () => {
    const body = draft.trim();
    if (!body || sending) return;
    setSending(true);
    setNotice('');
    try {
      const r = await postsApi.comment(post.id, body);
      setDraft('');
      setNotice(r.message);
      void queryClient.invalidateQueries({ queryKey: ['post-comments', post.id] });
    } catch (e) {
      setNotice(errorMessage(e));
    } finally {
      setSending(false);
    }
  };

  return (
    <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined} keyboardVerticalOffset={Platform.OS === 'ios' ? 100 : 0}>
      {header}
      <ScrollView testID="post-detail" keyboardShouldPersistTaps="handled">
        <View style={s.box}>
          {post.coverUrl && <Image source={post.coverUrl} style={s.cover} contentFit="cover" cachePolicy="disk" />}
          <Text style={s.title}>{post.title}</Text>
          <Text style={s.meta}>
            {[post.authorName ? t('comms.post.author', { name: post.authorName }) : null, post.publishedAt ? formatDateTime(post.publishedAt) : null].filter(Boolean).join(' · ')}
          </Text>
          <Text style={s.meta}>{t('comms.post.stats', { views: formatNumber(post.viewCount), comments: formatNumber(total) })}{post.shopName ? ` · ${post.shopName}` : ''}</Text>
          <View style={{ marginTop: space.md }}><HtmlView html={contentHtml} fontSize={16} testID="post-content" /></View>
          {tags.length > 0 && <Text style={[s.meta, { marginTop: space.md }]}>{t('comms.post.tags', { tags: tags.join(', ') })}</Text>}
        </View>

        {products.length > 0 && (
          <View style={s.box}>
            <Text style={ui.title}>{t('comms.post.products')}</Text>
            <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={{ gap: space.sm, marginTop: space.sm }}>
              {products.map((p) => <View key={p.id} style={{ width: 160 }}><ProductTile p={p} /></View>)}
            </ScrollView>
          </View>
        )}

        <View style={s.box}>
          <Text style={ui.title}>{t('comms.post.comments', { count: formatNumber(total) })}</Text>
          {commentsEnabled ? (
            status === 'signedIn' ? (
              <View style={{ marginTop: space.sm, gap: space.sm }}>
                <TextInput
                  value={draft}
                  onChangeText={setDraft}
                  placeholder={t('comms.post.commentPlaceholder')}
                  placeholderTextColor={colors.muted}
                  multiline
                  maxLength={1000}
                  style={[ui.input, { minHeight: 80, paddingTop: space.sm, textAlignVertical: 'top' }]}
                  accessibilityLabel={t('comms.post.commentLabel')}
                  testID="post-comment-input"
                />
                <Button title={t('comms.post.sendComment')} onPress={() => void send()} loading={sending} disabled={!draft.trim()} testID="post-comment-send" />
                {notice ? <Text style={s.meta} accessibilityLiveRegion="polite">{notice}</Text> : null}
              </View>
            ) : (
              <Button title={t('comms.post.loginToComment')} variant="outline" onPress={() => router.push('/dang-nhap')} style={{ marginTop: space.sm }} testID="post-comment-login" />
            )
          ) : <Text style={[s.meta, { marginTop: space.sm }]}>{t('comms.post.commentsDisabled')}</Text>}

          {list.map((c) => (
            <View key={c.id} style={s.comment} testID="post-comment">
              <Image source={c.avatarUrl} style={s.avatar} contentFit="cover" />
              <View style={{ flex: 1 }}>
                <Text style={{ fontWeight: '600', color: colors.text }}>{c.userName}</Text>
                <Text style={{ fontSize: 15, color: colors.text, marginTop: 2 }}>{c.body}</Text>
                <Text style={s.meta}>{formatDateTime(c.createdAt)}</Text>
              </View>
            </View>
          ))}
          {comments.isPending && postId ? <Loading /> : null}
          {comments.hasNextPage && (
            <Button title={t('comms.post.moreComments')} variant="outline" loading={comments.isFetchingNextPage}
              onPress={() => void comments.fetchNextPage()} style={{ marginTop: space.sm }} testID="post-comments-more" />
          )}
        </View>
      </ScrollView>
    </KeyboardAvoidingView>
  );
}

const s = StyleSheet.create({
  box: { backgroundColor: colors.surface, padding: space.md, marginBottom: space.sm },
  cover: { width: '100%', aspectRatio: 16 / 9, borderRadius: 6, backgroundColor: colors.bg, marginBottom: space.md },
  title: { fontSize: 20, fontWeight: '700', color: colors.text, lineHeight: 28 },
  meta: { color: colors.muted, fontSize: 13, marginTop: 4 },
  comment: { flexDirection: 'row', gap: space.sm, paddingVertical: space.md, borderTopWidth: 1, borderTopColor: colors.border, marginTop: space.sm },
  avatar: { width: 36, height: 36, borderRadius: 18, backgroundColor: colors.bg },
});
