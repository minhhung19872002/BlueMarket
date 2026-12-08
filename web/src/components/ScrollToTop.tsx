import { useEffect } from 'react';
import { useLocation } from 'react-router-dom';
import { notePath } from '../lib/navigation';
import { recordVisit } from '../lib/visits';

// Cuộn lên đầu trang mỗi khi đổi route
const ScrollToTop = () => {
  const { pathname } = useLocation();
  useEffect(() => {
    window.scrollTo(0, 0);
    notePath(pathname);
    // UC56: each page the buyer opens counts as a page view
    recordVisit();
  }, [pathname]);
  return null;
};

export default ScrollToTop;
