import { useEffect, useRef, useState } from 'react';
import { useLocation } from 'react-router-dom';
import { useMutation } from '@tanstack/react-query';
import { Camera } from 'lucide-react';
import { searchByImage } from '../api/storefront';
import { ApiError } from '../api/http';
import ProductGrid from '../components/ProductGrid';
import { Button, EmptyState } from '../components/ui';
import { usePageTitle } from '../lib/pageTitle';
import './ImageSearchPage.css';

/** UC29 tìm kiếm theo ảnh: the photo from the header (or picked here) → products that look alike, best match first. */
const ImageSearchPage = () => {
  usePageTitle('Tìm kiếm bằng hình ảnh');
  const location = useLocation();
  const picker = useRef<HTMLInputElement>(null);
  const [file, setFile] = useState<File | null>((location.state as { file?: File } | null)?.file ?? null);
  const [preview, setPreview] = useState<string | null>(null);
  const search = useMutation({ mutationFn: searchByImage });
  const { mutate } = search;

  // A new photo arrives from the header while this page is open
  useEffect(() => {
    const incoming = (location.state as { file?: File } | null)?.file;
    if (incoming) setFile(incoming);
  }, [location.state]);

  useEffect(() => {
    if (!file) return undefined;
    const url = URL.createObjectURL(file);
    setPreview(url);
    mutate(file);
    return () => URL.revokeObjectURL(url);
  }, [file, mutate]);

  const pick = (
    <>
      <input
        ref={picker}
        type="file"
        accept="image/jpeg,image/png,image/webp"
        hidden
        data-testid="image-search-input"
        onChange={(e) => {
          const f = e.target.files?.[0];
          e.target.value = '';
          if (f) setFile(f);
        }}
      />
      <Button icon={Camera} variant={file ? 'outline' : 'primary'} onClick={() => picker.current?.click()}>
        {file ? 'Chọn ảnh khác' : 'Chụp hoặc chọn ảnh'}
      </Button>
    </>
  );

  return (
    <div className="container image-search-page" data-testid="image-search-page">
      <div className="image-search-head">
        {preview ? <img className="image-search-preview" src={preview} alt="Ảnh bạn đã chọn" /> : <Camera className="image-search-placeholder" size={40} aria-hidden />}
        <div className="image-search-intro">
          <h1>Tìm kiếm bằng hình ảnh</h1>
          <p>Chụp hoặc tải lên ảnh sản phẩm (JPG, PNG, WebP, tối đa 8 MB), hệ thống tìm các sản phẩm có hình ảnh tương tự trên sàn.</p>
          {pick}
        </div>
      </div>
      {!file ? null : search.isError ? (
        <EmptyState
          title="Chưa tìm được bằng ảnh"
          text={search.error instanceof ApiError ? search.error.message : 'Vui lòng thử lại sau.'}
          testId="image-search-error"
        />
      ) : (
        <ProductGrid
          title="Sản phẩm tương tự"
          products={search.data ?? []}
          loading={search.isPending}
          emptyText="Chưa thấy sản phẩm nào giống ảnh này. Hãy thử ảnh rõ hơn, chụp chính diện sản phẩm."
          variant="detailed"
        />
      )}
    </div>
  );
};

export default ImageSearchPage;
