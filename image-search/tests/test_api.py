import io
import time
import uuid

import httpx
import pytest
from fastapi.testclient import TestClient
from PIL import Image, ImageDraw

from app.config import Settings
from app.main import create_app

BASE = "http://minio:9000/products/"


def picture(colour: str, shape: str, size=(320, 320)) -> bytes:
    img = Image.new("RGB", size, "white")
    d = ImageDraw.Draw(img)
    box = (60, 60, 260, 260)
    (d.ellipse if shape == "circle" else d.rectangle)(box, fill=colour)
    buf = io.BytesIO()
    img.save(buf, "JPEG", quality=90)
    return buf.getvalue()


IMAGES = {
    "red-circle.jpg": picture("red", "circle"),
    "blue-square.jpg": picture("blue", "square"),
    "green-circle.jpg": picture("green", "circle"),
    "yellow-square.jpg": picture("gold", "square"),
}


def serve(request: httpx.Request) -> httpx.Response:
    name = request.url.path.rsplit("/", 1)[-1]
    return httpx.Response(200, content=IMAGES[name]) if name in IMAGES else httpx.Response(404)


@pytest.fixture()
def client(tmp_path):
    cfg = Settings(embedder="simple", data_dir=str(tmp_path), api_key="k3y", allowed_prefixes=[BASE])
    with TestClient(create_app(cfg, transport=httpx.MockTransport(serve))) as c:
        c.headers["X-Api-Key"] = "k3y"
        yield c, tmp_path


def ids():
    return {name: str(uuid.uuid4()) for name in IMAGES}


def test_a_photo_finds_the_product_with_that_picture_first(client):
    c, _ = client
    products = ids()
    r = c.post("/index", json={"items": [{"productId": pid, "imageUrl": BASE + name} for name, pid in products.items()]})
    assert r.status_code == 200 and r.json()["indexed"] == 4

    # A re-encoded, resized copy of the red circle (as a phone would send)
    photo = Image.open(io.BytesIO(IMAGES["red-circle.jpg"])).resize((500, 500))
    buf = io.BytesIO()
    photo.save(buf, "PNG")
    r = c.post("/search", files={"image": ("p.png", buf.getvalue(), "image/png")}, data={"k": "3"})
    assert r.status_code == 200
    results = r.json()["results"]
    assert results[0]["productId"] == products["red-circle.jpg"]
    assert results[0]["score"] > results[1]["score"]
    assert len(results) == 3


def test_the_key_is_required_urls_outside_storage_are_skipped_and_junk_is_refused(client):
    c, _ = client
    assert c.post("/index", json={"items": []}, headers={"X-Api-Key": "wrong"}).status_code == 401
    r = c.post("/index", json={"items": [{"productId": str(uuid.uuid4()), "imageUrl": "http://169.254.169.254/latest/meta-data"}]})
    assert r.json() == {"indexed": 0, "skipped": 1, "size": 0}
    r = c.post("/search", files={"image": ("x.jpg", b"not an image", "image/jpeg")})
    assert r.status_code == 422
    assert c.get("/health", headers={"X-Api-Key": ""}).json()["status"] == "ok"


def test_remove_reindex_and_the_index_survives_a_restart(client):
    c, data_dir = client
    products = ids()
    c.post("/index", json={"items": [{"productId": pid, "imageUrl": BASE + name} for name, pid in products.items()]})
    c.post("/remove", json={"productIds": [products["blue-square.jpg"]]})
    assert c.get("/health").json()["size"] == 3

    # Reindex with two products only: runs in the background
    keep = {k: products[k] for k in ["green-circle.jpg", "yellow-square.jpg"]}
    assert c.post("/reindex", json={"items": [{"productId": pid, "imageUrl": BASE + n} for n, pid in keep.items()]}).status_code == 202
    for _ in range(50):
        h = c.get("/health").json()
        if not h["reindexing"]:
            break
        time.sleep(0.1)
    assert h["size"] == 2 and h["last_reindex"]["indexed"] == 2

    # A new process loads the saved index
    cfg = Settings(embedder="simple", data_dir=str(data_dir), api_key="", allowed_prefixes=[BASE])
    with TestClient(create_app(cfg)) as again:
        assert again.get("/health").json()["size"] == 2
        r = again.post("/search", files={"image": ("g.jpg", IMAGES["green-circle.jpg"], "image/jpeg")}, data={"k": "1"})
        assert r.json()["results"][0]["productId"] == products["green-circle.jpg"]
