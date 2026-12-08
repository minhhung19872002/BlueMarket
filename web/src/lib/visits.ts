import { contentApi } from '../api/content';

// UC56: an anonymous id per browser (no personal data) so the visit counter counts people, not page loads
const KEY = 'sh_visitor';

export const visitorId = (): string => {
  try {
    let id = localStorage.getItem(KEY);
    if (!id) {
      id = crypto.randomUUID();
      localStorage.setItem(KEY, id);
    }
    return id;
  } catch {
    return 'anonymous-visitor';
  }
};

/** Fire and forget: a counter that fails must never disturb the page. */
export const recordVisit = () => {
  contentApi.recordVisit(visitorId()).catch(() => undefined);
};
