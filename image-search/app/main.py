"""Tìm kiếm sản phẩm theo ảnh (spec 7.3): FastAPI + CLIP + FAISS.

Called only by the .NET backend (shared key): it keeps the index in step with the products' cover images and asks for
the products closest to a photo a buyer took or uploaded.
"""
from __future__ import annotations

import asyncio
import logging
import time
import uuid

import httpx
from fastapi import Depends, FastAPI, File, Form, Header, HTTPException, UploadFile
from pydantic import BaseModel, Field, field_validator

from . import embedder as embedders
from .config import Settings, settings as default_settings
from .index import VectorIndex

log = logging.getLogger("image-search")
logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(name)s %(message)s")


class Item(BaseModel):
    productId: str
    imageUrl: str

    @field_validator("productId")
    @classmethod
    def _uuid(cls, v: str) -> str:
        return str(uuid.UUID(v))


class Items(BaseModel):
    items: list[Item] = Field(max_length=50_000)


class Ids(BaseModel):
    productIds: list[str] = Field(max_length=10_000)


def create_app(cfg: Settings = default_settings, transport: httpx.AsyncBaseTransport | None = None) -> FastAPI:
    """transport: tests serve the images from memory."""
    app = FastAPI(title="Chợ Tết Công đoàn — tìm kiếm theo ảnh", version="1.0")
    embed = embedders.create(cfg.embedder, cfg.clip_model, cfg.clip_pretrained)
    index = VectorIndex(cfg.data_dir, embed.dim, embed.name)
    state = {"reindexing": False, "last_reindex": None}

    def require_key(x_api_key: str | None = Header(default=None)) -> None:
        if cfg.api_key and x_api_key != cfg.api_key:
            raise HTTPException(status_code=401, detail="invalid api key")

    async def fetch(client: httpx.AsyncClient, item: Item):
        if not any(item.imageUrl.startswith(p) for p in cfg.allowed_prefixes):
            log.warning("image url outside the allowed prefixes for %s", item.productId)
            return None
        try:
            async with client.stream("GET", item.imageUrl) as r:
                if r.status_code != 200:
                    return None
                data = bytearray()
                async for chunk in r.aiter_bytes():
                    data.extend(chunk)
                    if len(data) > cfg.max_image_bytes:
                        return None
            img = embedders.load_image(bytes(data))
            return item.productId, await asyncio.to_thread(embed.embed, img)
        except (httpx.HTTPError, ValueError) as exc:
            log.info("skip %s: %s", item.productId, exc)
            return None

    async def embed_all(items: list[Item]):
        limit = asyncio.Semaphore(cfg.download_concurrency)
        async with httpx.AsyncClient(timeout=cfg.download_timeout, follow_redirects=False, transport=transport) as client:
            async def one(it: Item):
                async with limit:
                    return await fetch(client, it)
            results = await asyncio.gather(*(one(i) for i in items))
        return [r for r in results if r is not None]

    @app.get("/health")
    def health():
        return {"status": "ok", "embedder": embed.name, "dim": embed.dim, "size": len(index), **state}

    @app.post("/index", dependencies=[Depends(require_key)])
    async def upsert(body: Items):
        """Add or refresh products (their cover image)."""
        vectors = await embed_all(body.items)
        index.upsert(vectors)
        index.save()
        return {"indexed": len(vectors), "skipped": len(body.items) - len(vectors), "size": len(index)}

    @app.post("/remove", dependencies=[Depends(require_key)])
    def remove(body: Ids):
        index.remove([str(uuid.UUID(p)) for p in body.productIds])
        index.save()
        return {"size": len(index)}

    @app.post("/reindex", status_code=202, dependencies=[Depends(require_key)])
    async def reindex(body: Items):
        """Rebuild from the full list of visible products, in the background; /health shows when it is done."""
        if state["reindexing"]:
            raise HTTPException(status_code=409, detail="a reindex is already running")
        state["reindexing"] = True

        async def run():
            started = time.time()
            try:
                vectors = await embed_all(body.items)
                index.replace(vectors)
                index.save()
                state["last_reindex"] = {"indexed": len(vectors), "skipped": len(body.items) - len(vectors), "seconds": round(time.time() - started, 1)}
                log.info("reindex done: %s", state["last_reindex"])
            finally:
                state["reindexing"] = False

        asyncio.get_running_loop().create_task(run())
        return {"accepted": len(body.items)}

    @app.post("/search", dependencies=[Depends(require_key)])
    async def search(image: UploadFile = File(...), k: int = Form(24)):
        data = await image.read(cfg.max_image_bytes + 1)
        if len(data) > cfg.max_image_bytes:
            raise HTTPException(status_code=413, detail="image too large")
        try:
            img = embedders.load_image(data)
        except ValueError:
            raise HTTPException(status_code=422, detail="not a readable image")
        vector = await asyncio.to_thread(embed.embed, img)
        hits = index.search(vector, max(1, min(k, 100)))
        return {"results": [{"productId": pid, "score": round(score, 4)} for pid, score in hits]}

    app.state.index = index
    app.state.reindex_state = state
    return app

