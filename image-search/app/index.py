"""FAISS inner-product index over unit vectors (= cosine similarity), keyed by product id, persisted on a volume."""
from __future__ import annotations

import json
import os
import threading
import uuid

import faiss
import numpy as np


def _int_id(product_id: str) -> int:
    # 63-bit id derived from the UUID (FAISS ids are int64)
    return uuid.UUID(product_id).int >> 65


class VectorIndex:
    def __init__(self, data_dir: str, dim: int, embedder: str):
        self._dir = data_dir
        self._dim = dim
        self._embedder = embedder
        self._lock = threading.RLock()
        self._ids: dict[int, str] = {}
        self._index = self._empty()
        self._load()

    def _empty(self):
        return faiss.IndexIDMap2(faiss.IndexFlatIP(self._dim))

    @property
    def _files(self):
        return os.path.join(self._dir, "products.faiss"), os.path.join(self._dir, "products.json")

    def _load(self) -> None:
        index_file, meta_file = self._files
        if not (os.path.exists(index_file) and os.path.exists(meta_file)):
            return
        with open(meta_file, encoding="utf-8") as f:
            meta = json.load(f)
        # A different model or vector size: the stored index is useless, start empty (a reindex fills it)
        if meta.get("embedder") != self._embedder or meta.get("dim") != self._dim:
            return
        self._index = faiss.read_index(index_file)
        self._ids = {int(k): v for k, v in meta["ids"].items()}

    def save(self) -> None:
        with self._lock:
            os.makedirs(self._dir, exist_ok=True)
            index_file, meta_file = self._files
            faiss.write_index(self._index, index_file + ".tmp")
            with open(meta_file + ".tmp", "w", encoding="utf-8") as f:
                json.dump({"embedder": self._embedder, "dim": self._dim, "ids": {str(k): v for k, v in self._ids.items()}}, f)
            os.replace(index_file + ".tmp", index_file)
            os.replace(meta_file + ".tmp", meta_file)

    def __len__(self) -> int:
        return self._index.ntotal

    def upsert(self, items: list[tuple[str, np.ndarray]]) -> None:
        if not items:
            return
        with self._lock:
            ids = np.array([_int_id(pid) for pid, _ in items], dtype="int64")
            self._index.remove_ids(ids)
            self._index.add_with_ids(np.stack([v for _, v in items]).astype("float32"), ids)
            for (pid, _), i in zip(items, ids):
                self._ids[int(i)] = pid

    def remove(self, product_ids: list[str]) -> None:
        with self._lock:
            ids = np.array([_int_id(p) for p in product_ids], dtype="int64")
            self._index.remove_ids(ids)
            for i in ids:
                self._ids.pop(int(i), None)

    def replace(self, items: list[tuple[str, np.ndarray]]) -> None:
        """Rebuild: swap in a fresh index holding exactly these items."""
        fresh = VectorIndex.__new__(VectorIndex)
        fresh._dim, fresh._ids, fresh._index = self._dim, {}, self._empty()
        fresh._lock = threading.RLock()
        VectorIndex.upsert(fresh, items)
        with self._lock:
            self._index, self._ids = fresh._index, fresh._ids

    def search(self, vector: np.ndarray, k: int) -> list[tuple[str, float]]:
        with self._lock:
            if self._index.ntotal == 0:
                return []
            scores, ids = self._index.search(vector.reshape(1, -1).astype("float32"), min(k, self._index.ntotal))
            return [(self._ids[int(i)], float(s)) for s, i in zip(scores[0], ids[0]) if i != -1 and int(i) in self._ids]
