import { Link } from 'react-router-dom';
import { Eye, MessageSquare } from 'lucide-react';
import type { PostCard } from '../api/posts';
import { formatDate } from '../lib/datetime';
import { handleImgError, imageOrPlaceholder, imageSrcSet } from '../lib/image';
import { formatCount } from '../lib/money';

/** One post in a list: cover, title, summary, author, date, views and comments (UC36). */
const PostTile = ({ post, compact = false }: { post: PostCard; compact?: boolean }) => (
  <Link to={`/tin-tuc/${post.slug}`} className={`post-tile ${compact ? 'compact' : ''}`} data-testid="post-tile">
    <span className="post-tile-cover">
      <img src={imageOrPlaceholder(post.coverUrl)} srcSet={imageSrcSet(post.coverUrl)} sizes="(max-width: 640px) 100vw, 320px" alt="" loading="lazy" width={320} height={180} onError={handleImgError} />
    </span>
    <span className="post-tile-body">
      {post.category && <span className="post-tile-category">{post.category}</span>}
      <strong className="post-tile-title">{post.title}</strong>
      {!compact && post.summary && <span className="post-tile-summary">{post.summary}</span>}
      <span className="post-tile-meta">
        {post.authorName && <span>{post.authorName}</span>}
        {post.publishedAt && <span>{formatDate(post.publishedAt)}</span>}
        <span aria-label={`${post.viewCount} lượt xem`}><Eye size={12} aria-hidden /> {formatCount(post.viewCount)}</span>
        <span aria-label={`${post.commentCount} bình luận`}><MessageSquare size={12} aria-hidden /> {formatCount(post.commentCount)}</span>
      </span>
    </span>
  </Link>
);

export default PostTile;
