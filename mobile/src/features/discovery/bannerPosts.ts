// UC38 "Bài viết banner": the posts the CMS flags as banner (GET /posts?banner=true, the same list as the web's /tin-tuc slider),
// shown on the home screen as slides that open the article
import type { PostCard, PublicBanner } from './api';

/** Banner posts → slides of the home slider; a post without a cover keeps its slide (title on the brand colour, '' image) */
export const bannerPostSlides = (posts: Pick<PostCard, 'id' | 'slug' | 'title' | 'coverUrl'>[]): PublicBanner[] =>
  posts.map((p) => ({ id: p.id, title: p.title, imageUrl: p.coverUrl ?? '', link: `/tin-tuc/${p.slug}` }));
