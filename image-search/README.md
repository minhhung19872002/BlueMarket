# image-search — tìm kiếm sản phẩm theo ảnh (spec 7.3)

FastAPI service, called only by the .NET API (header `X-Api-Key`):

| Endpoint | |
|---|---|
| `GET /health` | status, embedder, index size, reindex state |
| `POST /index` `{items:[{productId,imageUrl}]}` | add / refresh products (cover image) |
| `POST /remove` `{productIds:[…]}` | drop products (hidden, deleted) |
| `POST /reindex` `{items:[…]}` | rebuild from every visible product, in the background (202) |
| `POST /search` multipart `image`, `k` | top-k `{productId, score}` (cosine) |

- Embedder: `EMBEDDER=clip` (open_clip ViT-B-32, `laion2b_s34b_b79k`, CPU; weights baked into the image) or
  `simple` (colour + shape descriptor, no torch — dev and tests).
- Index: FAISS `IndexFlatIP` over unit vectors (no pgvector, spec 2.4), saved in `DATA_DIR` (volume).
- Images are fetched only from `IMAGE_ALLOWED_PREFIXES` (the object storage URL), at most `MAX_IMAGE_BYTES`.

```bash
python -m venv .venv && .venv/Scripts/pip install -r requirements-dev.txt   # Windows; bin/ on Linux
.venv/Scripts/python -m pytest -q
EMBEDDER=simple DATA_DIR=./data .venv/Scripts/uvicorn app.asgi:app --port 8000
```
