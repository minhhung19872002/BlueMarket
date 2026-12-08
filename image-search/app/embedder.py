"""Image → unit vector. CLIP for production, a light colour/shape descriptor for dev and tests."""
from __future__ import annotations

import io
import logging

import numpy as np
from PIL import Image, ImageOps

log = logging.getLogger(__name__)

# Decompression bombs: refuse images above ~40 megapixels
Image.MAX_IMAGE_PIXELS = 40_000_000


def load_image(data: bytes) -> Image.Image:
    """Decodes and checks an image (JPEG, PNG, WebP, GIF); raises ValueError for anything else."""
    try:
        probe = Image.open(io.BytesIO(data))
        probe.verify()
        img = Image.open(io.BytesIO(data))
        img = ImageOps.exif_transpose(img)
        return img.convert("RGB")
    except Exception as exc:  # PIL raises many types
        raise ValueError("not a readable image") from exc


def _normalise(v: np.ndarray) -> np.ndarray:
    v = v.astype("float32")
    n = float(np.linalg.norm(v))
    return v / n if n > 0 else v


class SimpleEmbedder:
    """Colour histogram (4×4×4) + 16×16 grey thumbnail: finds the same / near-identical photos, no model needed."""

    name = "simple"
    dim = 64 + 256

    def embed(self, img: Image.Image) -> np.ndarray:
        small = img.resize((64, 64))
        arr = np.asarray(small, dtype="int32") // 64
        codes = arr[..., 0] * 16 + arr[..., 1] * 4 + arr[..., 2]
        hist = np.bincount(codes.ravel(), minlength=64).astype("float32")
        hist /= hist.sum() or 1
        grey = np.asarray(img.convert("L").resize((16, 16)), dtype="float32").ravel() / 255.0
        grey -= grey.mean()
        return _normalise(np.concatenate([_normalise(hist) * 0.6, _normalise(grey) * 0.4]))


class ClipEmbedder:
    """open_clip image tower on CPU (spec 7.3: ViT-B/32)."""

    name = "clip"

    def __init__(self, model: str, pretrained: str):
        import open_clip  # heavy import only when used
        import torch

        self._torch = torch
        torch.set_num_threads(max(1, torch.get_num_threads()))
        self._model, _, self._preprocess = open_clip.create_model_and_transforms(model, pretrained=pretrained)
        self._model.eval()
        with torch.no_grad():
            self.dim = int(self._model.encode_image(self._preprocess(Image.new("RGB", (224, 224))).unsqueeze(0)).shape[-1])
        log.info("CLIP %s/%s loaded (dim %d)", model, pretrained, self.dim)

    def embed(self, img: Image.Image) -> np.ndarray:
        with self._torch.no_grad():
            vec = self._model.encode_image(self._preprocess(img).unsqueeze(0))[0].cpu().numpy()
        return _normalise(vec)


def create(kind: str, model: str = "ViT-B-32", pretrained: str = "laion2b_s34b_b79k"):
    if kind == "simple":
        return SimpleEmbedder()
    return ClipEmbedder(model, pretrained)
