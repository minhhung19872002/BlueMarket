"""Settings from environment variables (spec 2.4: no secrets in code)."""
import os
from dataclasses import dataclass, field


def _list(name: str) -> list[str]:
    return [v.strip() for v in os.getenv(name, "").split(",") if v.strip()]


@dataclass(frozen=True)
class Settings:
    # clip = open_clip ViT-B-32 (production); simple = colour/shape features without torch (dev, tests)
    embedder: str = field(default_factory=lambda: os.getenv("EMBEDDER", "clip").lower())
    clip_model: str = field(default_factory=lambda: os.getenv("CLIP_MODEL", "ViT-B-32"))
    clip_pretrained: str = field(default_factory=lambda: os.getenv("CLIP_PRETRAINED", "laion2b_s34b_b79k"))
    data_dir: str = field(default_factory=lambda: os.getenv("DATA_DIR", "/data"))
    # Shared key the .NET backend sends in X-Api-Key; empty = no check (dev only)
    api_key: str = field(default_factory=lambda: os.getenv("API_KEY", ""))
    # Images are only fetched from these URL prefixes (the platform's object storage) — no SSRF
    allowed_prefixes: list[str] = field(default_factory=lambda: _list("IMAGE_ALLOWED_PREFIXES"))
    max_image_bytes: int = field(default_factory=lambda: int(os.getenv("MAX_IMAGE_BYTES", str(8 * 1024 * 1024))))
    download_concurrency: int = field(default_factory=lambda: int(os.getenv("DOWNLOAD_CONCURRENCY", "8")))
    download_timeout: float = field(default_factory=lambda: float(os.getenv("DOWNLOAD_TIMEOUT", "10")))


settings = Settings()
