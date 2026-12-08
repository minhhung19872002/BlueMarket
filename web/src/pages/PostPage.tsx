import { useEffect, useState, type FormEvent } from 'react';
import { Link, useLocation, useParams } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Eye, MessageSquare } from 'lucide-react';
import { postsApi } from '../api/posts';
import { ApiError } from '../api/http';
import { useAuth } from '../context/AuthContext';
import ProductCard from '../components/ProductCard';
import QueryState from '../components/QueryState';
import { Pager } from '../components/ui';
import { formatDateTime } from '../lib/datetime';
import { formatCount } from '../lib/money';
import { usePageTitle } from '../lib/pageTitle';
import './NewsPage.css';

const KIND_LABEL = { News: 'Tin tức', ProductArticle: 'Bài viết hàng hoá', Footer: 'Thông tin' } as const;

/** UC36: comments under a post — anyone reads, signed-in readers write (banned words are masked by the server). */
const Comments = ({ postId, enabled }: { postId: string; enabled: boolean }) => {
  const { isLoggedIn } = useAuth();
  const location = useLocation();
  const queryClient = useQueryClient();
  const [page, setPage] = useState(1);
  const [body, setBody] = useState('');
  const [sending, setSending] = useState(false);
  const [message, setMessage] = useState('');
  const comments = useQuery({ queryKey: ['post-comments', postId, page], queryFn: () => postsApi.comments(postId, page) });

  const send = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (!body.trim() || sending) return;
    setSending(true);
    try {
      setMessage((await postsApi.comment(postId, body.trim())).message);
      setBody('');
      setPage(1);
      void queryClient.invalidateQueries({ queryKey: ['post-comments', postId] });
      void queryClient.invalidateQueries({ queryKey: ['post'] });
    } catch (err) {
      setMessage(err instanceof ApiError ? err.message : 'Không gửi được bình luận.');
    } finally {
      setSending(false);
    }
  };

  return (
    <section className="post-comments" aria-labelledby="post-comments-title" data-testid="post-comments">
      <h2 id="post-comments-title">Bình luận</h2>
      {enabled && (isLoggedIn ? (
        <form className="post-comment-form" onSubmit={send}>
          <textarea value={body} onChange={(e) => setBody(e.target.value)} maxLength={1000} rows={3} placeholder="Viết bình luận…" aria-label="Bình luận" />
          <button type="submit" disabled={!body.trim() || sending} data-testid="post-comment-send">Gửi</button>
        </form>
      ) : (
        <p className="post-comment-login">
          <Link to="/dang-nhap" state={{ from: location.pathname }}>Đăng nhập</Link> để bình luận.
        </p>
      ))}
      {message && <div className="post-comment-message" role="status">{message}</div>}
      <QueryState query={comments} isEmpty={(d) => d.items.length === 0} emptyText="Chưa có bình luận.">
        {(d) => (
          <>
            <ul className="post-comment-list">
              {d.items.map((c) => (
                <li key={c.id} data-testid="post-comment">
                  <strong>{c.userName}</strong> <span className="post-comment-time">{formatDateTime(c.createdAt)}</span>
                  <p>{c.body}</p>
                </li>
              ))}
            </ul>
            <Pager page={page} total={Math.ceil(d.totalCount / 20)} onPage={setPage} label="Trang bình luận" />
          </>
        )}
      </QueryState>
    </section>
  );
};

/** /tin-tuc/:slug — UC36 chi tiết: author, time, views, comments; UC18 the products the article is about. */
const PostPage = () => {
  const { slug = '' } = useParams();
  const post = useQuery({ queryKey: ['post', slug], queryFn: () => postsApi.detail(slug), retry: false });
  usePageTitle(post.data ? (post.data.metaTitle ?? post.data.post.title) : post.isError ? 'Không tìm thấy bài viết' : null);
  const id = post.data?.post.id;
  // One view per page open
  useEffect(() => {
    if (id) void postsApi.view(id).catch(() => undefined);
  }, [id]);

  return (
    <div className="container post-page">
      <QueryState query={post}>
        {(d) => (
          <>
            <nav className="content-crumbs" aria-label="Đường dẫn">
              <Link to="/">Trang chủ</Link> › <Link to="/tin-tuc">Tin tức</Link> › {KIND_LABEL[d.post.kind]}
            </nav>
            <article className="post-article" data-testid="post-article">
              <h1>{d.post.title}</h1>
              <div className="post-meta">
                {d.post.authorName && <span data-testid="post-author">{d.post.authorName}</span>}
                {d.post.shopName && <span>{d.post.shopName}</span>}
                {d.post.publishedAt && <span>{formatDateTime(d.post.publishedAt)}</span>}
                <span><Eye size={14} aria-hidden /> {formatCount(d.post.viewCount)} lượt xem</span>
                <span><MessageSquare size={14} aria-hidden /> {formatCount(d.post.commentCount)} bình luận</span>
              </div>
              {d.post.summary && <p className="post-summary">{d.post.summary}</p>}
              {/* HTML sanitised by the server before it is stored */}
              <div className="content-body" dangerouslySetInnerHTML={{ __html: d.contentHtml }} />
              {d.tags.length > 0 && <div className="post-tags">{d.tags.map((t) => <span key={t}>#{t}</span>)}</div>}
            </article>
            {d.products.length > 0 && (
              <section className="post-products" aria-labelledby="post-products-title">
                <h2 id="post-products-title">Sản phẩm trong bài</h2>
                <div className="product-grid">{d.products.map((p) => <ProductCard key={p.id} product={p} />)}</div>
              </section>
            )}
            <Comments postId={d.post.id} enabled={d.commentsEnabled} />
          </>
        )}
      </QueryState>
    </div>
  );
};

export default PostPage;
